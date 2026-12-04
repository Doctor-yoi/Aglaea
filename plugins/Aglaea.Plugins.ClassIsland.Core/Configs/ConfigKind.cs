namespace Aglaea.Plugins.ClassIsland.Core.Configs;

/// <summary>
/// 配置对象的类型。
/// </summary>
public enum ConfigKind
{
    /// <summary>
    /// 科目（档案项）。
    /// </summary>
    Subject,

    /// <summary>
    /// 时间表（档案项）。
    /// </summary>
    TimeLayout,

    /// <summary>
    /// 课表（档案项）。
    /// </summary>
    ClassPlan,

    /// <summary>
    /// 课表群（档案项）。
    /// </summary>
    ClassPlanGroup,

    /// <summary>
    /// 集控策略。内容为 <c>ManagementPolicy</c> 的部分字段，按字段继承。
    /// </summary>
    Policy,

    /// <summary>
    /// 集控凭据（<c>ManagementCredentialConfig</c>）。取最近的一个。
    /// </summary>
    Credential,

    /// <summary>
    /// 默认设置（<c>Settings</c>）。取最近的一个。
    /// </summary>
    DefaultSettings,

    /// <summary>
    /// 组件配置（<c>ComponentProfile</c>）。取最近的一个。
    /// </summary>
    Components,
}

/// <summary>
/// 配置对象类型的辅助方法。
/// </summary>
public static class ConfigKinds
{
    /// <summary>
    /// 是否为档案项。档案项在各层级间取并集，相同键时近的覆盖远的。
    /// </summary>
    public static bool IsProfileItem(this ConfigKind kind) =>
        kind is ConfigKind.Subject or ConfigKind.TimeLayout or ConfigKind.ClassPlan or ConfigKind.ClassPlanGroup;
}
