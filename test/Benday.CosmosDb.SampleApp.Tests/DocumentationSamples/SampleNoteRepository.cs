using Benday.CosmosDb.Diagnostics;
using Benday.CosmosDb.Repositories;
using Benday.CosmosDb.SampleApp.Api.DomainModels;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Benday.CosmosDb.SampleApp.Tests.DocumentationSamples;

/// <summary>
/// Note repository for <see cref="QueryDiagnosticsSample"/>. It adds a query that the
/// default indexing policy serves poorly, so that the index metrics have something to
/// recommend, and a query that crosses partitions.
/// </summary>
public class SampleNoteRepository(
    IOptions<CosmosRepositoryOptions<Note>> options,
    CosmosClient client,
    ILogger<SampleNoteRepository> logger,
    ICosmosQueryLogSink? sink = null,
    CosmosDiagnosticsRegistry? diagnosticsRegistry = null) :
    CosmosTenantItemRepository<Note>(options, client, logger, sink, diagnosticsRegistry)
{
    /// <summary>
    /// Gets a tenant's notes that have an attachment, ordered by subject. A filter on one
    /// property with an ORDER BY on another runs faster with a composite index.
    /// </summary>
    public async Task<List<Note>> GetNotesWithAttachmentsAsync(string tenantId)
    {
        var queryContext = await GetQueryContextAsync(tenantId);

        var query = queryContext.Queryable
            .Where(x => x.HasAttachment == true)
            .OrderBy(x => x.Subject);

        return await GetResultsAsync(
            query, GetQueryDescription(), queryContext.PartitionKey);
    }

    /// <summary>
    /// Gets every tenant's notes that have an attachment. There is no partition key, so
    /// this is a cross-partition query.
    /// </summary>
    public async Task<List<Note>> GetNotesWithAttachmentsForAllTenantsAsync()
    {
#pragma warning disable CS0618 // The cross-partition query is the point of this method.
        var queryContext = await GetQueryContextAsync();
#pragma warning restore CS0618

        var query = queryContext.Queryable
            .Where(x => x.EntityType == EntityType && x.HasAttachment == true);

        return await GetResultsAsync(
            query, GetQueryDescription(), queryContext.PartitionKey);
    }
}
