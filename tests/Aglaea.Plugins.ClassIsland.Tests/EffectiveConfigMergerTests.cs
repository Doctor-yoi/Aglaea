using System.Text.Json.Nodes;
using Aglaea.Plugins.ClassIsland.Core.Configs;
using Aglaea.Plugins.ClassIsland.Core.Data;

namespace Aglaea.Plugins.ClassIsland.Tests;

public sealed class EffectiveConfigMergerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

    private static ConfigObject Obj(ConfigKind kind, string content, Guid? key = null, int minutes = 0)
    {
        var id = Guid.NewGuid();
        return new ConfigObject
        {
            Id = id, Kind = kind, Key = key ?? id, Content = content, UpdatedAt = T0.AddMinutes(minutes),
        };
    }

    [Fact]
    public void UnitesProfileItemsAndNearerLevelsOverrideSameKey()
    {
        var shared = Guid.NewGuid();
        var schoolOnly = Obj(ConfigKind.Subject, """{"Name":"语文"}""");
        var school = Obj(ConfigKind.Subject, """{"Name":"数学"}""", shared);
        var klass = Obj(ConfigKind.Subject, """{"Name":"数学（1班）"}""", shared);
        var layout = Obj(ConfigKind.TimeLayout, """{"Name":"作息"}""");

        var config = EffectiveConfigMerger.Merge([[school, schoolOnly, layout], [], [klass]]);

        var subjects = config.ProfileItems[ConfigKind.Subject];
        Assert.Equal(2, subjects.Count);
        Assert.Equal("数学（1班）", subjects[shared.ToString("D")]["Name"]!.GetValue<string>());
        Assert.Equal("语文", subjects[schoolOnly.Key.ToString("D")]["Name"]!.GetValue<string>());
        Assert.Single(config.ProfileItems[ConfigKind.TimeLayout]);
        Assert.Empty(config.ProfileItems[ConfigKind.ClassPlan]);
    }

    [Fact]
    public void MergesPolicyFieldByFieldAndNullInherits()
    {
        var root = Obj(ConfigKind.Policy, """{"AllowExitManagement":false,"DisableDebugMenu":true}""");
        var grade = Obj(ConfigKind.Policy, """{"DisableDebugMenu":null,"DisableEasterEggs":true}""");
        var client = Obj(ConfigKind.Policy, """{"DisableDebugMenu":false}""");

        var config = EffectiveConfigMerger.Merge([[root], [grade], [client]]);

        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"AllowExitManagement":false,"DisableDebugMenu":false,"DisableEasterEggs":true}"""),
            config.Policy));
        Assert.Null(EffectiveConfigMerger.Merge([[], []]).Policy);
    }

    [Fact]
    public void NearestWholeObjectWinsAndLaterUpdateWinsWithinLevel()
    {
        var rootCredential = Obj(ConfigKind.Credential, """{"AdminCredential":"root"}""");
        var older = Obj(ConfigKind.DefaultSettings, """{"V":1}""", minutes: 1);
        var newer = Obj(ConfigKind.DefaultSettings, """{"V":2}""", minutes: 2);
        var classCredential = Obj(ConfigKind.Credential, """{"AdminCredential":"class"}""");

        var config = EffectiveConfigMerger.Merge([[rootCredential, newer, older], [classCredential]]);

        Assert.Equal("class", config.Credential!["AdminCredential"]!.GetValue<string>());
        Assert.Equal(2, config.DefaultSettings!["V"]!.GetValue<int>());
        Assert.Null(config.Components);
    }
}
