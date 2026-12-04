using Aglaea.Kernel.Data;
using Aglaea.Kernel.Plugins;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Data;
using Aglaea.Testing;

namespace Aglaea.Kernel.Tests.Plugins;

public sealed class PluginDataTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly List<AglaeaDbContext> _contexts = [];
    private Func<AglaeaDbContext> _createDb = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _createDb = await postgres.CreateKernelDatabaseAsync();

    public async ValueTask DisposeAsync()
    {
        foreach (var db in _contexts)
        {
            await db.DisposeAsync();
        }
    }

    private IPluginStore<AglaeaPlugin> NewStore(string pluginId)
    {
        var db = _createDb();
        _contexts.Add(db);
        return new PluginStore<AglaeaPlugin>(pluginId, db, TimeProvider.System);
    }

    [Theory]
    [InlineData("aglaea.plugins.profiles", "plugin_aglaea_plugins_profiles")]
    [InlineData("some-vendor.my-plugin", "plugin_some_vendor_my_plugin")]
    [InlineData("x", "plugin_x")]
    public void DerivesSchemaNameFromPluginId(string pluginId, string expected)
    {
        Assert.Equal(expected, PluginDatabase.GetSchemaName(pluginId));
    }

    [Fact]
    public void TruncatesLongSchemaNamesWithHash()
    {
        var prefix = new string('a', 70);
        var first = PluginDatabase.GetSchemaName(prefix + ".one");
        var second = PluginDatabase.GetSchemaName(prefix + ".two");

        Assert.Equal(63, first.Length);
        Assert.Equal(63, second.Length);
        Assert.StartsWith("plugin_aaa", first);
        Assert.NotEqual(first, second);
        Assert.Equal(first, PluginDatabase.GetSchemaName(prefix + ".one"));
    }

    [Fact]
    public async Task StoresValuesPerPlugin()
    {
        var store = NewStore("aglaea.test.a");
        var other = NewStore("aglaea.test.b");

        Assert.Null(await store.GetAsync<Settings>("settings", Ct));
        Assert.Equal(0, await store.GetAsync<int>("missing", Ct));

        await store.SetAsync("settings", new Settings("你好", [1, 2]), Ct);
        await store.SetAsync("settings", new Settings("更新", [3]), Ct);
        await other.SetAsync("settings", new Settings("其它插件", []), Ct);

        var settings = (await NewStore("aglaea.test.a").GetAsync<Settings>("settings", Ct))!;
        Assert.Equal("更新", settings.Title);
        Assert.Equal([3], settings.Values);
        Assert.Equal("其它插件", (await other.GetAsync<Settings>("settings", Ct))!.Title);

        Assert.True(await store.DeleteAsync("settings", Ct));
        Assert.False(await store.DeleteAsync("settings", Ct));
        Assert.Null(await store.GetAsync<Settings>("settings", Ct));
        Assert.NotNull(await other.GetAsync<Settings>("settings", Ct));
    }

    [Fact]
    public async Task ListsKeysByOrdinalPrefix()
    {
        var store = NewStore("aglaea.test.keys");
        foreach (var key in new[] { "b/2", "a%/1", "b/1", "a_/1", "c" })
        {
            await store.SetAsync(key, true, Ct);
        }

        await NewStore("aglaea.test.other").SetAsync("b/3", true, Ct);

        Assert.Equal(["a%/1", "a_/1", "b/1", "b/2", "c"], await store.ListKeysAsync(cancellationToken: Ct));
        Assert.Equal(["b/1", "b/2"], await store.ListKeysAsync("b/", Ct));
        Assert.Equal(["a%/1"], await store.ListKeysAsync("a%", Ct));
        Assert.Empty(await store.ListKeysAsync("z", Ct));
    }

    [Fact]
    public async Task RejectsInvalidKeys()
    {
        var store = NewStore("aglaea.test.invalid");

        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync("", 1, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.SetAsync(new string('k', PluginDatabase.MaxStoreKeyLength + 1), 1, Ct));
    }

    private sealed record Settings(string Title, int[] Values);
}
