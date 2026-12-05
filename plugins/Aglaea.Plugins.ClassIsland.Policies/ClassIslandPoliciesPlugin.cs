using Aglaea.Plugins.ClassIsland.Core.Api;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Organization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.Plugins.ClassIsland.Policies;

/// <summary>
/// ClassIsland 策略与凭据插件。策略与凭据作为核心插件的配置对象保存，本插件提供编辑页面与生成凭据的接口。
/// </summary>
public sealed class ClassIslandPoliciesPlugin : AglaeaPlugin
{
    /// <summary>
    /// 插件 ID。
    /// </summary>
    public const string PluginId = "aglaea.classisland.policies";

    /// <inheritdoc />
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/v1/classisland/credentials").WithTags("ClassIsland")
            .MapPost("/password", CreatePasswordCredentialAsync)
            .WithName("CreateClassIslandPasswordCredential")
            .WithSummary("生成密码凭据")
            .WithDescription("按 ClassIsland 的格式生成密码凭据字符串（加盐 SHA-256），用于凭据配置的用户凭据或管理员凭据。服务器不保存密码。");
    }

    private static async Task<Ok<CredentialStringDto>> CreatePasswordCredentialAsync(PasswordCredentialRequest request,
        IAccessControl access, IOrgDirectory org, CancellationToken cancellationToken)
    {
        await access.EnsurePermissionAsync(CorePermissions.ConfigWrite, org.RootId, cancellationToken);
        if (string.IsNullOrEmpty(request.Password) || request.Password.Length > 256)
        {
            throw new DomainException(DomainErrorKind.Invalid, "classisland_credential_invalid",
                "密码不能为空，且不超过 256 个字符。");
        }

        return TypedResults.Ok(new CredentialStringDto(ClassIslandCredentials.CreatePassword(request.Password)));
    }
}

/// <summary>
/// 生成密码凭据。
/// </summary>
public record PasswordCredentialRequest(string Password);

/// <summary>
/// ClassIsland 凭据字符串。
/// </summary>
public record CredentialStringDto(string Credential);
