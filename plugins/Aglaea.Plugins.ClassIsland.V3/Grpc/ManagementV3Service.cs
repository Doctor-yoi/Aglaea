using Aglaea.Plugins.ClassIsland.Core.ClientPlugins;
using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.Plugins.ClassIsland.Core.Manifests;
using Aglaea.Plugins.ClassIsland.V3.Protocol;
using Aglaea.Plugins.ClassIsland.V3.Security;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Enum;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aglaea.Plugins.ClassIsland.V3.Grpc;

/// <summary>
/// v3 协议的 gRPC 服务。说明见 doc/protocol/v3.md。
/// </summary>
public sealed class ManagementV3Service(
    IClientRegistry registry,
    IClientDirectory clients,
    V3ServerKey serverKey,
    V3ClientKeys clientKeys,
    V3Connections connections,
    ManifestService manifests,
    IServiceScopeFactory scopeFactory,
    TimeProvider time,
    ILogger<ManagementV3Service> logger) : ManagementV3.ManagementV3Base
{
    private const int MaxCapabilities = 512;

    /// <inheritdoc />
    public override async Task<ServerInfo> GetServerInfo(GetServerInfoRequest request, ServerCallContext context)
    {
        await serverKey.EnsureLoadedAsync(context.CancellationToken);
        var settings = await manifests.GetSettingsAsync(context.CancellationToken);
        return new ServerInfo
        {
            ProtocolVersions = { V3Binding.ProtocolVersion },
            OrganizationName = settings.OrganizationName,
            ServerPublicKey = ByteString.CopyFrom(serverKey.PublicKey),
            ServerKeyId = serverKey.KeyId,
            ServerName = "Aglaea",
            ServerVersion = typeof(ManagementV3Service).Assembly.GetName().Version?.ToString() ?? "",
        };
    }

    /// <inheritdoc />
    public override async Task<RegisterResponse> Register(RegisterRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.Cuid, out var cuid) || cuid == Guid.Empty)
        {
            return RegisterFailed("客户端 ID 无效。");
        }

        var publicKey = request.ClientPublicKey.ToByteArray();
        if (!V3Crypto.Verify(publicKey, V3Crypto.RegisterPayload(cuid, publicKey), request.Signature.Span))
        {
            return RegisterFailed("客户端密钥或签名无效。");
        }

        var existingKey = await clientKeys.GetAsync(cuid, context.CancellationToken);
        if (existingKey != null && !existingKey.AsSpan().SequenceEqual(publicKey))
        {
            logger.LogWarning("客户端 {Cuid} 尝试用不同的密钥注册，已拒绝。", cuid);
            return RegisterFailed("该客户端 ID 已绑定其他密钥。如果重装了客户端，请联系管理员在后台重置该客户端的密钥。");
        }

        var code = string.IsNullOrWhiteSpace(request.EnrollmentCode) ? null : request.EnrollmentCode.Trim();
        ClientRegistrationResult result;
        try
        {
            result = await registry.RegisterAsync(new ClientRegistrationRequest(V3Binding.BindingId, cuid, code,
                RemoteIp(context), V3Binding.ToSdk(request.ClientInfo), Capabilities(request.Capabilities)),
                context.CancellationToken);
        }
        catch (DomainException ex)
        {
            return RegisterFailed(ex.Message);
        }

        if (existingKey == null)
        {
            await clientKeys.SetAsync(cuid, publicKey, context.CancellationToken);
        }

        await serverKey.EnsureLoadedAsync(context.CancellationToken);
        var settings = await manifests.GetSettingsAsync(context.CancellationToken);
        var response = new RegisterResponse
        {
            ServerPublicKey = ByteString.CopyFrom(serverKey.PublicKey),
            ServerKeyId = serverKey.KeyId,
            OrganizationName = settings.OrganizationName,
        };
        (response.Result, response.Message) = result.ApprovalState switch
        {
            ClientApprovalState.Approved => (RegisterResult.Approved, "已加入集控。"),
            ClientApprovalState.Pending => (RegisterResult.Pending, "已注册，正在等待管理员审批。"),
            _ => (RegisterResult.Rejected, "客户端已被管理员拒绝。"),
        };
        logger.LogInformation("客户端 {Cuid} 通过 v3 协议注册：{Result}。", cuid, response.Result);
        return response;
    }

    /// <inheritdoc />
    public override async Task<BeginSessionResponse> BeginSession(BeginSessionRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.Cuid, out var cuid))
        {
            return new BeginSessionResponse { Result = SessionResult.Invalid, Message = "客户端 ID 无效。" };
        }

        var rejection = await CheckClientAsync(cuid, context.CancellationToken);
        if (rejection != null)
        {
            return new BeginSessionResponse { Result = rejection.Value.Result, Message = rejection.Value.Message };
        }

        await serverKey.EnsureLoadedAsync(context.CancellationToken);
        var nonce = connections.CreateNonce(cuid);
        return new BeginSessionResponse
        {
            Result = SessionResult.Ok,
            Nonce = ByteString.CopyFrom(nonce),
            ServerSignature = ByteString.CopyFrom(serverKey.Sign(V3Crypto.ServerPayload(cuid, nonce))),
            ServerKeyId = serverKey.KeyId,
        };
    }

    /// <inheritdoc />
    public override async Task<CompleteSessionResponse> CompleteSession(CompleteSessionRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.Cuid, out var cuid) || !connections.TryConsumeNonce(cuid, request.Nonce.Span))
        {
            return SessionFailed(SessionResult.Invalid, "随机数无效或已过期，请重新开始。");
        }

        var rejection = await CheckClientAsync(cuid, context.CancellationToken);
        if (rejection != null)
        {
            return SessionFailed(rejection.Value.Result, rejection.Value.Message);
        }

        var publicKey = await clientKeys.GetAsync(cuid, context.CancellationToken);
        if (publicKey == null ||
            !V3Crypto.Verify(publicKey, V3Crypto.SessionPayload(cuid, request.Nonce.Span), request.Signature.Span))
        {
            logger.LogWarning("客户端 {Cuid} 的会话签名无效。", cuid);
            return SessionFailed(SessionResult.Invalid, "签名无效。");
        }

        ClientSessionHandle session;
        try
        {
            session = await registry.OpenSessionAsync(V3Binding.BindingId, cuid, RemoteIp(context),
                context.CancellationToken);
        }
        catch (DomainException ex)
        {
            return SessionFailed(SessionResult.Rejected, ex.Message);
        }

        connections.AddSession(session);
        if (V3Binding.ToSdk(request.ClientInfo) is { } info)
        {
            await registry.UpdateInfoAsync(cuid, info, context.CancellationToken);
        }

        await registry.UpdateCapabilitiesAsync(cuid, Capabilities(request.Capabilities), context.CancellationToken);
        return new CompleteSessionResponse
        {
            Result = SessionResult.Ok,
            SessionId = session.SessionId.ToString(),
            HeartbeatIntervalSeconds = V3Binding.HeartbeatIntervalSeconds,
        };
    }

    /// <inheritdoc />
    public override async Task Connect(IAsyncStreamReader<ClientMessage> requestStream,
        IServerStreamWriter<ServerMessage> responseStream, ServerCallContext context)
    {
        var session = RequireSession(context);
        var connection = connections.Attach(session);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, connection.Closed);
        var reading = ReadAsync(requestStream, connection, linked.Token);
        try
        {
            await foreach (var message in connection.Outgoing.ReadAllAsync(linked.Token))
            {
                await responseStream.WriteAsync(message, linked.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            logger.LogDebug(ex, "客户端 {Cuid} 的消息流已断开。", session.Cuid);
        }
        finally
        {
            connections.Detach(connection);
            await reading;
            await registry.CloseSessionAsync(session.SessionId, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public override async Task<UnregisterResponse> Unregister(UnregisterRequest request, ServerCallContext context)
    {
        var session = RequireSession(context);
        await registry.UnregisterAsync(session.Cuid, context.CancellationToken);
        await clientKeys.DeleteAsync(session.Cuid, context.CancellationToken);
        connections.RemoveSession(session.SessionId);
        logger.LogInformation("客户端 {Cuid} 已退出集控。", session.Cuid);
        return new UnregisterResponse();
    }

    private async Task ReadAsync(IAsyncStreamReader<ClientMessage> requestStream, V3Connection connection,
        CancellationToken cancellationToken)
    {
        var cuid = connection.Session.Cuid;
        try
        {
            while (await requestStream.MoveNext(cancellationToken))
            {
                var message = requestStream.Current;
                if (message.BodyCase == ClientMessage.BodyOneofCase.Heartbeat)
                {
                    if (!registry.Heartbeat(connection.Session.SessionId))
                    {
                        break;
                    }

                    connection.Send(new ServerMessage { Heartbeat = new Heartbeat() });
                    continue;
                }

                try
                {
                    await HandleAsync(connection.Session, message, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "处理客户端 {Cuid} 的 {Type} 消息时出错。", cuid, message.BodyCase);
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or InvalidOperationException
                                       or RpcException)
        {
        }
        finally
        {
            // 客户端结束请求流或心跳失效：结束消息流。
            connection.Close();
        }
    }

    private async Task HandleAsync(ClientSessionHandle session, ClientMessage message,
        CancellationToken cancellationToken)
    {
        // 消息流可能持续很长时间，每条消息使用新的作用域，避免长期持有同一个数据库上下文。
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var scopedRegistry = services.GetRequiredService<IClientRegistry>();
        switch (message.BodyCase)
        {
            case ClientMessage.BodyOneofCase.Capabilities:
                await scopedRegistry.UpdateCapabilitiesAsync(session.Cuid,
                    Capabilities(message.Capabilities.Capabilities), cancellationToken);
                break;
            case ClientMessage.BodyOneofCase.ClientInfo:
                if (V3Binding.ToSdk(message.ClientInfo.ClientInfo) is { } info)
                {
                    await scopedRegistry.UpdateInfoAsync(session.Cuid, info, cancellationToken);
                }

                break;
            case ClientMessage.BodyOneofCase.ConfigUpload:
                services.GetRequiredService<ClientConfigRequests>()
                    .Complete(session.Cuid, message.ConfigUpload.RequestId, message.ConfigUpload.Payload);
                break;
            case ClientMessage.BodyOneofCase.Audit:
                await WriteAuditAsync(services, session, message.Audit, cancellationToken);
                break;
            case ClientMessage.BodyOneofCase.PluginResult:
                var result = message.PluginResult;
                var operationResult = new ClientPluginOperationResult(result.RequestId, result.PluginId,
                    string.IsNullOrEmpty(result.Version) ? null : result.Version, ToStatus(result.Status),
                    string.IsNullOrWhiteSpace(result.Message) ? null : result.Message);
                foreach (var sink in services.GetServices<IClientPluginResultSink>())
                {
                    await sink.OnResultAsync(session.Cuid, operationResult, cancellationToken);
                }

                break;
        }
    }

    private async Task WriteAuditAsync(IServiceProvider services, ClientSessionHandle session, AuditEvent audit,
        CancellationToken cancellationToken)
    {
        var client = await services.GetRequiredService<IClientDirectory>().GetAsync(session.ClientId, cancellationToken);
        if (client == null)
        {
            return;
        }

        var now = time.GetUtcNow();
        var auditEvent = new ClassIslandAuditEvent(client.ClientId, client.Cuid, client.OrgNodeId,
            (AuditEvents)audit.Event, audit.Payload, audit.Timestamp?.ToDateTimeOffset() ?? now, now);
        foreach (var sink in services.GetServices<IClassIslandAuditSink>())
        {
            await sink.WriteAsync(auditEvent, cancellationToken);
        }
    }

    private static ClientPluginOperationStatus ToStatus(PluginOperationStatus status) => status switch
    {
        PluginOperationStatus.PendingRestart => ClientPluginOperationStatus.PendingRestart,
        PluginOperationStatus.AlreadyDone => ClientPluginOperationStatus.AlreadyDone,
        PluginOperationStatus.Declined => ClientPluginOperationStatus.Declined,
        PluginOperationStatus.VerificationFailed => ClientPluginOperationStatus.VerificationFailed,
        PluginOperationStatus.WaitingConfirmation => ClientPluginOperationStatus.WaitingConfirmation,
        _ => ClientPluginOperationStatus.Failed,
    };

    private async Task<(SessionResult Result, string Message)?> CheckClientAsync(Guid cuid,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetByCuidAsync(cuid, cancellationToken);
        if (client == null || await clientKeys.GetAsync(cuid, cancellationToken) == null)
        {
            return (SessionResult.NotRegistered, "客户端尚未注册，请重新注册。");
        }

        return client.ApprovalState switch
        {
            ClientApprovalState.Pending => (SessionResult.Pending, "客户端正在等待管理员审批。"),
            ClientApprovalState.Rejected => (SessionResult.Rejected, "客户端已被管理员拒绝。"),
            _ => null,
        };
    }

    private ClientSessionHandle RequireSession(ServerCallContext context)
    {
        var headers = context.RequestHeaders;
        if (!Guid.TryParse(headers.GetValue("cuid"), out var cuid) ||
            !Guid.TryParse(headers.GetValue("session"), out var sessionId) ||
            connections.GetSession(cuid, sessionId) is not { } session ||
            !registry.Heartbeat(sessionId))
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "会话无效或已过期，请重新建立会话。"));
        }

        return session;
    }

    private static string[] Capabilities(IEnumerable<string> capabilities) =>
        capabilities.Take(MaxCapabilities).ToArray();

    private static string? RemoteIp(ServerCallContext context) =>
        context.GetHttpContext().Connection.RemoteIpAddress?.ToString();

    private static RegisterResponse RegisterFailed(string message) =>
        new() { Result = RegisterResult.Invalid, Message = message };

    private static CompleteSessionResponse SessionFailed(SessionResult result, string message) =>
        new() { Result = result, Message = message };
}
