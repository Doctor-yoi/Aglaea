using Aglaea.PluginSdk.Clients;
using Grpc.Core;
using Grpc.Core.Interceptors;

namespace Aglaea.Plugins.ClassIsland.V2.Grpc;

/// <summary>
/// 校验 v2 客户端的会话。覆盖一元、客户端流、服务端流与双向流全部四类调用。
/// </summary>
/// <remarks>注册与握手服务不使用此拦截器。</remarks>
public sealed class V2SessionInterceptor(V2Connections connections, IClientRegistry registry) : Interceptor
{
    private const string SessionKey = "aglaea.v2.session";

    /// <summary>
    /// 获取已校验的会话。
    /// </summary>
    public static ClientSessionHandle GetSession(ServerCallContext context) =>
        (ClientSessionHandle)context.UserState[SessionKey];

    /// <inheritdoc />
    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(TRequest request,
        ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        Validate(context);
        return continuation(request, context);
    }

    /// <inheritdoc />
    public override Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(
        IAsyncStreamReader<TRequest> requestStream, ServerCallContext context,
        ClientStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Validate(context);
        return continuation(requestStream, context);
    }

    /// <inheritdoc />
    public override Task ServerStreamingServerHandler<TRequest, TResponse>(TRequest request,
        IServerStreamWriter<TResponse> responseStream, ServerCallContext context,
        ServerStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Validate(context);
        return continuation(request, responseStream, context);
    }

    /// <inheritdoc />
    public override Task DuplexStreamingServerHandler<TRequest, TResponse>(
        IAsyncStreamReader<TRequest> requestStream, IServerStreamWriter<TResponse> responseStream,
        ServerCallContext context, DuplexStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Validate(context);
        return continuation(requestStream, responseStream, context);
    }

    private void Validate(ServerCallContext context)
    {
        var headers = context.RequestHeaders;
        if (!Guid.TryParse(headers.GetValue("cuid"), out var cuid) ||
            !Guid.TryParse(headers.GetValue("session"), out var sessionId) ||
            connections.GetSession(sessionId) is not { } session ||
            session.Cuid != cuid ||
            !registry.Heartbeat(sessionId))
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "会话无效或已过期，请重新握手。"));
        }

        context.UserState[SessionKey] = session;
    }
}
