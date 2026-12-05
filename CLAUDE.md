# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Build and Test Commands

```bash
# Build the solution
dotnet build

# Run all tests
dotnet test

# Run tests without building
dotnet test --no-build

# Run a specific test
dotnet test --filter "FullyQualifiedName~TestClassName.TestMethodName"

# Run unit tests only (no emulator needed)
dotnet test Benday.CosmosDb.UnitTests/Benday.CosmosDb.UnitTests.csproj
dotnet test Benday.Identity.CosmosDb.UnitTests/Benday.Identity.CosmosDb.UnitTests.csproj
dotnet test Benday.CosmosDb.MigrationTool.Tests/Benday.CosmosDb.MigrationTool.Tests.csproj

# Integration tests (require Cosmos DB emulator on localhost:8081)
dotnet test Benday.CosmosDb.SampleApp.Tests/Benday.CosmosDb.SampleApp.Tests.csproj
dotnet test Benday.Identity.CosmosDb.IntegrationTests/Benday.Identity.CosmosDb.IntegrationTests.csproj

# Browser tests for the identity pages (require the emulator and Playwright's Chromium)
pwsh test/Benday.Identity.CosmosDb.BrowserTests/bin/Debug/net10.0/playwright.ps1 install chromium   # once, after building
dotnet test test/Benday.Identity.CosmosDb.BrowserTests/Benday.Identity.CosmosDb.BrowserTests.csproj

# Regenerate the README screenshots in assets/identity-ui
IDENTITY_SCREENSHOT_DIR=$PWD/assets/identity-ui dotnet test test/Benday.Identity.CosmosDb.BrowserTests/Benday.Identity.CosmosDb.BrowserTests.csproj
```

## Solution Structure

| Project | Target | Purpose |
|---------|--------|---------|
| **Benday.CosmosDb** | netstandard2.1 | Core library — repository pattern, domain models, configuration |
| **Benday.Identity.CosmosDb** | net10.0, net11.0 | ASP.NET Core Identity stores backed by Cosmos DB |
| **Benday.Identity.CosmosDb.UI** | net10.0, net11.0 | Razor class library — login, registration, admin pages, passkey support |
| **Benday.CosmosDb.MigrationTool** | net10.0 | CLI tool (`cosmosmigrator`) for migrating v5→v6 data schemas |
| **Benday.CosmosDb.SampleApp.Api** | net10.0 | Sample domain models and repositories (Person, Note, Comment, LookupValue) |
| **Benday.CosmosDb.SampleApp.WebUi** | net10.0 | Sample ASP.NET Core MVC app |
| **Benday.Identity.CosmosDb.BrowserTests** | net10.0 | Playwright tests that drive the sample app's identity pages in Chromium |

Unit test projects multi-target net10.0 and net11.0; integration tests and sample apps target net10.0. Tests use xUnit v3 on Microsoft Testing Platform (`global.json` selects the runner), so building and testing needs both the .NET 10 and .NET 11 SDKs/runtimes. All packages are version 6.3.0 with `GeneratePackageOnBuild`. The Identity packages multi-target net10.0 and net11.0 from one package version; code that needs a .NET 11-only API is wrapped in `#if NET11_0_OR_GREATER` and keeps a .NET 10 fallback. The Identity packages now share the same version line as the core package; they jumped from 3.x to 6.x to align release cadence.

## Architecture Overview

This is a .NET library for implementing domain model and repository patterns with Azure Cosmos DB, focusing on hierarchical partition keys and query optimization.

### Domain Model Hierarchy

```
ICosmosIdentity (Id, TenantId, EntityType, _etag)
  └─ CosmosIdentityBase (abstract — provides defaults, Timestamp)
       └─ TenantItemBase (abstract — adds IBlobOwner, GetBlobPrefix())
            └─ ParentedItemBase (abstract — adds ParentId, ParentEntityType)
```

