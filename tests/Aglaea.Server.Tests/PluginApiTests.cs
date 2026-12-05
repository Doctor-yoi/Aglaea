using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aglaea.Kernel.Plugins;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Plugins;
using Aglaea.Server.Plugins;
using Aglaea.Server.Tests.Infrastructure;
using Aglaea.Testing;
using Microsoft.EntityFrameworkCore;
using static Aglaea.Server.Tests.Infrastructure.AuthApi;

namespace Aglaea.Server.Tests;

public sealed class PluginApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string SampleId = "aglaea.test.sample";
    private const string SampleAssembly = "Aglaea.TestPlugins.Sample.dll";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private AglaeaServerFactory _factory = new(postgres);
    private string _rootToken = null!;
    private HttpClient _root = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var client = _factory.CreateClient();
        _rootToken = (await SetupAsync(client)).AccessToken;
        _root = _factory.CreateClient(_rootToken);
    }

    public async ValueTask DisposeAsync()
    {
        _root.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task RestartAsync()
    {
        _root.Dispose();
        _factory = await _factory.RestartAsync();
        // 数据保护密钥保存在数据库中，重启前签发的令牌仍然有效。
        _root = _factory.CreateClient(_rootToken);
    }

    private static MultipartFormDataContent PackageContent(Stream package, string fileName = "sample.cipx")
    {
        var content = new MultipartFormDataContent();
        content.Add(new StreamContent(package), "package", fileName);
        return content;
    }

    private static MemoryStream SamplePackage(string version = "1.0.0") =>
        new TestPackageBuilder()
            .WithManifest($"""
                id: {SampleId}
                name: 示例插件
                version: {version}
                apiVersion: {SdkInfo.ApiVersion}
                author: tester
                entranceAssembly: {SampleAssembly}
                host: {PluginManifest.AglaeaHost}
                web:
                  entry: web/index.js
                permissions:
                  - id: sample.use
                    name: 使用示例
                    description: 测试权限
                """)
            .WithEntry(SampleAssembly,
                File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "test-plugins", SampleAssembly)))
            .WithEntry("web/index.js", "export default {};")
            .Build();

    private async Task<PluginListDto> ListAsync()
    {
        var response = await _root.GetAsync("/api/v1/plugins", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PluginListDto>(Json, Ct))!;
    }

    private async Task<PluginDto?> FindAsync() => (await ListAsync()).Items.SingleOrDefault(p => p.Id == SampleId);

    [Fact]
    public async Task ManagesPluginLifecycleAcrossRestarts()
    {
        Assert.Empty((await ListAsync()).Items);

        using var package = SamplePackage();
        var uploaded = await _root.PostAsync("/api/v1/plugins", PackageContent(package), Ct);
        Assert.Equal(HttpStatusCode.Accepted, uploaded.StatusCode);
        var staged = (await uploaded.Content.ReadFromJsonAsync<PluginDto>(Json, Ct))!;
        Assert.Equal(PluginPendingAction.Install, staged.PendingAction);
        Assert.Null(staged.Status);
        Assert.Equal("1.0.0", staged.PendingVersion);
        Assert.Equal("sample.use", Assert.Single(staged.Permissions).Id);
        Assert.True((await ListAsync()).RestartRequired);
        Assert.Equal(HttpStatusCode.NotFound, (await _root.GetAsync("/sample/greet", Ct)).StatusCode);

        await RestartAsync();
        var loaded = (await FindAsync())!;
        Assert.Equal(PluginStatus.Loaded, loaded.Status);
        Assert.Equal(PluginPendingAction.None, loaded.PendingAction);
        Assert.False(loaded.IsBuiltin);
        Assert.True(loaded.HasWeb);
        Assert.False((await ListAsync()).RestartRequired);
        Assert.Equal("Hello, sample", await _root.GetStringAsync("/sample/greet", Ct));

        // 插件前端入口对所有登录用户可见，且可以访问。
        var (_, user) = await _factory.CreateUserClientAsync("viewer");
        var entries = await user.GetFromJsonAsync<List<PluginWebEntryDto>>("/api/v1/plugins/web-entries", Ct);
        var entry = Assert.Single(entries!);
        Assert.Equal($"/plugins-web/{SampleId}/index.js", entry.EntryUrl);
        Assert.Equal("export default {};", await user.GetStringAsync(entry.EntryUrl, Ct));
        user.Dispose();

        // 插件端点的写操作记录在操作日志中，来源为插件 ID。
        Assert.Equal(HttpStatusCode.OK, (await _root.PostAsync("/sample/echo?text=hi", null, Ct)).StatusCode);
        await WaitForAsync(async () => await _factory.WithDbAsync(db =>
            db.OperationLogs.AnyAsync(l => l.Action == "SampleEcho" && l.Source == SampleId, Ct)));

        Assert.Equal(HttpStatusCode.OK, (await _root.PostAsync($"/api/v1/plugins/{SampleId}/disable", null, Ct)).StatusCode);
        Assert.Equal(PluginPendingAction.Disable, (await FindAsync())!.PendingAction);
        await RestartAsync();
        var disabled = (await FindAsync())!;
        Assert.Equal(PluginStatus.Disabled, disabled.Status);
        Assert.False(disabled.IsEnabled);
        Assert.Equal(HttpStatusCode.NotFound, (await _root.GetAsync("/sample/greet", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await _root.PostAsync($"/api/v1/plugins/{SampleId}/enable", null, Ct)).StatusCode);
        Assert.Equal(PluginPendingAction.Enable, (await FindAsync())!.PendingAction);
        await RestartAsync();
        Assert.Equal(PluginStatus.Loaded, (await FindAsync())!.Status);

        using var update = SamplePackage("2.0.0");
        await _root.PostAsync("/api/v1/plugins", PackageContent(update), Ct);
        var updating = (await FindAsync())!;
        Assert.Equal(PluginPendingAction.Update, updating.PendingAction);
        Assert.Equal("1.0.0", updating.Version);
        Assert.Equal("2.0.0", updating.PendingVersion);
        await RestartAsync();
        Assert.Equal("2.0.0", (await FindAsync())!.Version);

        Assert.Equal(HttpStatusCode.OK, (await _root.DeleteAsync($"/api/v1/plugins/{SampleId}", Ct)).StatusCode);
        Assert.Equal(PluginPendingAction.Uninstall, (await FindAsync())!.PendingAction);
        await RestartAsync();
        Assert.Null(await FindAsync());
    }

    [Fact]
    public async Task MigratesPluginDatabaseAndKeepsPluginDataAcrossRestarts()
    {
        using var package = SamplePackage();
        await _root.PostAsync("/api/v1/plugins", PackageContent(package), Ct);
        await RestartAsync();

        Assert.Equal(HttpStatusCode.OK, (await _root.PostAsync("/sample/notes?text=第一条", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _root.PostAsync("/sample/notes?text=第二条", null, Ct)).StatusCode);
        Assert.Equal("1", await (await _root.PostAsync("/sample/counter", null, Ct)).Content.ReadAsStringAsync(Ct));
        Assert.Equal("2", await (await _root.PostAsync("/sample/counter", null, Ct)).Content.ReadAsStringAsync(Ct));

        // 插件的表与迁移历史都位于插件自己的 schema 中。
        var tables = await _factory.WithDbAsync(db => db.Database.SqlQuery<string>($"""
            SELECT table_name AS "Value" FROM information_schema.tables
            WHERE table_schema = 'plugin_aglaea_test_sample' ORDER BY table_name
            """).ToListAsync(Ct));
        Assert.Equal(["Notes", "__EFMigrationsHistory"], tables);

        await RestartAsync();
        Assert.Equal(["第一条", "第二条"], await _root.GetFromJsonAsync<List<string>>("/sample/notes", Ct));
        Assert.Equal("3", await (await _root.PostAsync("/sample/counter", null, Ct)).Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task PluginFailsToLoadWhenDatabaseMigrationFails()
    {
        using var package = SamplePackage();
        await _root.PostAsync("/api/v1/plugins", PackageContent(package), Ct);
        // 预先占用插件要创建的表，使迁移失败。
        await _factory.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "CREATE SCHEMA plugin_aglaea_test_sample; CREATE TABLE plugin_aglaea_test_sample.\"Notes\" (x int);", Ct));

        await RestartAsync();

        var plugin = (await FindAsync())!;
        Assert.Equal(PluginStatus.Failed, plugin.Status);
        Assert.StartsWith("数据库迁移失败", plugin.Error);
        Assert.Equal(HttpStatusCode.NotFound, (await _root.GetAsync("/sample/greet", Ct)).StatusCode);
    }

    [Fact]
    public async Task CancelsPendingInstallation()
    {
        using var package = SamplePackage();
        await _root.PostAsync("/api/v1/plugins", PackageContent(package), Ct);

        Assert.Equal(HttpStatusCode.OK, (await _root.DeleteAsync($"/api/v1/plugins/{SampleId}", Ct)).StatusCode);

        var list = await ListAsync();
        Assert.Empty(list.Items);
        Assert.False(list.RestartRequired);
    }

    [Fact]
    public async Task RejectsInvalidPackagesAndUnknownPlugins()
    {
        using var garbage = new MemoryStream("not a zip"u8.ToArray());
        await AssertProblemAsync(await _root.PostAsync("/api/v1/plugins", PackageContent(garbage), Ct),
            HttpStatusCode.BadRequest, "plugin_package_invalid");

        using var clientPlugin = new TestPackageBuilder().WithManifest("""
            id: some.client.plugin
            name: 客户端插件
            version: 1.0.0
            entranceAssembly: Client.dll
            """).Build();
        await AssertProblemAsync(await _root.PostAsync("/api/v1/plugins", PackageContent(clientPlugin), Ct),
            HttpStatusCode.BadRequest, "plugin_package_invalid");

        // 表单中缺少 package 字段。
        using var wrongField = new MultipartFormDataContent();
        wrongField.Add(new StreamContent(SamplePackage()), "file", "sample.cipx");
        await AssertProblemAsync(await _root.PostAsync("/api/v1/plugins", wrongField, Ct),
            HttpStatusCode.BadRequest, "bad_request");

        await AssertProblemAsync(await _root.PostAsync("/api/v1/plugins/aglaea.unknown/disable", null, Ct),
            HttpStatusCode.NotFound, "plugin_not_found");
        await AssertProblemAsync(await _root.DeleteAsync("/api/v1/plugins/aglaea.unknown", Ct),
            HttpStatusCode.NotFound, "plugin_not_found");
        await AssertProblemAsync(await _root.DeleteAsync("/api/v1/plugins/..%2F..%2Fetc", Ct),
            HttpStatusCode.NotFound, "plugin_not_found");
    }

    [Fact]
    public async Task ManagingPluginsRequiresGlobalPermission()
    {
        var (_, user) = await _factory.CreateUserClientAsync("teacher");
        using var package = SamplePackage();

        await AssertProblemAsync(await user.GetAsync("/api/v1/plugins", Ct), HttpStatusCode.Forbidden, "access_denied");
        await AssertProblemAsync(await user.PostAsync("/api/v1/plugins", PackageContent(package), Ct),
            HttpStatusCode.Forbidden, "access_denied");
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/v1/plugins/web-entries", Ct)).StatusCode);
        Assert.Empty((await ListAsync()).Items);
        user.Dispose();
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 50; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100, Ct);
        }

        throw new Xunit.Sdk.XunitException("等待超时。");
    }
}
