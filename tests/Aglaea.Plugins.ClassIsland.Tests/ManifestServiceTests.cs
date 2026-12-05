using System.Text.Json.Nodes;
using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.Plugins.ClassIsland.Core.Data;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.Testing;
using ClassIsland.Shared.Enums;

namespace Aglaea.Plugins.ClassIsland.Tests;

public sealed class ManifestServiceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CoreTestContext _ctx = null!;
    private Guid _grade;
    private Guid _class1;
    private Guid _class2;
    private readonly Guid _clientId = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _ctx = await CoreTestContext.CreateAsync(postgres);
        _grade = _ctx.Org.Add(_ctx.Org.RootId, "高一");
        _class1 = _ctx.Org.Add(_grade, "1班");
        _class2 = _ctx.Org.Add(_grade, "2班");
    }

    public async ValueTask DisposeAsync() => await _ctx.DisposeAsync();

    private Task<ManifestSnapshot> RefreshAsync(Guid? orgNodeId = null) =>
        _ctx.NewManifestService().RefreshAsync(_clientId, orgNodeId ?? _class1, Ct);

    private static int Version(ManifestSnapshot snapshot, string source) => snapshot.Sources[source].Version;

    private static JsonNode Content(ManifestSnapshot snapshot, string source) =>
        JsonNode.Parse(snapshot.Sources[source].Content)!;

    [Fact]
    public async Task BuildsManifestWithVersionedSourceUrls()
    {
        await _ctx.AssignAsync(ConfigKind.Subject, """{"Name":"语文"}""", ConfigTargetType.OrgNode, _ctx.Org.RootId);
        await _ctx.NewManifestService().SetSettingsAsync(new ClassIslandCoreSettings("示例中学"), Ct);

        var manifest = await _ctx.NewManifestService().BuildManifestAsync(_clientId, _class1,
            source => $"{{host}}/api/v1/client/{{cuid}}/{source}", Ct);

        Assert.Equal("{host}/api/v1/client/{cuid}/subjects", manifest.SubjectsSource.Value);
        Assert.Equal(1, manifest.SubjectsSource.Version);
        Assert.Null(manifest.ClassPlanSource.Value);
        Assert.Null(manifest.PolicySource.Value);
        Assert.Equal(ManagementServerKind.ManagementServer, manifest.ServerKind);
        Assert.Equal("示例中学", manifest.OrganizationName);
        Assert.Equal(2, manifest.CoreVersion.Major);
    }

    [Fact]
    public async Task ClassPlanBringsReferencedItemsWithoutAssigningThem()
    {
        var math = await _ctx.AddAsync(ConfigKind.Subject, """{"Name":"数学"}""");
        var chinese = await _ctx.AddAsync(ConfigKind.Subject, """{"Name":"语文"}""");
        var unused = await _ctx.AddAsync(ConfigKind.Subject, """{"Name":"物理"}""");
        var layout = await _ctx.AddAsync(ConfigKind.TimeLayout,
            $$"""{"Name":"作息","Layouts":[{"TimeType":0,"DefaultClassId":"{{chinese.Key}}"}]}""");
        var group = await _ctx.AddAsync(ConfigKind.ClassPlanGroup, """{"Name":"单周"}""");
        await _ctx.AssignAsync(ConfigKind.ClassPlan,
            $$"""{"Name":"周一","TimeLayoutId":"{{layout.Key}}","AssociatedGroup":"{{group.Key}}","Classes":[{"SubjectId":"{{math.Key}}"},{"SubjectId":"00000000-0000-0000-0000-000000000000"}]}""",
            ConfigTargetType.OrgNode, _grade);

        var snapshot = await RefreshAsync();

        var subjects = Content(snapshot, ManifestSources.Subjects)["Subjects"]!.AsObject();
        Assert.True(subjects.ContainsKey(math.Key.ToString("D")));
        Assert.True(subjects.ContainsKey(chinese.Key.ToString("D"))); // 时间表的默认科目
        Assert.False(subjects.ContainsKey(unused.Key.ToString("D")));
        Assert.True(Content(snapshot, ManifestSources.TimeLayout)["TimeLayouts"]!.AsObject()
            .ContainsKey(layout.Key.ToString("D")));
        Assert.True(Content(snapshot, ManifestSources.ClassPlan)["ClassPlanGroups"]!.AsObject()
            .ContainsKey(group.Key.ToString("D")));

        // 直接分配的同键项优先于被引用的项。
        await _ctx.AssignAsync(ConfigKind.Subject, """{"Name":"数学（1班）"}""", ConfigTargetType.OrgNode, _class1,
            math.Key);
        subjects = Content(await RefreshAsync(), ManifestSources.Subjects)["Subjects"]!.AsObject();
        Assert.Equal("数学（1班）", subjects[math.Key.ToString("D")]!["Name"]!.GetValue<string>());
    }

    [Fact]
    public async Task BumpsVersionOnlyWhenContentChanges()
    {
        var subject = await _ctx.AssignAsync(ConfigKind.Subject, """{"Name":"语文"}""", ConfigTargetType.OrgNode,
            _grade);

        var first = await RefreshAsync();
        Assert.True(first.Changed);
        Assert.Equal(1, Version(first, ManifestSources.Subjects));
        Assert.Equal("语文", Content(first, ManifestSources.Subjects)["Subjects"]![subject.Key.ToString("D")]!["Name"]!
            .GetValue<string>());

        var again = await RefreshAsync();
        Assert.False(again.Changed);
        Assert.Equal(1, Version(again, ManifestSources.Subjects));

        await _ctx.UpdateContentAsync(subject.Id, """{"Name":"语文（新）"}""");
        Assert.Equal(2, Version(await RefreshAsync(), ManifestSources.Subjects));
    }

    [Fact]
    public async Task RemovedProfileAndPolicyAreServedEmptyButDefaultSettingsStop()
    {
        await _ctx.AssignAsync(ConfigKind.TimeLayout, """{"Name":"1班作息"}""", ConfigTargetType.OrgNode, _class1);
        await _ctx.AssignAsync(ConfigKind.Policy, """{"AllowExitManagement":false}""", ConfigTargetType.OrgNode,
            _class1);
        await _ctx.AssignAsync(ConfigKind.DefaultSettings, """{"Theme":1}""", ConfigTargetType.OrgNode, _class1);
        var before = await RefreshAsync();
        Assert.Equal(1, Version(before, ManifestSources.TimeLayout));
        Assert.False(Content(before, ManifestSources.Policy)["AllowExitManagement"]!.GetValue<bool>());
        Assert.True(before.Sources.ContainsKey(ManifestSources.DefaultSettings));

        // 客户端移动到 2 班后，1 班的配置不再生效。
        var after = await RefreshAsync(_class2);

        Assert.Equal(2, Version(after, ManifestSources.TimeLayout));
        Assert.Empty(Content(after, ManifestSources.TimeLayout)["TimeLayouts"]!.AsObject());
        Assert.Equal(2, Version(after, ManifestSources.Policy));
        // 移除后下发默认策略。
        Assert.True(Content(after, ManifestSources.Policy)["AllowExitManagement"]!.GetValue<bool>());
        Assert.False(after.Sources.ContainsKey(ManifestSources.DefaultSettings));
        Assert.False(after.Sources.ContainsKey(ManifestSources.ClassPlan));
    }

    [Fact]
    public async Task PolicyPayloadContainsAllFieldsWithInheritedValues()
    {
        await _ctx.AssignAsync(ConfigKind.Policy, """{"AllowExitManagement":false,"Unknown":true}""",
            ConfigTargetType.OrgNode, _ctx.Org.RootId);
        await _ctx.AssignAsync(ConfigKind.Policy, """{"DisableDebugMenu":true}""", ConfigTargetType.Client,
            _clientId);

        var policy = Content(await RefreshAsync(), ManifestSources.Policy).AsObject();

        Assert.False(policy["AllowExitManagement"]!.GetValue<bool>());
        Assert.True(policy["DisableDebugMenu"]!.GetValue<bool>());
        Assert.False(policy["DisableEasterEggs"]!.GetValue<bool>());
        Assert.False(policy.ContainsKey("Unknown"));
        Assert.False(policy.ContainsKey("IsActive"));
    }

    [Fact]
    public async Task ConcurrentRefreshesProduceASingleVersion()
    {
        await _ctx.AssignAsync(ConfigKind.ClassPlan, """{"Name":"课表"}""", ConfigTargetType.OrgNode, _class1);

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => RefreshAsync()));

        Assert.All(results, r => Assert.Equal(1, Version(r, ManifestSources.ClassPlan)));
        Assert.Single(results, r => r.Changed);
    }
}
