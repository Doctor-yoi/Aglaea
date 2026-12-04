using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Aglaea.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.Tests;

public sealed class ConfigObjectServiceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CoreTestContext _ctx = null!;
    private Guid _grade;
    private Guid _class1;
    private Guid _class2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _ctx = await CoreTestContext.CreateAsync(postgres);
        _grade = _ctx.Org.Add(_ctx.Org.RootId, "高一");
        _class1 = _ctx.Org.Add(_grade, "1班");
        _class2 = _ctx.Org.Add(_grade, "2班");
    }

    public async ValueTask DisposeAsync() => await _ctx.DisposeAsync();

    private async Task<T> WithServiceAsync<T>(Func<ConfigObjectService, Task<T>> action)
    {
        await using var scope = _ctx.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ConfigObjectService>());
    }

    private Task DrainAsync() => _ctx.Services.GetRequiredService<ManifestRefreshQueue>().DrainAsync(Ct);

    [Theory]
    [InlineData(ConfigKind.Subject, "not json")]
    [InlineData(ConfigKind.Subject, "[1,2]")]
    [InlineData(ConfigKind.Policy, """{"AllowExitManagement":"no"}""")]
    public async Task RejectsInvalidContent(ConfigKind kind, string content)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            WithServiceAsync(s => s.CreateAsync(kind, "测试", null, content, Ct)));
        Assert.Equal("classisland_config_invalid", ex.Code);
    }

    [Fact]
    public async Task UsesKeyOnlyForProfileItems()
    {
        var key = Guid.NewGuid();
        var subject = await WithServiceAsync(s => s.CreateAsync(ConfigKind.Subject, "语文", key, "{}", Ct));
        var policy = await WithServiceAsync(s => s.CreateAsync(ConfigKind.Policy, "策略", key, "{}", Ct));

        Assert.Equal(key, subject.Key);
        Assert.Equal(policy.Id, policy.Key);
    }

    [Fact]
    public async Task NotifiesOnlineClientsWhoseConfigChanged()
    {
        var inClass1 = _ctx.Clients.Add(_class1, online: true);
        var inClass2 = _ctx.Clients.Add(_class2, online: true);
        _ctx.Clients.Add(_class1, online: false);
        var subject = await WithServiceAsync(s => s.CreateAsync(ConfigKind.Subject, "语文", null, "{}", Ct));

        var assignment = await WithServiceAsync(s =>
            s.AssignAsync(subject.Id, ConfigTargetType.OrgNode, _class1, Ct));
        await DrainAsync();
        Assert.Equal([inClass1.Cuid], _ctx.Channel.Drain());

        await WithServiceAsync(s => s.UpdateAsync(subject.Id, "语文", """{"Name":"语文"}""", Ct));
        await DrainAsync();
        Assert.Equal([inClass1.Cuid], _ctx.Channel.Drain());

        // 内容没有变化时不通知。
        await WithServiceAsync(s => s.UpdateAsync(subject.Id, "改名", """{"Name":"语文"}""", Ct));
        await DrainAsync();
        Assert.Empty(_ctx.Channel.Drain());

        await WithServiceAsync(async s =>
        {
            await s.UnassignAsync(assignment.Id, Ct);
            return 0;
        });
        await DrainAsync();
        Assert.Equal([inClass1.Cuid], _ctx.Channel.Drain());
        Assert.DoesNotContain(inClass2.Cuid, _ctx.Channel.Drain());
    }

    [Fact]
    public async Task NotifiesClientWhenItComesOnline()
    {
        var client = _ctx.Clients.Add(_class1, online: true);
        var queue = _ctx.Services.GetRequiredService<ManifestRefreshQueue>();

        await queue.OnClientEventAsync(new ClientEvent(ClientEventKind.Online, client.ClientId, client.Cuid,
            _class1), Ct);
        await DrainAsync();

        Assert.Equal([client.Cuid], _ctx.Channel.Drain());
    }

    [Fact]
    public async Task RejectsDuplicateAndMissingTargets()
    {
        var subject = await WithServiceAsync(s => s.CreateAsync(ConfigKind.Subject, "语文", null, "{}", Ct));
        await WithServiceAsync(s => s.AssignAsync(subject.Id, ConfigTargetType.OrgNode, _grade, Ct));

        var duplicate = await Assert.ThrowsAsync<DomainException>(() =>
            WithServiceAsync(s => s.AssignAsync(subject.Id, ConfigTargetType.OrgNode, _grade, Ct)));
        Assert.Equal("classisland_assignment_exists", duplicate.Code);
        var missing = await Assert.ThrowsAsync<DomainException>(() =>
            WithServiceAsync(s => s.AssignAsync(subject.Id, ConfigTargetType.Client, Guid.NewGuid(), Ct)));
        Assert.Equal("classisland_target_not_found", missing.Code);

        await WithServiceAsync(async s =>
        {
            await s.DeleteAsync(subject.Id, Ct);
            return 0;
        });
        Assert.Empty(await WithServiceAsync(s => s.GetTargetAssignmentsAsync(ConfigTargetType.OrgNode, _grade, Ct)));
    }
}
