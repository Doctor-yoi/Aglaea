using Aglaea.Kernel.Clients;
using Aglaea.PluginSdk.Clients;

namespace Aglaea.Kernel.Tests.Clients;

public sealed class HardwareFingerprintTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("To Be Filled By O.E.M.")]
    [InlineData("Default string")]
    [InlineData("System Serial Number")]
    [InlineData("0")]
    [InlineData("00000000")]
    [InlineData("XXXXXXXXXX")]
    [InlineData("N/A")]
    [InlineData("123456789")]
    [InlineData("ABC")]
    public void PlaceholderSerialsHaveNoFingerprint(string? serial) =>
        Assert.Null(HardwareFingerprint.Compute(new ClientInfo { MachineSerial = serial }));

    [Fact]
    public void FingerprintIgnoresCaseAndWhitespace()
    {
        var a = HardwareFingerprint.Compute(new ClientInfo { MachineSerial = "PF2ABC12" });
        var b = HardwareFingerprint.Compute(new ClientInfo { MachineSerial = " pf2 abc12\n" });
        var other = HardwareFingerprint.Compute(new ClientInfo { MachineSerial = "PF2ABC13" });

        Assert.NotNull(a);
        Assert.Matches("^[0-9a-f]{32}$", a);
        Assert.Equal(a, b);
        Assert.NotEqual(a, other);
    }

    [Fact]
    public void MissingInfoHasNoFingerprint() => Assert.Null(HardwareFingerprint.Compute(null));
}
