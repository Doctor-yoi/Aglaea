using Aglaea.PluginSdk;
using Aglaea.TestPlugins.Sample;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.TestPlugins.Dependent;

public sealed class DependentService(IGreeter greeter)
{
    public string Run() => greeter.Greet("dependent");
}

public sealed class DependentPlugin : AglaeaPlugin
{
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        services.AddSingleton<DependentService>();
    }
}
