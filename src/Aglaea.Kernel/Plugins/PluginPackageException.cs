namespace Aglaea.Kernel.Plugins;

/// <summary>
/// 插件包无效时抛出的异常。
/// </summary>
public class PluginPackageException(string message, Exception? innerException = null)
    : Exception(message, innerException);
