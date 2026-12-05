using Aglaea.Plugins.ClassIsland.ClientPlugins.Data;
using Aglaea.Plugins.ClassIsland.Core.ClientPlugins;
using Aglaea.PluginSdk.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aglaea.Plugins.ClassIsland.ClientPlugins;

/// <summary>
/// 把客户端回报的安装、卸载结果写入安装记录。
/// </summary>
internal sealed partial class ClientPluginResultSink(
    ClientPluginsDbContext db,
    IClientDirectory clients,
    TimeProvider time,
    ILogger<ClientPluginResultSink> logger) : IClientPluginResultSink
{
    public async Task OnResultAsync(Guid cuid, ClientPluginOperationResult result, CancellationToken cancellationToken)
    {
        if (await clients.GetByCuidAsync(cuid, cancellationToken) is not { } client)
        {
            return;
        }

        var installation = await db.Installations.FirstOrDefaultAsync(
            i => i.ClientId == client.ClientId && i.PluginId == result.PluginId, cancellationToken);
        // 只接受最近一次指令的结果，忽略过期或伪造的请求 ID。
        if (installation == null || installation.RequestId != result.RequestId)
        {
            return;
        }

        LogResult(result.PluginId, client.ClientId, result.Status, result.Message);
        if (installation.State == ClientPluginInstallState.Uninstalling)
        {
            switch (result.Status)
            {
                case ClientPluginOperationStatus.AlreadyDone:
                    db.Installations.Remove(installation);
                    break;
                case ClientPluginOperationStatus.Declined or ClientPluginOperationStatus.Failed
                    or ClientPluginOperationStatus.VerificationFailed:
                    installation.Message = Truncate(result.Message) ?? "卸载失败。";
                    installation.UpdatedAt = time.GetUtcNow();
                    break;
                default:
                    installation.Message = Truncate(result.Message);
                    installation.UpdatedAt = time.GetUtcNow();
                    break;
            }

            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        installation.State = result.Status switch
        {
            ClientPluginOperationStatus.Sent => ClientPluginInstallState.Sent,
            ClientPluginOperationStatus.WaitingConfirmation => ClientPluginInstallState.WaitingConfirmation,
            ClientPluginOperationStatus.PendingRestart => ClientPluginInstallState.PendingRestart,
            ClientPluginOperationStatus.AlreadyDone => ClientPluginInstallState.Installed,
            ClientPluginOperationStatus.Declined => ClientPluginInstallState.Declined,
            ClientPluginOperationStatus.VerificationFailed => ClientPluginInstallState.VerificationFailed,
            _ => ClientPluginInstallState.Failed,
        };
        installation.Message = Truncate(result.Message);
        installation.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string? Truncate(string? message) =>
        message is { Length: > ClientPluginInstallation.MaxMessageLength }
            ? message[..ClientPluginInstallation.MaxMessageLength]
            : message;

    [LoggerMessage(LogLevel.Information, "客户端 {ClientId} 回报客户端插件 {PluginId} 的操作结果：{Status} {Message}")]
    private partial void LogResult(string pluginId, Guid clientId, ClientPluginOperationStatus status, string? message);
}
