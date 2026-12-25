// Mock Interview Coach — Cosmos DB session store (Week 3).
//
// Config-driven only: connection string from user-secrets / env /
// Key Vault. Nobody creates a Cosmos account from code — Pragnya
// creates it in the portal if she chooses (see DEPLOY_AZURE.md), and
// until then the local file store runs. A placeholder connection
// string counts as not configured (see CoachConfig), so this class is
// only constructed with a real value.
//
// One container, partition key /id: a session is one document, read
// and written whole — the document shape the plan chose Cosmos for.

using Microsoft.Azure.Cosmos;
using Newtonsoft.Json;

namespace MockInterviewCoach.Api;

public sealed class CosmosSessionStore : ISessionStore
{
    private readonly CoachConfig _config;
    private readonly Lazy<Task<Container>> _container;

    public string Kind => "cosmos-db";

    public CosmosSessionStore(CoachConfig config)
    {
        _config = config;
        _container = new Lazy<Task<Container>>(InitAsync);
    }

    private async Task<Container> InitAsync()
    {
        var client = new CosmosClient(_config.CosmosConnectionString, new CosmosClientOptions
        {
            SerializerOptions = new CosmosSerializationOptions
            {
                PropertyNamingPolicy = CosmosPropertyNamingPolicy.CamelCase,
            },
        });
        var db = await client.CreateDatabaseIfNotExistsAsync(_config.CosmosDatabase);
        var container = await db.Database.CreateContainerIfNotExistsAsync(
            new ContainerProperties(_config.CosmosContainer, "/id"));
        return container.Container;
    }

    // Cosmos needs a lowercase "id" property; the Drill record's Id
    // serializes to "id" under the camelCase policy above.
    private sealed class DrillDocument
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        public Drill Drill { get; set; } = null!;
    }

    public async Task<Drill> CreateAsync(string mode, string[] questionIds, CancellationToken ct = default)
    {
        var drill = new Drill(
            Id: Guid.NewGuid().ToString("N")[..12],
            Mode: mode,
            QuestionIds: questionIds,
            Answers: new List<DrillAnswer>(),
            StartedAtUtc: DateTime.UtcNow);
        await SaveAsync(drill, ct);
        return drill;
    }

    public async Task<Drill?> GetAsync(string id, CancellationToken ct = default)
    {
        var container = await _container.Value;
        try
        {
            var response = await container.ReadItemAsync<DrillDocument>(id, new PartitionKey(id), cancellationToken: ct);
            return response.Resource.Drill;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task SaveAsync(Drill drill, CancellationToken ct = default)
    {
        var container = await _container.Value;
        await container.UpsertItemAsync(
            new DrillDocument { Id = drill.Id, Drill = drill },
            new PartitionKey(drill.Id), cancellationToken: ct);
    }

    public async Task<IReadOnlyList<Drill>> ListAsync(CancellationToken ct = default)
    {
        var container = await _container.Value;
        var results = new List<Drill>();
        using var iterator = container.GetItemQueryIterator<DrillDocument>(
            new QueryDefinition("SELECT * FROM c"));
        while (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(ct);
            results.AddRange(page.Select(d => d.Drill));
        }
        return results.OrderBy(d => d.StartedAtUtc).ToList();
    }

    public async Task<int> DeleteAllAsync(CancellationToken ct = default)
    {
        var container = await _container.Value;
        var all = await ListAsync(ct);
        foreach (var drill in all)
            await container.DeleteItemAsync<DrillDocument>(drill.Id, new PartitionKey(drill.Id), cancellationToken: ct);
        return all.Count;
    }
}
