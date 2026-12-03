using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.PluginSdk;

/// <summary>
/// Aglaea 服务端插件的抽象基类。插件入口程序集中必须有且只有一个公开的非抽象子类，并带有无参构造函数。
/// </summary>
public abstract class AglaeaPlugin
{
    /// <summary>
    /// 插件上下文。在 <see cref="Initialize"/> 调用前由宿主设置。
    /// </summary>
    public IPluginContext Context { get; internal set; } = null!;

    /// <summary>
    /// 注册插件的服务。在宿主构建服务容器之前调用。
    /// </summary>
    public abstract void Initialize(IPluginContext context, IServiceCollection services);

    /// <summary>
    /// 映射插件的端点。在宿主构建完成、开始处理请求之前调用。
    /// </summary>
    public virtual void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
