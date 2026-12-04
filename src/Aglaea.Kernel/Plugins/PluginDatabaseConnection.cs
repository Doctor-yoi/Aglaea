using Aglaea.Kernel.Data;
using Aglaea.PluginSdk.Data;
using Microsoft.Extensions.Configuration;

namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 插件数据库与内核使用同一个连接字符串。
/// </summary>
internal sealed class PluginDatabaseConnection(IConfiguration configuration) : IPluginDatabaseConnection
{
    public string ConnectionString =>
        configuration.GetConnectionString(AglaeaDbContext.ConnectionName)
        ?? throw new InvalidOperationException($"未配置连接字符串 ConnectionStrings:{AglaeaDbContext.ConnectionName}。");
}
