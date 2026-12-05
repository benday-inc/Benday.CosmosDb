# Benday.Identity.CosmosDb

ASP.NET Core Identity implementation using Azure Cosmos DB as the backing store. Built on top of the [Benday.CosmosDb](https://www.nuget.org/packages/Benday.CosmosDb) repository pattern library.

## Packages

| Package | Description |
|---|---|
| **Benday.Identity.CosmosDb** | Core identity models, stores, DI registration (`AddCosmosIdentity`), email sender interface, configuration, claim definitions, and admin seeding utility |
| **Benday.Identity.CosmosDb.UI** | Pre-built Razor Pages for account management (My Account, Edit Profile, Change Password, Manage Passkeys) and admin dashboard (Users, Roles, Claim Definitions), RedirectToLogin Blazor component, and `AddCosmosIdentityWithUI` convenience method |

## Features

- Full ASP.NET Core Identity support with Cosmos DB storage
- User management (create, update, delete, find)
- Role-based access control
- Claims-based authorization
- Account lockout protection
- Two-factor authentication (2FA) support
- External login providers (Google, Facebook, Microsoft, etc.)
- Phone number verification
- Security stamp management for token invalidation
- LINQ query support
- **One-line registration** via `AddCosmosIdentity()` (core package)
- **Admin user seeding utility** via `CosmosIdentitySeeder` (core package)
- **User profile fields**: FirstName and LastName on `CosmosIdentityUser`
- **Pre-built account pages**: Login, Logout, AccessDenied, Register, ChangePassword, ForgotPassword, ResetPassword, ConfirmEmail, ManagePasskeys (UI package)
- **My Account hub page** with links to profile, security, and admin sections (UI package)
- **Edit Profile page** for updating name and phone number (UI package)
- **Admin dashboard** with full user management (create, edit, lock/unlock, reset password, delete), role management (CRUD), claim definition management (CRUD with allowed values), user role assignment, and user claim assignment (UI package)
- **Claim definitions** (`CosmosIdentityClaimDefinition`) for defining available claim types with optional allowed values (core package)
- **Pluggable email sender** via `ICosmosIdentityEmailSender` with no-op default (core + UI packages)
- **Private site support** via `AllowRegistration` option (disables registration page)
- **Admin authorization** via configurable `AdminRoleName` option and `CosmosIdentityAdmin` policy
- **RedirectToLogin Blazor component** (UI package)
- **Cookie configuration** via `AddCosmosIdentityWithUI()` (UI package)

## Quick Start with UI (Recommended)

Install the UI package (includes the core package):

```bash
dotnet add package Benday.Identity.CosmosDb.UI
```

Register everything in `Program.cs`:

```csharp
using Benday.Identity.CosmosDb.UI;
using Benday.CosmosDb.Utilities;

var cosmosConfig = builder.Configuration.GetCosmosConfig();

builder.Services.AddCosmosIdentityWithUI(cosmosConfig);
builder.Services.AddRazorPages();

// ...

app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
```

That's it. No partition key knowledge, no store registration, no cookie configuration. Login/logout pages work out of the box.

## Quick Start without UI (Web API, Console, etc.)

Install the core package only:

```bash
dotnet add package Benday.Identity.CosmosDb
```

Register stores and Identity in `Program.cs`:

```csharp
using Benday.Identity.CosmosDb;
using Benday.CosmosDb.Utilities;

var cosmosConfig = builder.Configuration.GetCosmosConfig();

builder.Services.AddCosmosIdentity(cosmosConfig)
    .AddDefaultTokenProviders();
```

This registers the Cosmos DB user/role stores and ASP.NET Core Identity, but does not configure cookies or provide login pages. Configure authentication separately as needed (e.g., JWT bearer tokens for APIs).

### Container Names

By default, both `AddCosmosIdentity` and `AddCosmosIdentityWithUI` store users and roles in the container specified by your `CosmosConfig` (i.e., `CosmosConfiguration:ContainerName` from appsettings). Users and roles coexist in the same container, separated by the hierarchical partition key's entity type value.

You can override the container names if you want separate containers:

```csharp
builder.Services.AddCosmosIdentityWithUI(cosmosConfig,
    options =>
    {
        options.UsersContainerName = "MyUsers";
        options.RolesContainerName = "MyRoles";
    });
```

### Customization

```csharp
builder.Services.AddCosmosIdentityWithUI(cosmosConfig,
    options =>
    {
        options.CookieName = "MyApp.Auth";
        options.CookieExpiration = TimeSpan.FromDays(30);
    },
    identity =>
    {
        identity.Password.RequiredLength = 12;
        identity.Lockout.MaxFailedAccessAttempts = 3;
    });
```

All available `CosmosIdentityOptions`:

| Option | Default | Description |
|---|---|---|
| `UsersContainerName` | `CosmosConfig.ContainerName` | Container for user documents |
| `RolesContainerName` | `CosmosConfig.ContainerName` | Container for role documents |
| `ClaimDefinitionsContainerName` | `CosmosConfig.ContainerName` | Container for claim definition documents |
| `CookieName` | `"Identity.Auth"` | Authentication cookie name |
| `LoginPath` | `"/Account/Login"` | Login page path |
| `LogoutPath` | `"/Account/Logout"` | Logout page path |
| `AccessDeniedPath` | `"/Account/AccessDenied"` | Access denied page path |
| `CookieExpiration` | 14 days | Cookie expiration time |
| `SlidingExpiration` | `true` | Whether to use sliding expiration |
| `AllowRegistration` | `true` | Whether self-registration is allowed (set `false` for private sites) |
| `AdminRoleName` | `"UserAdmin"` | Role name required for admin pages |
| `RequireConfirmedEmail` | `false` | Whether email confirmation is required before sign-in |
| `ShowRememberMe` | `true` | Whether to show "Remember me" checkbox on login |
| `RememberMeDefaultValue` | `true` | Default checked state of "Remember me" |
| `FromEmailAddress` | `""` | "From" address used by `SmtpCosmosIdentityEmailSender` |
| `EnablePasskeys` | `true` | Whether passkey (WebAuthn) authentication is enabled |
| `PasskeyServerDomain` | `null` | WebAuthn Relying Party ID (domain) |
| `PasskeyResidentKeyRequirement` | `null` | Whether new passkeys must be discoverable: `"required"`, `"preferred"` or `"discouraged"`. Null uses the ASP.NET Core Identity default (`"preferred"`) |
| `PasskeyAuthenticatorNames` | empty | Authenticator names by AAGUID, added to the built-in names used to label unnamed passkeys |
| `LoginPageMessage` | `null` | Optional informational message rendered above the sign-in form on the UI package's login page. Hidden when null/empty |

### Blazor Server: RedirectToLogin

In your `App.razor` or route component:

```razor
<AuthorizeRouteView RouteData="routeData" DefaultLayout="typeof(MainLayout)">
    <NotAuthorized>
        <RedirectToLogin />
    </NotAuthorized>
</AuthorizeRouteView>
```

### Seed Admin User

In `Program.cs` (works with both core and UI packages):

```csharp
using Benday.Identity.CosmosDb;

if (args.Contains("--seed-admin"))
{
    await CosmosIdentitySeeder.SeedAdminUserInteractive(app.Services);
    return;
}
```

Then run: `dotnet run -- --seed-admin`

### Email Sender

Password reset and email confirmation require an email sender. The library ships with a no-op default (`NoOpCosmosIdentityEmailSender`) so everything compiles and runs out of the box, but no emails are actually sent.

**Option 1: Built-in SMTP sender**

The core package includes `SmtpCosmosIdentityEmailSender`. Register it with a configured `SmtpClient` and set `FromEmailAddress`:

```csharp
// Configure SmtpClient
builder.Services.AddSingleton(new SmtpClient("smtp.yourserver.com")
{
    Port = 587,
    Credentials = new NetworkCredential("user", "password"),
    EnableSsl = true
});

// Register the SMTP sender BEFORE AddCosmosIdentityWithUI
builder.Services.AddSingleton<ICosmosIdentityEmailSender, SmtpCosmosIdentityEmailSender>();

// AddCosmosIdentityWithUI uses TryAddSingleton, so it won't overwrite yours
builder.Services.AddCosmosIdentityWithUI(cosmosConfig,
    options =>
    {
        options.FromEmailAddress = "noreply@yourapp.com";
    });
```

**Option 2: Custom implementation**

For other providers (SendGrid, Amazon SES, etc.), implement `ICosmosIdentityEmailSender` and register it **before** calling `AddCosmosIdentityWithUI()`:

```csharp
using Benday.Identity.CosmosDb;

public class SendGridEmailSender : ICosmosIdentityEmailSender
{
    public async Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        // Your SendGrid / SES / etc. implementation here
    }
}
```

```csharp
builder.Services.AddSingleton<ICosmosIdentityEmailSender, SendGridEmailSender>();
builder.Services.AddCosmosIdentityWithUI(cosmosConfig);
```

If no custom sender is registered, the no-op default is used and password reset / email confirmation flows will silently skip sending.

### Account Pages

The UI package provides a **My Account** hub page at `/Account` that links to all account management features. This is the page you'd link to from your app's navbar.

**Account pages:**

| Page | Path | Description |
|---|---|---|
| My Account | `/Account` | Hub page with links to profile, security, and admin |
| Edit Profile | `/Account/EditProfile` | Update first name, last name, phone number |
| Change Password | `/Account/ChangePassword` | Change your password |
| Manage Passkeys | `/Account/ManagePasskeys` | Add/remove passkeys (when enabled) |

### Admin Pages

The UI package includes a full admin dashboard at `/Admin`. All admin pages are protected by the `CosmosIdentityAdmin` authorization policy, which requires the role specified by `AdminRoleName` (default: `"UserAdmin"`). The admin link appears on the My Account page only for users in the admin role.

**Admin pages:**

| Page | Path | Description |
|---|---|---|
| Admin Dashboard | `/Admin` | Hub page for all admin features |
| Users | `/Admin/Users` | Search and list users |
| Create User | `/Admin/Users/Create` | Create a new user account |
| Edit User | `/Admin/Users/Edit?id=` | Edit profile, lock/unlock, reset password, delete |
| User Roles | `/Admin/Users/Roles?id=` | Assign/remove roles for a user |
| User Claims | `/Admin/Users/Claims?id=` | Assign/remove claims (uses claim definitions) |
| Roles | `/Admin/Roles` | Create and delete security roles |
| Claim Definitions | `/Admin/ClaimDefinitions` | Define claim types and allowed values |
| Edit Claim Def | `/Admin/ClaimDefinitions/Edit?id=` | Create/edit a claim definition |

**Claim Definitions** allow you to define the available claim types and optional allowed values. When assigning claims to users, the admin UI presents dropdowns from these definitions instead of requiring free-text entry.

To grant admin access, assign the admin role to a user. The `CosmosIdentitySeeder` automatically assigns both the `"Admin"` role and your configured `AdminRoleName` role when seeding.

To customize the admin role name:

```csharp
builder.Services.AddCosmosIdentityWithUI(cosmosConfig,
    options =>
    {
        options.AdminRoleName = "SuperAdmin";
    });
```

### Private Sites

To disable self-registration (e.g., for internal or invite-only applications):

```csharp
builder.Services.AddCosmosIdentityWithUI(cosmosConfig,
    options =>
    {
        options.AllowRegistration = false;
    });
```

When `AllowRegistration` is `false`, the Register page returns a 404 and the "Create an account" link is hidden from the login page.

## Dependencies

- [Benday.CosmosDb](https://www.nuget.org/packages/Benday.CosmosDb) - Cosmos DB repository pattern library
- Microsoft.Extensions.Identity.Core

## Implemented Interfaces

### User Store (`CosmosDbUserStore`)
- `IUserStore<CosmosIdentityUser>`
- `IUserPasswordStore<CosmosIdentityUser>`
- `IUserEmailStore<CosmosIdentityUser>`
- `IUserRoleStore<CosmosIdentityUser>`
- `IUserSecurityStampStore<CosmosIdentityUser>`
- `IUserLockoutStore<CosmosIdentityUser>`
- `IUserClaimStore<CosmosIdentityUser>`
- `IUserTwoFactorStore<CosmosIdentityUser>`
- `IUserPhoneNumberStore<CosmosIdentityUser>`
- `IUserAuthenticatorKeyStore<CosmosIdentityUser>`
- `IUserTwoFactorRecoveryCodeStore<CosmosIdentityUser>`
- `IUserLoginStore<CosmosIdentityUser>`
- `IUserPasskeyStore<CosmosIdentityUser>`
- `IQueryableUserStore<CosmosIdentityUser>`

### Role Store (`CosmosDbRoleStore`)
- `IRoleStore<CosmosIdentityRole>`
- `IRoleClaimStore<CosmosIdentityRole>`
- `IQueryableRoleStore<CosmosIdentityRole>`

### Claim Definition Store (`CosmosDbClaimDefinitionStore`)
- `ICosmosDbClaimDefinitionStore` - CRUD operations for claim type definitions with allowed values

### Claims Principal Factory
- `DefaultUserClaimsPrincipalFactory` - A default implementation that adds role claims to the identity.

## Domain Models

### CosmosIdentityUser
The user entity with support for:
- First name and last name
- Username and email (with automatic normalization)
- Password hash
- Security stamp and concurrency stamp
- Phone number with confirmation
- Two-factor authentication (authenticator key, recovery codes)
- Account lockout
- Claims collection
- External login providers
- Passkeys (WebAuthn/FIDO2)

### CosmosIdentityRole
The role entity with support for:
- Role name (with automatic normalization)
- Concurrency stamp
- Claims collection

## Partition Key Strategy

All identity entities use a "SYSTEM" tenant ID by default, meaning all users and roles are stored in the same logical partition. This simplifies queries and works well for most applications. If you need a different partitioning strategy, you can override the `SystemTenantItem` base class.

## Migration from Earlier Versions

### v5.x to v6.x

v6.0 aligns with the Benday.CosmosDb v6 core library. Key changes:

- `CosmosIdentityConstants.SystemOwnerId` renamed to `CosmosIdentityConstants.SystemTenantId`
- `CosmosIdentityOptions.IdentityOwnerId` renamed to `CosmosIdentityOptions.IdentityTenantId`
- Underlying partition key path changed from `/pk,/discriminator` to `/tenantId,/entityType`
- See [MIGRATION-v6.md](../MIGRATION-v6.md) for the complete core library migration guide

### v1.x to v2.x

v2.0 is a breaking change. All identity classes have been renamed to avoid namespace collisions with `Microsoft.AspNetCore.Identity`:

| v1.x | v2.0 |
|---|---|
| `IdentityUser` | `CosmosIdentityUser` |
| `IdentityRole` | `CosmosIdentityRole` |
| `IdentityConstants` | `CosmosIdentityConstants` |
| `IdentityClaim` | `CosmosIdentityClaim` |
| `IdentityUserClaim` | `CosmosIdentityUserClaim` |
| `IdentityUserLogin` | `CosmosIdentityUserLogin` |

**Using aliases are no longer needed.** You can remove any `using IdentityUser = Benday.Identity.CosmosDb.IdentityUser;` directives.

## License

MIT License - see LICENSE file for details.
