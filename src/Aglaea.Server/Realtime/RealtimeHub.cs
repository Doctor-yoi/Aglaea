using Aglaea.Kernel.Access;
using Aglaea.Kernel.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;

namespace Aglaea.Server.Realtime;

/// <summary>
/// 实时推送的 SignalR Hub。只向 Web 端推送事件，不提供可调用的方法。
/// </summary>
/// <remarks>
/// 浏览器建立 WebSocket 连接时无法设置请求头，访问令牌通过查询参数 <c>access_token</c> 传递。
/// </remarks>
internal sealed class RealtimeHub(
    RealtimeConnections connections,
    AccessService accessService,
    UserManager<AglaeaUser> userManager) : Hub
{
    /// <summary>
    /// 推送事件时调用的 Web 端方法名。
    /// </summary>
    public const string EventMethod = "event";

    /// <summary>
    /// 连接登记完成后调用的 Web 端方法名。Web 端应在收到此消息后再加载数据，避免遗漏两者之间发生的事件。
    /// </summary>
    public const string ReadyMethod = "ready";

    public override async Task OnConnectedAsync()
    {
        var principal = Context.User;
        if (principal == null || !Guid.TryParse(userManager.GetUserId(principal), out var userId))
        {
            Context.Abort();
            return;
        }

        var expiresAt = Context.GetHttpContext()?.Features.Get<IAuthenticateResultFeature>()?.AuthenticateResult?
            .Properties?.ExpiresUtc;
        var access = await accessService.GetAccessAsync(userId, cancellationToken: Context.ConnectionAborted);
        connections.Add(new RealtimeConnection(Context, userId, principal, expiresAt, access));
        await base.OnConnectedAsync();
        await Clients.Caller.SendAsync(ReadyMethod, Context.ConnectionAborted);
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
