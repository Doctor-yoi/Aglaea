using System.Collections.Concurrent;
using Aglaea.Plugins.ClassIsland.V2.Security;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Client;
using ClassIsland.Shared.Protobuf.Enum;
using ClassIsland.Shared.Protobuf.Server;
using ClassIsland.Shared.Protobuf.Service;
using Grpc.Core;
using Microsoft.Extensions.Logging;

namespace Aglaea.Plugins.ClassIsland.V2.Grpc;

/// <summary>
/// 记录已完成第一步握手的客户端，第二步握手必须在一定时间内跟随第一步。
/// </summary>
public sealed class V2PendingHandshakes(TimeProvider time)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _pending = new();

    internal void Add(Guid cuid)
    {
        var now = time.GetUtcNow();
        foreach (var (key, at) in _pending)
        {
            if (now - at > Lifetime)
            {
                _pending.TryRemove(key, out _);
            }
        }

        _pending[cuid] = now;
    }

    internal bool TryTake(Guid cuid) =>
        _pending.TryRemove(cuid, out var at) && time.GetUtcNow() - at <= Lifetime;
}

/// <summary>
/// v2 握手服务：客户端用注册时保存的服务器公钥加密挑战令牌，服务器解密后返回，以证明服务器身份；
/// 客户端确认后服务器打开会话。
/// </summary>
/// <remarks>v2 协议只以客户端 ID（和 MAC 地址）识别客户端，无法验证客户端身份。</remarks>
public sealed class HandshakeService(
    IClientRegistry registry,
    IClientDirectory clients,
    V2ServerKey serverKey,
    V2Connections connections,
    V2PendingHandshakes pending,
    ILogger<HandshakeService> logger) : Handshake.HandshakeBase
{
    private const int MaxChallengeLength = 8192;

    /// <inheritdoc />
    public override async Task<HandshakeScBeginHandShakeRsp> BeginHandshake(HandshakeScBeginHandShakeReq request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ClientUid, out var cuid) ||
            await clients.GetByCuidAsync(cuid, context.CancellationToken) is not { } client)
        {
            return Rejected(request.ClientUid, "客户端尚未注册，请重新加入集控。");
        }

        if (client.ApprovalState != ClientApprovalState.Approved)
        {
            return Rejected(request.ClientUid, client.ApprovalState == ClientApprovalState.Pending
                ? "客户端正在等待管理员审批。"
                : "客户端已被管理员拒绝。");
        }

        if (request.ChallengeTokenEncrypted.Length > MaxChallengeLength)
        {
            throw new RpcException(new Status(StatusCode.OutOfRange, "挑战令牌太长。"));
        }

        var keys = await serverKey.GetAsync(context.CancellationToken);
        if (request.RequestedServerKeyId != keys.KeyId)
        {
            return Rejected(request.ClientUid, "服务器密钥已更换，请退出后重新加入集控。");
        }

        string decrypted;
        try
        {
            decrypted = await keys.DecryptAsync(request.ChallengeTokenEncrypted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "无法解密客户端 {Cuid} 的挑战令牌。", cuid);
            return Rejected(request.ClientUid, "无法解密挑战令牌。");
        }

        pending.Add(cuid);
        return new HandshakeScBeginHandShakeRsp
        {
            Retcode = Retcode.Success,
            ChallengeTokenDecrypted = decrypted,
            ServerPublicKey = keys.PublicKeyArmored,
        };
    }

    /// <inheritdoc />
    public override async Task<HandshakeScCompleteHandshakeRsp> CompleteHandshake(
        HandshakeScCompleteHandshakeReq request, ServerCallContext context)
    {
        if (!Guid.TryParse(context.RequestHeaders.GetValue("cuid"), out var cuid) || !pending.TryTake(cuid))
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, "请先开始握手。"));
        }

        if (!request.Accepted)
        {
            logger.LogWarning("客户端 {Cuid} 不信任服务器的密钥。", cuid);
            return new HandshakeScCompleteHandshakeRsp { Retcode = Retcode.Success };
        }

        ClientSessionHandle session;
        try
        {
            var ip = context.GetHttpContext().Connection.RemoteIpAddress?.ToString();
            session = await registry.OpenSessionAsync(V2Binding.BindingId, cuid, ip, context.CancellationToken);
        }
        catch (DomainException ex)
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, ex.Message));
        }

        connections.AddSession(session);
        return new HandshakeScCompleteHandshakeRsp
        {
            Retcode = Retcode.Success,
            SessionId = session.SessionId.ToString(),
        };
    }

    private HandshakeScBeginHandShakeRsp Rejected(string clientUid, string message)
    {
        // 被拒绝的客户端会每 30 秒重试一次，记录原因以便排查“客户端始终离线”。
        logger.LogInformation("拒绝客户端 {Cuid} 的握手：{Reason}", clientUid.Length > 64 ? clientUid[..64] : clientUid,
            message);
        return new HandshakeScBeginHandShakeRsp { Retcode = Retcode.HandshakeClientRejected, Message = message };
    }
}
