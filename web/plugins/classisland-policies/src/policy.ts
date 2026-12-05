/**
 * ClassIsland 限制策略（ManagementPolicy）的字段。值为 null 表示继承上级（节点树中更远的分配），
 * 都未设置时使用客户端的默认值。
 */
export const policyFields = [
  { key: 'DisableProfileEditing', label: '禁止编辑档案', defaultValue: false },
  { key: 'DisableProfileClassPlanEditing', label: '禁止编辑课表', defaultValue: false },
  { key: 'DisableProfileTimeLayoutEditing', label: '禁止编辑时间表', defaultValue: false },
  { key: 'DisableProfileSubjectsEditing', label: '禁止编辑科目', defaultValue: false },
  { key: 'DisableSettingsEditing', label: '禁止编辑应用设置', defaultValue: false },
  { key: 'DisableSplashCustomize', label: '禁止自定义启动画面', defaultValue: false },
  { key: 'DisableDebugMenu', label: '禁用调试菜单', defaultValue: false },
  { key: 'DisableEasterEggs', label: '禁用彩蛋', defaultValue: false },
  { key: 'AllowExitManagement', label: '允许退出集控', defaultValue: true },
] as const

export type PolicyKey = (typeof policyFields)[number]['key']

/**
 * 客户端凭据配置（ManagementCredentialConfig）中的授权等级字段。
 */
export const authorizeLevelFields = [
  { key: 'EditProfileAuthorizeLevel', label: '编辑档案' },
  { key: 'ChangeLessonsAuthorizeLevel', label: '换课' },
  { key: 'EditSettingsAuthorizeLevel', label: '编辑应用设置' },
  { key: 'EditPolicyAuthorizeLevel', label: '编辑策略' },
  { key: 'EditAuthorizeSettingsAuthorizeLevel', label: '编辑授权设置' },
  { key: 'ExitManagementAuthorizeLevel', label: '退出集控' },
  { key: 'ExitApplicationAuthorizeLevel', label: '退出应用' },
] as const

/**
 * 授权等级（AuthorizeLevel），以数字保存。
 */
export const authorizeLevels = [
  { value: 0, label: '无需认证' },
  { value: 1, label: '用户凭据' },
  { value: 2, label: '管理员凭据' },
]
