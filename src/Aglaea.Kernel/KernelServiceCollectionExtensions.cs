using Aglaea.Kernel.Organization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aglaea.Kernel;

/// <summary>
/// 注册内核服务。
/// </summary>
public static class KernelServiceCollectionExtensions
{
    /// <summary>
    /// 注册内核服务。内核数据库上下文 <see cref="Data.AglaeaDbContext"/> 由宿主另行注册。
    /// </summary>
    public static IServiceCollection AddAglaeaKernel(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<OrgService>();
        services.AddScoped<EnrollmentCodeService>();
        return services;
    }
}
