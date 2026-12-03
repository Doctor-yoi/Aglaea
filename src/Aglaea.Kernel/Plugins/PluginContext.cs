using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Aglaea.Kernel.Plugins;

internal sealed class PluginContext(
    PluginManifest manifest,
    string pluginDirectory,
    string dataDirectory,
    IConfiguration configuration,
    IHostEnvironment environment,
    bool isBuiltin) : IPluginContext
{
    public PluginManifest Manifest { get; } = manifest;
    public string PluginDirectory { get; } = pluginDirectory;
    public string DataDirectory { get; } = dataDirectory;
    public IConfiguration Configuration { get; } = configuration;
    public IHostEnvironment Environment { get; } = environment;
    public bool IsBuiltin { get; } = isBuiltin;
}
