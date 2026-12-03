using Aglaea.Kernel.Plugins;
using Aglaea.PluginSdk.Plugins;

namespace Aglaea.Kernel.Tests.Plugins;

public class PluginLoadOrderResolverTests
{
    private static PluginManifest P(string id, params (string Id, bool Required)[] deps) => new()
    {
        Id = id,
        Dependencies = deps.Select(d => new PluginDependency { Id = d.Id, IsRequired = d.Required }).ToList()
    };

    [Fact]
    public void DependenciesLoadFirst()
    {
        var result = PluginLoadOrderResolver.Resolve([
            P("c", ("b", true)),
            P("b", ("a", true)),
            P("a"),
        ]);

        Assert.Equal(["a", "b", "c"], result.LoadOrder);
        Assert.Empty(result.Failures);
    }

    [Fact]
    public void MissingRequiredDependencyFailsTransitively()
    {
        var result = PluginLoadOrderResolver.Resolve([
            P("a", ("missing", true)),
            P("b", ("a", true)),
            P("c"),
        ]);

        Assert.Equal(["c"], result.LoadOrder);
        Assert.Contains("缺少", result.Failures["a"]);
        Assert.Contains("无法加载", result.Failures["b"]);
    }

    [Fact]
    public void MissingOptionalDependencyIsIgnored()
    {
        var result = PluginLoadOrderResolver.Resolve([P("a", ("missing", false))]);

        Assert.Equal(["a"], result.LoadOrder);
    }

    [Fact]
    public void PresentOptionalDependencyLoadsFirst()
    {
        var result = PluginLoadOrderResolver.Resolve([P("a", ("z", false)), P("z")]);

        Assert.Equal(["z", "a"], result.LoadOrder);
    }

    [Fact]
    public void CycleIsDetected()
    {
        var result = PluginLoadOrderResolver.Resolve([
            P("a", ("b", true)),
            P("b", ("a", true)),
            P("c"),
            P("d", ("a", true)),
        ]);

        Assert.Equal(["c"], result.LoadOrder);
        Assert.Contains("循环依赖", result.Failures["a"]);
        Assert.Contains("循环依赖", result.Failures["b"]);
        Assert.True(result.Failures.ContainsKey("d"));
    }

    [Fact]
    public void DuplicateIdsFail()
    {
        var result = PluginLoadOrderResolver.Resolve([P("a"), P("a"), P("b")]);

        Assert.Equal(["b"], result.LoadOrder);
        Assert.True(result.Failures.ContainsKey("a"));
    }
}
