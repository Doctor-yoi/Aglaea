using Aglaea.Kernel;
using Aglaea.Server.Auth;
using Aglaea.Server.Hosting;
using Aglaea.Server.Infrastructure;
using Aglaea.Server.Organization;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddOpenApi();
builder.AddAglaeaDatabase();
builder.Services.AddAglaeaKernel();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.AddAglaeaAuth();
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

app.MapAglaeaPlugins();

app.MapFallbackToFile("/index.html");

await app.MigrateAglaeaDatabaseAsync();
await app.LogSetupTokenIfUninitializedAsync();
await app.RunAsync();

/// <summary>
/// 服务器基础信息。
/// </summary>
/// <param name="Name">服务器名称。</param>
/// <param name="Version">服务器版本。</param>
public record SystemInfo(string Name, string Version);

public partial class Program;