Entities implement `ICosmosIdentity`. Each entity class overrides `GetEntityTypeName()` to return its discriminator value. Default partition key path: `/tenantId,/entityType` (hierarchical). CamelCase JSON serialization by default.

### Repository & Service Layers

All repositories inherit from `CosmosRepository<T>` which provides CRUD, LINQ queries with automatic partition key inclusion, batch operations, RU tracking, cross-partition query detection, paged queries with continuation tokens, and optimistic concurrency via ETags.

**DI registration** uses `CosmosRegistrationHelper`:
```csharp
var cosmosConfig = builder.Configuration.GetCosmosConfig();
var helper = new CosmosRegistrationHelper(builder.Services, cosmosConfig);
helper.RegisterRepositoryAndService<Note>();                    // simple entity
helper.RegisterParentedRepositoryAndService<Comment>();         // parent-child
helper.RegisterRepository<LookupValue, ILookupValueRepository, // custom repo, separate container
    CosmosDbLookupValueRepository>(containerName: "LookupValues");
```

Per-repository overrides available: `connectionString`, `databaseName`, `containerName`, `partitionKey`, `useHierarchicalPartitionKey`, `useDefaultAzureCredential`, `withCreateStructures`.

Template methods `BeforeSaveBatch` and `AfterSaveBatch` are available for batch save customization.

### Query Diagnostics

Every point operation, feed-iterator page, and query total emits a `CosmosQueryDiagnostics` event (event kinds: `PointOperation`, `FeedResponsePage`, `QueryTotal`). Two parallel channels deliver them — both fire for every event:

- `OnQueryDiagnostics(CosmosQueryDiagnostics)` — virtual hook on `CosmosRepository<T>` for per-repository handling.
- `ICosmosQueryLogSink` — app-wide singleton resolved from DI. Default is `NoOpCosmosQueryLogSink`; the library ships `FileCosmosQueryLogSink` (NDJSON via background queue, configured by `CosmosFileLogSinkOptions`). Register custom sinks via `helper.WithQueryLogSink<TSink>()`.

Per-entity options live in `CosmosDiagnosticsRegistry`, configured fluently via `helper.ConfigureDiagnostics<TEntity>(o => ...)` or `helper.ConfigureDiagnosticsDefault(o => ...)`. The first opt-in flag is `CaptureIndexMetrics` — when on, the repository sets `PopulateIndexMetrics = true` on every `QueryRequestOptions` it builds and copies `FeedResponse.IndexMetrics` (the SDK's formatted index-utilization string) into the `IndexMetrics` field of the diagnostics event. Off by default because of measurable RU/latency overhead.

The README's "Sample Output" records and `assets/query-diagnostics/*.ndjson` come from the opt-in `QueryDiagnosticsSample` test (`test/Benday.CosmosDb.SampleApp.Tests/DocumentationSamples`), run against a real Azure account because the emulator reports a flat 1 RU and empty index metrics. It is skipped unless `COSMOS_DIAGNOSTICS_SAMPLE_CONFIG` names a settings file; it works only in its own `DiagnosticsSample` container. On an Entra-only account (`UseDefaultAzureCredential`) the SDK cannot create, alter or delete containers, so create the container and add the recommended composite index through the management API, then rerun with `COSMOS_DIAGNOSTICS_SAMPLE_STEP=after-index`.

Repository constructors accept optional `ICosmosQueryLogSink? sink = null` and `CosmosDiagnosticsRegistry? diagnosticsRegistry = null` trailing parameters. Derived classes that pass `base(...)` explicitly must forward both. DI resolves the registered singletons automatically.

### Configuration

`CosmosConfig` for connection settings — supports connection string, `DefaultAzureCredential`, emulator mode (`UseEmulator: true`), gateway mode, bulk execution, and database throughput. `CosmosConfigBuilder` provides a fluent builder alternative. Config section name: `CosmosConfiguration`.

### Identity Library (Benday.Identity.CosmosDb)

Complete ASP.NET Core Identity implementation for Cosmos DB:
- `CosmosDbUserStore` implements 14 Identity interfaces (password, email, roles, claims, 2FA, passkeys/WebAuthn, logins)
- `CosmosDbRoleStore` — role management with claims
- `CosmosDbClaimDefinitionStore` — custom claim type definitions with allowed values
- All identity classes prefixed with `Cosmos` to avoid collisions with Microsoft.AspNetCore.Identity types
- `CosmosIdentityOptions` configures container names, cookie settings, passkey settings, admin role, registration toggles
- DI setup: `AddCosmosIdentityStores()` (stores only) or `AddCosmosIdentity()` (full Identity framework) or `AddCosmosIdentityWithUI()` (includes Razor Pages)

**Passkeys**: `PasskeyAaguid` reads a passkey's authenticator AAGUID (from `UserPasskeyInfo.Aaguid` on .NET 11, otherwise from the stored attestation object) and `CosmosPasskeyAuthenticators` maps it to a display name. In the UI package, `wwwroot/js/passkey.js` holds all WebAuthn browser code: autofill (conditional mediation), quick sign-in (`data-passkey-quick-signin`, WebAuthn immediate UI mode, served by the Login page's `PasskeyQuickSignIn` GET handler), and the Signal API calls that keep passkey providers in sync.

