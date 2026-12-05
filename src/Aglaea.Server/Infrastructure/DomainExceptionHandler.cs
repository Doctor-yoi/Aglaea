using Aglaea.PluginSdk;
using Microsoft.AspNetCore.Diagnostics;

namespace Aglaea.Server.Infrastructure;

/// <summary>
/// 将 <see cref="DomainException"/> 转换为带有 <c>code</c> 扩展字段的 ProblemDetails 响应；
/// 请求绑定失败（<see cref="BadHttpRequestException"/>，如缺少表单文件）按其状态码返回，而不是 500。
/// </summary>
internal sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is BadHttpRequestException badRequest)
        {
            httpContext.Response.StatusCode = badRequest.StatusCode;
            return await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails =
                {
                    Status = badRequest.StatusCode,
                    Title = "请求格式不正确。",
                    Detail = badRequest.Message,
                    Extensions = { ["code"] = "bad_request" },
                },
            });
        }

        if (exception is not DomainException domainException)
        {
            return false;
        }

        var status = domainException.Kind switch
        {
            DomainErrorKind.NotFound => StatusCodes.Status404NotFound,
            DomainErrorKind.Conflict => StatusCodes.Status409Conflict,
            DomainErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status400BadRequest,
        };
        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = status,
                Title = domainException.Message,
                Extensions = { ["code"] = domainException.Code },
            },
        });
    }
}
