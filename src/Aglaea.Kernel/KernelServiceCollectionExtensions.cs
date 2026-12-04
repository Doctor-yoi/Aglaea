using Aglaea.Kernel.Access;
using Aglaea.Kernel.Auditing;
using Aglaea.Kernel.Clients;
using Aglaea.Kernel.Organization;
using Aglaea.Kernel.Plugins;
using Aglaea.PluginSdk;
using Aglaea.PluginSdk.Clients;
using Aglaea.PluginSdk.Data;
using Aglaea.PluginSdk.Organization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aglaea.Kernel;

/// <summary>
/// 注册内核服务。
/// </summary>
public static class KernelServiceCollectionExtensions
{
    /// <summary>
    /// 注册内核服务。内核数据库上下文 <see cref="Data.AglaeaDbContext"/> 与 <see cref="ICurrentUser"/> 由宿主另行注册。
    /// </summary>
    public static IServiceCollection AddAglaeaKernel(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<OrgService>();
        services.AddScoped<EnrollmentCodeService>();

        services.AddSingleton(KernelPermissions.Source);
        services.AddSingleton<PermissionRegistry>();
        services.TryAddScoped<ICurrentUser, AnonymousCurrentUser>();
        services.AddScoped<AccessService>();
        services.AddScoped<AccessControl>();
        services.AddScoped<IAccessControl>(sp => sp.GetRequiredService<AccessControl>());
        services.AddScoped<RoleService>();

        services.AddOptions<ClientRegistryOptions>().BindConfiguration(ClientRegistryOptions.SectionName);
        services.AddSingleton<ClientSessionTracker>();
        services.AddSingleton<ClientEventDispatcher>();
        services.AddSingleton<IClientEventPublisher>(sp => sp.GetRequiredService<ClientEventDispatcher>());
        services.AddHostedService(sp => sp.GetRequiredService<ClientEventDispatcher>());
        services.AddScoped<ClientRegistry>();
        services.AddScoped<IClientRegistry>(sp => sp.GetRequiredService<ClientRegistry>());
        services.AddScoped<ClientService>();
        services.AddScoped<IClientDirectory, ClientDirectory>();
        services.AddScoped<IOrgDirectory, OrgDirectory>();
        services.AddHostedService<ClientSessionSweeper>();

        services.AddSingleton<IPluginDatabaseConnection, PluginDatabaseConnection>();
        services.AddScoped(typeof(IPluginStore<>), typeof(PluginStore<>));

        services.AddScoped<OperationLogService>();
        services.AddSingleton<OperationLogRetentionService>();
        services.AddHostedService(sp => sp.GetRequiredService<OperationLogRetentionService>());
        return services;
    }
}
