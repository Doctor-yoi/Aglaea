# 提交范围

在本仓库提交时，请遵守[约定式提交规范](https://www.conventionalcommits.org/zh-hans/v1.0.0/)，并尽量为提交添加以下范围之一。如果没有合适的范围，可以修改此文档添加新的范围。

示例：`feat(plugin-host): 支持按依赖顺序加载插件`、`fix(binding/classisland-v2): 修复注册时会话校验错误`。

## 内核

| 范围          | 说明                                  |
|-------------|-------------------------------------|
| kernel      | 内核领域模型与服务的通用更改                     |
| plugin-host | 插件宿主：插件包解析、加载、依赖、安装与启停              |
| sdk         | 服务端插件 SDK（`Aglaea.PluginSdk`）的公共 API |
| auth        | 认证：登录、令牌、2FA                        |
| rbac        | 角色、权限点与组织树范围授权                      |
| org         | 组织树、注册码与审批                          |
| clients     | 客户端登记表、在线状态、客户端信息与能力探测             |
| realtime    | 实时推送（SignalR）                       |
| oplog       | 管理操作日志                              |

## 宿主与基础设施

| 范围      | 说明                         |
|---------|----------------------------|
| server  | ASP.NET 宿主（`Aglaea.Server`） |
| apphost | Aspire AppHost 与服务默认配置     |
| data    | 数据库、迁移                     |
| deploy  | Docker / compose / 部署脚本    |
| build   | 构建系统、CI                    |
| test    | 测试基础设施                     |
| docs    | 文档                         |

## Web

| 范围         | 说明                         |
|------------|----------------------------|
| web        | Web 外壳的通用更改                |
| web/xxx    | Web 外壳中 xxx 页面或模块，如 `web/clients` |
| web-sdk    | 插件前端 SDK（`aglaea-web-sdk`）  |

## 插件

| 范围                     | 说明                            |
|------------------------|-------------------------------|
| binding/classisland-v2 | ClassIsland Cyrene_MSP v2 兼容绑定 |
| binding/classisland-v3 | ClassIsland Cyrene_MSP v3 原生绑定 |
| plugins/xxx            | 内置插件 xxx，如 `plugins/profiles`  |

| samples/xxx            | 示例插件 xxx，如 `samples/hello-aglaea` |

插件的 Web 界面更改同样使用 `plugins/xxx`（示例插件使用 `samples/xxx`）。
