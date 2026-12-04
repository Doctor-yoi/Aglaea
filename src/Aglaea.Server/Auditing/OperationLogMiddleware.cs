using System.Diagnostics;
using System.Text.Json;
using Aglaea.Kernel.Auditing;
using Aglaea.Kernel.Identity;
using Aglaea.Kernel.Plugins;
using Aglaea.PluginSdk;
using Aglaea.Server.Auth;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Identity;

namespace Aglaea.Server.Auditing;

/// <summary>
/// 记录管理用户发起的写操作。
/// </summary>
/// <remarks>
/// 只记录 POST、PUT、PATCH、DELETE 请求，且请求须由管理用户的访问令牌认证，或由端点显式要求记录（如登录）；
/// 客户端绑定等匿名请求不记录。不记录请求体和查询字符串，避免写入密码等敏感信息。
/// 写入日志失败只记录错误，不影响请求本身。
/// </remarks>
internal sealed partial class OperationLogMiddleware(
    RequestDelegate next,
    IServiceScopeFactory scopeFactory,
    TimeProvider time,
    ILogger<OperationLogMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, OperationLogScope scope)
    {
        if (!IsMutation(context.Request.Method))
        {
            await next(context);
            return;
        }

        var timestamp = time.GetUtcNow();
        var stopwatch = Stopwatch.StartNew();
        int? statusOverride = null;
        try
        {
            await next(context);
        }
        catch (Exception e)
        {
            // 异常由外层的异常处理中间件转换为响应，这里按相同的规则推断状态码。
            statusOverride = e is DomainException domain
                ? domain.Kind switch
                {
                    DomainErrorKind.NotFound => StatusCodes.Status404NotFound,
                    DomainErrorKind.Conflict => StatusCodes.Status409Conflict,
                    DomainErrorKind.Forbidden => StatusCodes.Status403Forbidden,
                    _ => StatusCodes.Status400BadRequest,
                }
                : StatusCodes.Status500InternalServerError;
            throw;
        }
        finally
        {
            var authenticated = AglaeaAuthenticationHandler.IsUserAuthenticated(context);
            if (!scope.IsSuppressed && (authenticated || scope.Force) && context.GetEndpoint() is { } endpoint)
            {
                var status = statusOverride ?? context.Response.StatusCode;
                await WriteAsync(context, endpoint, scope, authenticated, timestamp, status,
                    (int)stopwatch.ElapsedMilliseconds);
            }
        }
    }

    private async Task WriteAsync(HttpContext context, Endpoint endpoint, OperationLogScope scope,
        bool authenticated, DateTimeOffset timestamp, int status, int durationMs)
    {
        try
        {
            await using var serviceScope = scopeFactory.CreateAsyncScope();
            Guid? userId = scope.UserId;
            var userName = scope.UserName;
            if (authenticated)
            {
                var userManager = serviceScope.ServiceProvider.GetRequiredService<UserManager<AglaeaUser>>();
                userId ??= Guid.TryParse(userManager.GetUserId(context.User), out var id) ? id : null;
                userName ??= userManager.GetUserName(context.User);
            }

            var routeValues = context.Request.RouteValues
                .Where(v => v.Value != null)
                .ToDictionary(v => v.Key, v => Convert.ToString(v.Value));
            var log = new OperationLog
            {
                Timestamp = timestamp,
                UserId = userId,
                UserName = userName,
                Source = endpoint.Metadata.GetMetadata<PluginEndpointMetadata>()?.PluginId
                         ?? OperationLog.KernelSource,
                Action = endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName
                         ?? (endpoint as RouteEndpoint)?.RoutePattern.RawText
                         ?? endpoint.DisplayName
                         ?? "",
                Method = context.Request.Method,
                Path = context.Request.Path.Value ?? "",
                StatusCode = status,
                Succeeded = status is >= 200 and < 300,
                OrgNodeId = scope.OrgNodeId,
                TargetType = scope.TargetType ?? DefaultTargetType(context.Request.Path),
                TargetId = scope.TargetId ?? routeValues.GetValueOrDefault("id"),
                Summary = scope.Summary ?? endpoint.Metadata.GetMetadata<IEndpointSummaryMetadata>()?.Summary,
                RouteValues = routeValues.Count > 0 ? JsonSerializer.Serialize(routeValues) : null,
                RemoteIp = context.Connection.RemoteIpAddress?.ToString(),
                UserAgent = context.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null,
                DurationMs = durationMs,
            };
            await serviceScope.ServiceProvider.GetRequiredService<OperationLogService>()
                .WriteAsync(log, CancellationToken.None);
        }
        catch (Exception e)
        {
            LogWriteFailed(e, context.Request.Method, context.Request.Path);
        }
    }

    private static bool IsMutation(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method)
        || HttpMethods.IsDelete(method);

    /// <summary>
    /// 默认的操作对象类型：<c>/api/v1/</c> 之后的第一段，如 <c>/api/v1/clients/{id}</c> 为 <c>clients</c>。
    /// </summary>
    private static string? DefaultTargetType(PathString path)
    {
        var segments = (path.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments is ["api", "v1", var type, ..] ? type : null;
    }

    [LoggerMessage(LogLevel.Error, "写入操作日志失败：{Method} {Path}。")]
    private partial void LogWriteFailed(Exception exception, string method, PathString path);
}