**Identity UI** is a Razor class library with account pages (login, register, change password, forgot/reset password, passkey management) and admin pages (user CRUD, role management, claim definitions). Login/logout MUST be Razor Pages (not Blazor) for cookie auth.

**Browser tests** (`test/Benday.Identity.CosmosDb.BrowserTests`) host the sample app on a real Kestrel port (`IdentityAppFixture`) and drive it with Playwright. Passkey tests use Chromium's virtual authenticator over CDP, which answers WebAuthn requests without a prompt — including the login page's autofill request, so a page with a matching passkey signs in by itself. `BROWSER_TESTS_CHROMIUM_PATH` points the tests at an existing Chromium binary instead of Playwright's download. `DocumentationScreenshots` writes the images in `assets/identity-ui` that the UI README shows (output directory: `IDENTITY_SCREENSHOT_DIR`).

### Migration Tool

`cosmosmigrator` is a .NET tool (PackAsTool=true) built on `Benday.CommandsFramework`. Migrates Cosmos DB containers from v5 schema (`pk`/`discriminator`) to v6 schema (`tenantId`/`entityType`) with camelCase transformation. Key components: `DocumentTransformer` (JSON-level), `AdaptiveConcurrencyController` (429 throttling), `MigrationRunner`. Supports dry-run and validate-only modes. Built on Benday.CommandsFramework v5: arguments are POSIX-style (`--database MyDb`, `--dry-run=false`), unknown arguments are rejected, and endpoint/credential requirements are declared as argument rules in `GetArguments()` rather than checked in `OnExecute()`.

## CI/CD

Two GitHub Actions workflows in `.github/workflows/`:

- **Benday.CosmosDb.yml**: unit tests → integration tests (Cosmos DB emulator + Azurite containers) → NuGet deploy
- **Benday.Identity.CosmosDb.yml**: build + unit tests → NuGet deploy (pushes both Identity and Identity.UI packages); a separate `browser-tests` job runs the Playwright tests against the emulator and uploads the screenshots as an artifact (it does not gate the deploy)

Both deploy to nuget.org using `NUGET_API_KEY` secret with `nuget-deploy` environment approval gate.

## Important Notes

- Integration tests require Azure Cosmos DB Linux emulator on localhost:8081 (see EMULATOR-SETUP.md)
- `AzureCosmosDisableNewtonsoftJsonCheck` MSBuild property required in any project referencing Benday.CosmosDb
- The library defaults to non-hierarchical partition keys unless `UseHierarchicalPartitionKey` is set to true
- Blob attachment support via `IBlobOwner` on `TenantItemBase` — works with Benday.BlobStorage package
- v5→v6 migration guide in MIGRATION-v6.md (can be used as AI agent prompt)