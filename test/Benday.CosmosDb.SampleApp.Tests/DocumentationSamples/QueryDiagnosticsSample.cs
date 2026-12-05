using System.Collections.ObjectModel;
using System.Net;
using System.Text.Json;
using Benday.CosmosDb.Diagnostics;
using Benday.CosmosDb.SampleApp.Api;
using Benday.CosmosDb.SampleApp.Api.DomainModels;
using Benday.CosmosDb.SampleApp.Api.Repositories;
using Benday.CosmosDb.Utilities;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Benday.CosmosDb.SampleApp.Tests.DocumentationSamples;

/// <summary>
/// Runs a fixed set of repository operations and saves the query diagnostics log that
/// they produce. The log excerpts in the README come from this test, run against a real
/// Azure Cosmos DB account.
/// </summary>
/// <remarks>
/// <para>
/// The test only runs when the COSMOS_DIAGNOSTICS_SAMPLE_CONFIG environment variable
/// names a JSON settings file with a "CosmosConfiguration" section, for example the
/// sample app's appsettings.unversioned.json. It uses that account and database, but
/// works in its own container, <see cref="ContainerName"/>, which it deletes and
/// recreates. It does not touch any other container.
/// </para>
/// <para>
/// An account that only allows Microsoft Entra ID sign-in (UseDefaultAzureCredential)
/// does not let the SDK create, change or delete containers. For such an account, create
/// the container first (partition key paths /tenantId and /entityType). The test then
/// leaves the container in place and stops before the after-index run. Add the composite
/// index that the log recommends, and run the test again with
/// COSMOS_DIAGNOSTICS_SAMPLE_STEP=after-index to write the second log.
/// </para>
/// <para>
/// The Cosmos DB emulator reports a request charge of 1 for everything and returns
/// empty index metrics, so use a real account to refresh the README. From the
/// repository root:
/// </para>
/// <code>
/// COSMOS_DIAGNOSTICS_SAMPLE_CONFIG=$PWD/samples/Benday.CosmosDb.SampleApp.WebUi/appsettings.unversioned.json \
/// COSMOS_DIAGNOSTICS_SAMPLE_DIR=$PWD/assets/query-diagnostics \
/// dotnet test test/Benday.CosmosDb.SampleApp.Tests/Benday.CosmosDb.SampleApp.Tests.csproj --filter-class "*QueryDiagnosticsSample"
/// </code>
/// </remarks>
public class QueryDiagnosticsSample : TestClassBase
{
    public const string ConfigFileVariable = "COSMOS_DIAGNOSTICS_SAMPLE_CONFIG";
    public const string OutputDirectoryVariable = "COSMOS_DIAGNOSTICS_SAMPLE_DIR";
    public const string StepVariable = "COSMOS_DIAGNOSTICS_SAMPLE_STEP";
    public const string AfterIndexStep = "after-index";

    public const string ContainerName = "DiagnosticsSample";
    public const string PartitionKeyPaths = "/tenantId,/entityType";
    public const string LogFileName = "cosmos-queries.ndjson";
    public const string AfterIndexLogFileName = "cosmos-queries-after-index.ndjson";

    private const string LargeTenant = "contoso";
    private static readonly (string TenantId, int NoteCount)[] Tenants =
    [
        (LargeTenant, 240), ("fabrikam", 60), ("northwind", 60)
    ];

    private const int PersonCount = 20;
    private const string PersonEmail = "person-007@example.com";

    public QueryDiagnosticsSample(ITestOutputHelper output) : base(output)
    {
    }

