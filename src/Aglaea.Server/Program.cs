using System.Text.Json.Serialization;
using Aglaea.Kernel;
using Aglaea.Server.Access;
using Aglaea.Server.Auditing;
using Aglaea.Server.Auth;
using Aglaea.Server.Clients;
using Aglaea.Server.Hosting;
using Aglaea.Server.Infrastructure;
using Aglaea.Server.Organization;
using Aglaea.Server.Plugins;
using Aglaea.Server.Users;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddOpenApi();
// 枚举在 API 中以名称表示，便于前端与插件使用。
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.AddAglaeaDatabase();
builder.Services.AddAglaeaKernel();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
// 请求绑定失败（缺少参数、表单字段等）时抛出异常，由 DomainExceptionHandler 统一返回 ProblemDetails。
// 默认只在开发环境抛出，生产环境返回空的 400，而开发环境又会被当作未处理异常返回 500。
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
builder.AddAglaeaAuth();
builder.AddAglaeaRealtime();
builder.AddAglaeaOperationLog();
builder.AddAglaeaPlugins();

var app = builder.Build();

app.UseExceptionHandler();

app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseDefaultFiles();
app.MapStaticAssets();

app.UseAuthentication();
app.UseAuthorization();
app.UseAglaeaOperationLog();

// API 默认要求登录，匿名端点需要显式声明 AllowAnonymous。
var api = app.MapGroup("/api/v1").RequireAuthorization();
api.MapGet("/system/info", () => new SystemInfo(
        "Aglaea",
        typeof(Program).Assembly.GetName().Version?.ToString() ?? "0.0.0"))
    .AllowAnonymous()
    .WithName("GetSystemInfo")
    .WithTags("System");
api.MapSetupEndpoints();
api.MapAuthEndpoints();
api.MapOrgEndpoints();
api.MapAccessEndpoints();
api.MapUserEndpoints();
api.MapClientEndpoints();
api.MapOperationLogEndpoints();
api.MapPluginManagementEndpoints();
app.MapAglaeaRealtime();

// 插件数据库迁移失败的插件不映射端点，因此迁移在映射插件之前进行。
await app.MigrateAglaeaDatabaseAsync();
await app.MigratePluginDatabasesAsync();
app.MapAglaeaPlugins();

app.MapFallbackToFile("/index.html");

await app.LogSetupTokenIfUninitializedAsync();
await app.RunAsync();

/// <summary>
/// 服务器基础信息。
/// </summary>
/// <param name="Name">服务器名称。</param>
/// <param name="Version">服务器版本。</param>
public record SystemInfo(string Name, string Version);

public partial class Program;
