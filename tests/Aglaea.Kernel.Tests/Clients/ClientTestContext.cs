using System.Collections.Concurrent;
using Aglaea.Kernel.Clients;
using Aglaea.Kernel.Data;
using Aglaea.Kernel.Organization;
using Aglaea.PluginSdk.Clients;
using Aglaea.Testing;
using Microsoft.Extensions.Options;

namespace Aglaea.Kernel.Tests.Clients;

internal sealed class RecordingEventPublisher : IClientEventPublisher
{
    public ConcurrentQueue<ClientEvent> Events { get; } = new();

    public void Publish(ClientEvent clientEvent) => Events.Enqueue(clientEvent);

    public List<ClientEventKind> Kinds() => Events.Select(e => e.Kind).ToList();

    public void Clear() => Events.Clear();
}

/// <summary>
/// 客户端测试共用的数据库、时间与会话状态。
/// </summary>
internal sealed class ClientTestContext : IAsyncDisposable
{
    private readonly List<AglaeaDbContext> _contexts = [];
    private readonly Func<AglaeaDbContext> _createDb;

    private ClientTestContext(Func<AglaeaDbContext> createDb)
    {
        _createDb = createDb;
        Sessions = new ClientSessionTracker(Options, Time);
    }

    public TestTimeProvider Time { get; } = new();

    public ClientRegistryOptions Settings { get; } = new();

    public IOptions<ClientRegistryOptions> Options => Microsoft.Extensions.Options.Options.Create(Settings);

    public ClientSessionTracker Sessions { get; }

    public RecordingEventPublisher Events { get; } = new();

    public static async Task<ClientTestContext> CreateAsync(PostgresFixture postgres) =>
        new(await postgres.CreateKernelDatabaseAsync());

    public AglaeaDbContext NewDb()
    {
        var db = _createDb();
        lock (_contexts)
        {
            _contexts.Add(db);
        }

        return db;
    }

    public ClientRegistry NewRegistry()
    {
        var db = NewDb();
        return new ClientRegistry(db, new EnrollmentCodeService(db, Time), Sessions, Events, Options, Time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ClientRegistry>.Instance);
    }

    public ClientService NewClientService() => new(NewDb(), Sessions, Events);

    public OrgService NewOrgService() => new(NewDb(), Time);

    public EnrollmentCodeService NewEnrollmentCodeService() => new(NewDb(), Time);

    public async ValueTask DisposeAsync()
    {
        foreach (var db in _contexts)
        {
            await db.DisposeAsync();
        }
    }
}
