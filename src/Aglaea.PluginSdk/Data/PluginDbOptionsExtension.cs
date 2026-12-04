using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.PluginSdk.Data;

/// <summary>
/// 记录插件数据库上下文所属的插件与 schema。
/// </summary>
internal sealed class PluginDbOptionsExtension(string pluginId, string schema) : IDbContextOptionsExtension
{
    public string PluginId { get; } = pluginId;

    public string Schema { get; } = schema;

    public DbContextOptionsExtensionInfo Info => field ??= new ExtensionInfo(this);

    public void ApplyServices(IServiceCollection services)
    {
    }

    public void Validate(IDbContextOptions options)
    {
    }

    private sealed class ExtensionInfo(PluginDbOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        private new PluginDbOptionsExtension Extension => (PluginDbOptionsExtension)base.Extension;

        public override bool IsDatabaseProvider => false;

        public override string LogFragment => $"Plugin={Extension.PluginId} ";

        public override int GetServiceProviderHashCode() => 0;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) =>
            other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) =>
            debugInfo["Aglaea:PluginSchema"] = Extension.Schema;
    }
}
