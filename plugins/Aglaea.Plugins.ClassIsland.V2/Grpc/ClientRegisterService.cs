using Aglaea.Plugins.ClassIsland.V2.Security;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Client;
using ClassIsland.Shared.Protobuf.Enum;
using ClassIsland.Shared.Protobuf.Server;
using ClassIsland.Shared.Protobuf.Service;
using Grpc.Core;

namespace Aglaea.Plugins.ClassIsland.V2.Grpc;

/// <summary>
/// v2 注册服务。注册不需要会话（修复旧服务端注册被会话拦截器拦住的死锁）。
/// </summary>
/// <remarks>
/// v2 客户端没有注册码字段：客户端设置中的“班级标识”如果是有效的注册码，按注册码加入对应节点；
/// 否则按服务器配置决定是否允许无注册码加入（默认进入根节点并等待审批）。
/// </remarks>
public sealed class ClientRegisterService(IClientRegistry registry, V2ServerKey serverKey, V2Connections connections)
    : ClientRegister.ClientRegisterBase
{
    /// <inheritdoc />
    public override async Task<ClientRegisterScRsp> Register(ClientRegisterCsReq request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.ClientUid, out var cuid) || cuid == Guid.Empty)
        {
            return new ClientRegisterScRsp { Retcode = Retcode.InvalidRequest, Message = "客户端 ID 无效。" };
        }

        var info = new ClientInfo
        {
            NetworkInterfaces = string.IsNullOrWhiteSpace(request.ClientMac)
                ? []
                : [new NetworkInterfaceInfo("", request.ClientMac.ToUpperInvariant(), [])],
        };
        var ip = context.GetHttpContext().Connection.RemoteIpAddress?.ToString();
        ClientRegistrationResult result;
        try
        {
            result = await RegisterAsync(cuid, request.ClientId, ip, info, context.CancellationToken);
        }
        catch (DomainException ex)
        {
            return new ClientRegisterScRsp { Retcode = Retcode.InvalidRequest, Message = ex.Message };
        }

        if (result.ApprovalState == ClientApprovalState.Rejected)
        {
            return new ClientRegisterScRsp { Retcode = Retcode.HandshakeClientRejected, Message = "客户端已被管理员拒绝。" };
        }

        var keys = await serverKey.GetAsync(context.CancellationToken);
        return new ClientRegisterScRsp
        {
            Retcode = result.IsNew ? Retcode.Registered : Retcode.Success,
            Message = result.ApprovalState == ClientApprovalState.Pending ? "已注册，正在等待管理员审批。" : "已注册。",
            ServerPublicKey = keys.PublicKeyArmored,
        };
    }

    /// <inheritdoc />
    public override async Task<ClientRegisterScRsp> UnRegister(ClientRegisterCsReq request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.ClientUid, out var cuid))
        {
            return new ClientRegisterScRsp { Retcode = Retcode.InvalidRequest, Message = "客户端 ID 无效。" };
        }

        // 注销会删除客户端记录，必须由持有该客户端有效会话的调用方发起，不能只凭 CUID。
        var headers = context.RequestHeaders;
        if (!Guid.TryParse(headers.GetValue("cuid"), out var headerCuid) || headerCuid != cuid ||
            !Guid.TryParse(headers.GetValue("session"), out var sessionId) ||
            connections.GetSession(sessionId) is not { } session || session.Cuid != cuid)
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "注销需要有效的会话，请先握手。"));
        }

        try
        {
            await registry.UnregisterAsync(cuid, context.CancellationToken);
        }
        catch (DomainException ex)
        {
            return new ClientRegisterScRsp { Retcode = Retcode.ClientNotFound, Message = ex.Message };
        }

        return new ClientRegisterScRsp { Retcode = Retcode.Success, Message = "已注销。" };
    }

    private async Task<ClientRegistrationResult> RegisterAsync(Guid cuid, string classIdentity, string? ip,
        ClientInfo info, CancellationToken cancellationToken)
    {
        var code = string.IsNullOrWhiteSpace(classIdentity) ? null : classIdentity.Trim();
        try
        {
            return await registry.RegisterAsync(new ClientRegistrationRequest(V2Binding.BindingId, cuid, code, ip,
                info, V2Binding.Capabilities), cancellationToken);
        }
        catch (DomainException ex) when (code != null && ex.Code == "enrollment_code_invalid")
        {
            // 班级标识不是注册码：按无注册码注册。
            try
            {
                return await registry.RegisterAsync(new ClientRegistrationRequest(V2Binding.BindingId, cuid, null, ip,
                    info, V2Binding.Capabilities), cancellationToken);
            }
            catch (DomainException inner) when (inner.Code == "enrollment_code_required")
            {
                throw ex;
            }
        }
    }
}
