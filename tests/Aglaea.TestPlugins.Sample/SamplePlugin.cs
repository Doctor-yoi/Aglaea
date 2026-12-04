using Aglaea.PluginSdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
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
    }

    public override void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/sample/greet", (IGreeter greeter) => greeter.Greet("sample"));
        endpoints.MapPost("/sample/echo", (string text) => text).WithName("SampleEcho");
    }
}
