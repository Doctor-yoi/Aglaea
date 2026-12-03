using Aglaea.PluginSdk;

namespace Aglaea.Kernel.Tests;

public class SmokeTests
{
    [Fact]
    public void PluginBaseIsAbstract()
    {
        Assert.True(typeof(AglaeaPlugin).IsAbstract);
    }
}
