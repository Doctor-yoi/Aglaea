using Aglaea.Plugins.ClassIsland.Core.Commands;
using Aglaea.PluginSdk.Clients;
using ClassIsland.Shared.Protobuf.Client;
using ClassIsland.Shared.Protobuf.Enum;
using ClassIsland.Shared.Protobuf.Server;
using ClassIsland.Shared.Protobuf.Service;
using Grpc.Core;
using Microsoft.Extensions.Logging;

namespace Aglaea.Plugins.ClassIsland.V2.Grpc;

/// <summary>
/// v2 命令流：客户端每 10 秒发送 Ping 作为心跳，服务器回复 Pong 并下发指令。命令流结束时关闭会话。
/// </summary>
public sealed class ClientCommandDeliverService(
    V2Connections connections,
    IClientRegistry registry,
    ILogger<ClientCommandDeliverService> logger) : ClientCommandDeliver.ClientCommandDeliverBase
{
    /// <inheritdoc />
    public override async Task ListenCommand(IAsyncStreamReader<ClientCommandDeliverScReq> requestStream,
        IServerStreamWriter<ClientCommandDeliverScRsp> responseStream, ServerCallContext context)
    {
        var session = V2SessionInterceptor.GetSession(context);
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
            logger.LogDebug(ex, "客户端 {Cuid} 的命令流已断开。", session.Cuid);
        }
        finally
        {
            connections.Detach(connection);
            await reading;
            await registry.CloseSessionAsync(session.SessionId, CancellationToken.None);
        }
    }

    private async Task ReadAsync(IAsyncStreamReader<ClientCommandDeliverScReq> requestStream,
        V2Connection connection, CancellationToken cancellationToken)
    {
        try
        {
            while (await requestStream.MoveNext(cancellationToken))
            {
                if (requestStream.Current.Type != CommandTypes.Ping)
                {
                    continue;
                }

                if (!registry.Heartbeat(connection.Session.SessionId))
                {
                    break;
                }

                connection.Send(new ClientCommandDeliverScRsp { RetCode = Retcode.Success, Type = CommandTypes.Pong });
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or InvalidOperationException
                                       or RpcException)
        {
        }
        finally
        {
            // 客户端结束请求流或心跳失效：结束命令流。
            connection.Close();
        }
    }
}

/// <summary>
/// v2 审计服务：把客户端上报的审计事件交给审计插件。
/// </summary>
public sealed class AuditService(
    IEnumerable<IClassIslandAuditSink> sinks,
    IClientDirectory clients,
    TimeProvider time) : Audit.AuditBase
{
    /// <inheritdoc />
    public override async Task<AuditScRsp> LogEvent(AuditScReq request, ServerCallContext context)
    {
        var session = V2SessionInterceptor.GetSession(context);
        var client = await clients.GetAsync(session.ClientId, context.CancellationToken);
        if (client == null)
        {
            return new AuditScRsp { Retcode = Retcode.ClientNotFound };
        }

        // 旧版客户端以本地时间计算 Unix 时间戳（秒），这里按原样解释为 UTC。
        var auditEvent = new ClassIslandAuditEvent(client.ClientId, client.Cuid, client.OrgNodeId, request.Event,
            request.Payload, DateTimeOffset.FromUnixTimeSeconds(request.TimestampUtc), time.GetUtcNow());
        foreach (var sink in sinks)
        {
            await sink.WriteAsync(auditEvent, context.CancellationToken);
        }

        return new AuditScRsp { Retcode = Retcode.Success };
    }
}

/// <summary>
/// v2 配置上传服务：客户端收到 GetClientConfig 指令后上传配置。
/// </summary>
public sealed class ConfigUploadService(ClientConfigRequests requests) : ConfigUpload.ConfigUploadBase
{
    /// <inheritdoc />
    public override Task<ConfigUploadScRsp> UploadConfig(ConfigUploadScReq request, ServerCallContext context)
    {
        var session = V2SessionInterceptor.GetSession(context);
        var accepted = requests.Complete(session.Cuid, request.RequestGuidId, request.Payload);
        return Task.FromResult(new ConfigUploadScRsp
        {
            Retcode = accepted ? Retcode.Success : Retcode.InvalidRequest,
            Message = accepted ? "" : "请求不存在或已超时。",
        });
    }
}
