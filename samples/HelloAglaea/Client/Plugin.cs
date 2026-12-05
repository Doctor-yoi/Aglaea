using Avalonia.Controls;
using Avalonia.Layout;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Aglaea.Samples.HelloAglaea.Client;

/// <summary>
/// 示例客户端插件：在设置中添加一个页面，用来确认插件已经安装并加载。
/// </summary>
[PluginEntrance]
public class Plugin : PluginBase
{
    /// <inheritdoc />
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        Console.WriteLine("Aglaea 示例插件（客户端）已加载。");
        services.AddSettingsPage<HelloSettingsPage>();
    }
}

/// <summary>
/// “Aglaea 示例”设置页面。
/// </summary>
[SettingsPageInfo("aglaea.samples.hello", "Aglaea 示例")]
public class HelloSettingsPage : SettingsPageBase
{
    public HelloSettingsPage()
    {
        Content = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Aglaea 示例插件（客户端）已安装", FontSize = 20 },
                new TextBlock
                {
                    Text = $"版本 {typeof(Plugin).Assembly.GetName().Version}，加载时间 {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                    Opacity = 0.7,
                },
            },
        };
    }
}
