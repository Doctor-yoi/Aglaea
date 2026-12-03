using Aglaea.Server.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddOpenApi();
builder.AddAglaeaDatabase();
builder.AddAglaeaPlugins();

var app = builder.Build();

app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseDefaultFiles();
app.MapStaticAssets();

var api = app.MapGroup("/api/v1");
api.MapGet("/system/info", () => new SystemInfo(
        "Aglaea",
        typeof(Program).Assembly.GetName().Version?.ToString() ?? "0.0.0"))
    .WithName("GetSystemInfo")
    .WithTags("System");

app.MapAglaeaPlugins();

app.MapFallbackToFile("/index.html");

await app.MigrateAglaeaDatabaseAsync();
await app.RunAsync();

/// <summary>
/// 服务器基础信息。
/// </summary>
/// <param name="Name">服务器名称。</param>
/// <param name="Version">服务器版本。</param>
public record SystemInfo(string Name, string Version);

public partial class Program;