    [Fact]
    public async Task CaptureQueryDiagnostics()
    {
        var configFile = Environment.GetEnvironmentVariable(ConfigFileVariable);

        if (string.IsNullOrWhiteSpace(configFile))
        {
            Assert.Skip($"Set {ConfigFileVariable} to a settings file to run this sample.");
        }

        var config = new ConfigurationBuilder()
            .AddJsonFile(Path.GetFullPath(configFile), optional: false)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CosmosConfiguration:ContainerName"] = ContainerName,
                ["CosmosConfiguration:PartitionKey"] = PartitionKeyPaths
            })
            .Build()
            .GetCosmosConfig();

        config.UseHierarchicalPartitionKey = true;
        config.CreateStructures = true;

        var outputDirectory =
            Environment.GetEnvironmentVariable(OutputDirectoryVariable) is { Length: > 0 } directory
                ? directory
                : Path.Combine(AppContext.BaseDirectory, "diagnostics-sample");

        Directory.CreateDirectory(outputDirectory);

        var logFile = Path.Combine(outputDirectory, LogFileName);
        var afterIndexLogFile = Path.Combine(outputDirectory, AfterIndexLogFileName);

        if (Environment.GetEnvironmentVariable(StepVariable) == AfterIndexStep)
        {
            // The composite index was added outside of this test.
            File.Delete(afterIndexLogFile);
            await RunAfterIndexQueryAsync(config, afterIndexLogFile);
            return;
        }

        File.Delete(logFile);
        File.Delete(afterIndexLogFile);

        // Seed without a log file, so that the log only holds the operations below.
        await using (var services = CreateServices(config, logFile: null))
        {
            await DeleteContainerAsync(services, config);
            await SeedAsync(services);
        }

        try
        {
            await using (var services = CreateServices(config, logFile))
            {
                await RunOperationsAsync(services);
            }

            var records = ReadLog(logFile);

            Assert.Contains(records, x => x.EventKind == "PointOperation");
            Assert.Contains(records, x => x.EventKind == "FeedResponsePage");
            Assert.Contains(records, x => x.EventKind == "QueryTotal");

            WriteLine($"Wrote {records.Count} records to {logFile}");

            // The emulator has no index advice to act on.
            var recommendation = records
                .Where(x => x.QueryDescription.EndsWith(nameof(SampleNoteRepository.GetNotesWithAttachmentsAsync)))
                .Select(x => GetRecommendedCompositeIndex(x.IndexMetrics))
                .FirstOrDefault(x => x.Count > 0);

            if (recommendation == null)
            {
                WriteLine("No composite index was recommended. Skipping the after-index run.");
                return;
            }

            WriteLine("Recommended composite index: " +
                string.Join(", ", recommendation.Select(x => $"{x.Path} {x.Order}")));

            await using (var services = CreateServices(config, logFile: null))
            {
                if (!await AddCompositeIndexAsync(services, config, recommendation))
                {
                    WriteLine($"This account does not let the SDK change the container. Add the " +
                        $"index, then run again with {StepVariable}={AfterIndexStep}.");
                    return;
                }
            }

            await RunAfterIndexQueryAsync(config, afterIndexLogFile);
        }
        finally
        {
            await using var services = CreateServices(config, logFile: null);

            await DeleteContainerAsync(services, config);
        }
    }

    private async Task RunAfterIndexQueryAsync(CosmosConfig config, string afterIndexLogFile)
    {
        await using (var services = CreateServices(config, afterIndexLogFile))
        {
            await WaitForIndexAsync(GetContainer(services, config));

            var notes = services.GetRequiredService<SampleNoteRepository>();

            await notes.GetNotesWithAttachmentsAsync(LargeTenant);
        }

        WriteLine($"Wrote {ReadLog(afterIndexLogFile).Count} records to {afterIndexLogFile}");
    }

    private static async Task RunOperationsAsync(ServiceProvider services)
    {
        var people = services.GetRequiredService<IPersonRepository>();
        var notes = services.GetRequiredService<SampleNoteRepository>();

        // Point operations
        var person = new Person
        {
            Id = "person-new",
            TenantId = ApiConstants.DEFAULT_TENANT_ID,
            FirstName = "Avery",
            LastName = "Quinn",
            EmailAddress = "avery.quinn@example.com"
        };

        await people.SaveAsync(person);
        await people.GetByIdAsync(person.TenantId, person.Id);

        // Queries inside one partition
        await people.GetPersonByEmailAddress(PersonEmail);
        await people.GetPersonCountAsync();

        // More results than fit in one page
        await notes.GetAllAsync(LargeTenant);

        // One page at a time, with a continuation token
        var firstPage = await notes.GetPagedAsync(LargeTenant, pageSize: 25);
        await notes.GetPagedAsync(LargeTenant, pageSize: 25, firstPage.ContinuationToken);

        // The same filter inside one partition, and then across all of them
        await notes.GetNotesWithAttachmentsAsync(LargeTenant);
        await notes.GetNotesWithAttachmentsForAllTenantsAsync();
    }

    private static async Task SeedAsync(ServiceProvider services)
    {
        var people = services.GetRequiredService<IPersonRepository>();
        var notes = services.GetRequiredService<SampleNoteRepository>();

        string[] subjects = ["Budget", "Hiring", "Launch", "Onboarding", "Roadmap", "Support"];

        foreach (var (tenantId, noteCount) in Tenants)
        {
            await notes.SaveAllAsync(Enumerable.Range(1, noteCount).Select(i => new Note
            {
                Id = $"note-{i:000}",
                TenantId = tenantId,
                Subject = subjects[i % subjects.Length],
                Text = $"Sample note {i:000} for {tenantId}.",
                HasAttachment = i % 3 == 0
            }));
        }

        await people.SaveAllAsync(Enumerable.Range(1, PersonCount).Select(i => new Person
        {
            Id = $"person-{i:000}",
            TenantId = ApiConstants.DEFAULT_TENANT_ID,
            FirstName = "Sample",
            LastName = $"Person {i:000}",
            EmailAddress = $"person-{i:000}@example.com"
        }));
    }

    private static ServiceProvider CreateServices(CosmosConfig config, string? logFile)
    {
        var services = new ServiceCollection();

        services.AddLogging();

        var helper = new CosmosRegistrationHelper(services, config);

        if (logFile != null)
        {
            services.Configure<CosmosFileLogSinkOptions>(options => options.FilePath = logFile);
            helper.WithQueryLogSink<FileCosmosQueryLogSink>();
            helper.ConfigureDiagnosticsDefault(options => options.CaptureIndexMetrics = true);
        }

        helper.RegisterRepository<Person, IPersonRepository, CosmosDbPersonRepository>();
        helper.RegisterRepository<Note, SampleNoteRepository, SampleNoteRepository>();

        return services.BuildServiceProvider();
    }

    private static Container GetContainer(ServiceProvider services, CosmosConfig config)
    {
        return services.GetRequiredService<CosmosClient>()
            .GetContainer(config.DatabaseName, ContainerName);
    }

    private static async Task DeleteContainerAsync(ServiceProvider services, CosmosConfig config)
    {
        try
        {
            await GetContainer(services, config).DeleteContainerAsync();
        }
        catch (CosmosException ex) when (
            ex.StatusCode == HttpStatusCode.NotFound || ex.StatusCode == HttpStatusCode.Forbidden)
        {
            // Nothing to delete, or the container is managed outside of this test.
            // Seeding uses fixed ids, so a container that stays is simply overwritten.
        }
    }

    private async Task<bool> AddCompositeIndexAsync(
        ServiceProvider services, CosmosConfig config, Collection<CompositePath> index)
    {
        var container = GetContainer(services, config);

        var properties = (await container.ReadContainerAsync()).Resource;

        properties.IndexingPolicy.CompositeIndexes.Add(index);

        try
        {
            await container.ReplaceContainerAsync(properties);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.Forbidden)
        {
            return false;
        }

        WriteLine("Added composite index: " +
            string.Join(", ", index.Select(x => $"{x.Path} {x.Order}")));

        await WaitForIndexAsync(container);

        return true;
    }

    // The index is built in the background. Queries only use it once it is complete.
    private static async Task WaitForIndexAsync(Container container)
    {
        var options = new ContainerRequestOptions { PopulateQuotaInfo = true };

        for (var attempt = 0; attempt < 120; attempt++)
        {
            var response = await container.ReadContainerAsync(options);

            var progress = response.Headers["x-ms-documentdb-collection-index-transformation-progress"];

            if (progress == "100")
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        Assert.Fail("The composite index was not built in time.");
    }

    // Index metrics look like this:
    // {"UtilizedIndexes":{...},"PotentialIndexes":{"SingleIndexes":[],"CompositeIndexes":[
    //   {"IndexSpecs":["/hasAttachment ASC","/subject ASC"],"IndexImpactScore":"High"}]}}
    private static Collection<CompositePath> GetRecommendedCompositeIndex(string? indexMetrics)
    {
        var index = new Collection<CompositePath>();

        if (string.IsNullOrWhiteSpace(indexMetrics))
        {
            return index;
        }

        using var document = JsonDocument.Parse(indexMetrics);

        if (!document.RootElement.TryGetProperty("PotentialIndexes", out var potential) ||
            !potential.TryGetProperty("CompositeIndexes", out var composites) ||
            composites.GetArrayLength() == 0)
        {
            return index;
        }

        foreach (var spec in composites[0].GetProperty("IndexSpecs").EnumerateArray())
        {
            var parts = spec.GetString()!.Split(' ');

            index.Add(new CompositePath
            {
                Path = parts[0],
                Order = parts.Length > 1 && parts[1] == "DESC"
                    ? CompositePathSortOrder.Descending
                    : CompositePathSortOrder.Ascending
            });
        }

        return index;
    }

    private static List<LogRecord> ReadLog(string path)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        return File.ReadLines(path)
            .Where(line => line.Length > 0)
            .Select(line => JsonSerializer.Deserialize<LogRecord>(line, options)!)
            .ToList();
    }

    private sealed record LogRecord(string EventKind, string QueryDescription, string? IndexMetrics);
}
