using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aglaea.PluginSdk;

/// <summary>
/// Aglaea 服务端插件的抽象基类。插件包的入口程序集中必须有且只有一个公开的非抽象子类。
/// </summary>
public abstract class AglaeaPlugin
{
    /// <summary>
    /// 注册插件的服务。在宿主构建服务容器之前调用。
    /// </summary>
    public abstract void Initialize(IServiceCollection services);

    /// <summary>
    /// 映射插件的端点。在宿主构建完成、开始处理请求之前调用。
    /// </summary>
    public virtual void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
