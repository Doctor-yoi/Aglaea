using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.TestPlugins.Sample;

public interface IGreeter
{
    string Greet(string name);
}

public sealed class Greeter(string greeting) : IGreeter
{
    public string Greet(string name) => $"{greeting}, {name}";
}

public sealed class SamplePlugin : AglaeaPlugin
{
    public override void Initialize(IPluginContext context, IServiceCollection services)
    {
        if (context.Configuration.GetValue<bool>("ThrowOnInitialize"))
        {
            throw new InvalidOperationException("按配置要求在初始化时抛出异常。");
        }

        services.AddSingleton<IGreeter>(new Greeter(context.Configuration["Greeting"] ?? "Hello"));
        services.AddPluginDbContext<SampleDbContext>(context);
    }

    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/sample/greet", (IGreeter greeter) => greeter.Greet("sample"));
        endpoints.MapPost("/sample/echo", (string text) => text).WithName("SampleEcho");
        endpoints.MapPost("/sample/notes", async (string text, SampleDbContext db) =>
        {
            db.Notes.Add(new SampleNote { Text = text });
            await db.SaveChangesAsync();
        });
        endpoints.MapGet("/sample/notes",
            async (SampleDbContext db) => await db.Notes.OrderBy(n => n.Id).Select(n => n.Text).ToListAsync());
        endpoints.MapPost("/sample/counter", async (IPluginStore<SamplePlugin> store) =>
        {
            var value = await store.GetAsync<int>("counter") + 1;
            await store.SetAsync("counter", value);
            return value;
        });
    }
}
