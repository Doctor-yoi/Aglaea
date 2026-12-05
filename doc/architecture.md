# Aglaea 架构设计

Aglaea 是 ClassIsland 的新一代集控服务器，采用**微内核 + 插件**架构（“万物皆插件”）。

## 设计目标

- **微内核**：内核只提供所有插件都依赖的基础能力，其余功能（包括与客户端通信的协议本身）都由插件实现。部署时自带一批内置插件。
- **可插拔的客户端绑定**：与 ClassIsland 客户端的通信由“绑定插件”负责。内置 v3 协议原生绑定和 v2 协议兼容绑定，老版本客户端的兼容性通过启用或停用 v2 绑定插件来控制。
- **面向能力**：功能插件只依赖客户端“能力”，不关心客户端使用哪种绑定或哪个版本。Web 界面根据客户端的能力动态决定显示哪些功能。
- **两端插件**：服务端插件可以内嵌客户端插件，由服务端签名后下发给客户端，两端通过协议中的通用插件消息通道通信。

## 组成

```
src/
  Aglaea.AppHost/          Aspire 编排：PostgreSQL + Server + 前端开发服务器；导出 docker-compose
  Aglaea.ServiceDefaults/  OpenTelemetry、健康检查等服务默认配置
  Aglaea.Kernel/           内核领域模型与服务（不依赖 ClassIsland）
  Aglaea.PluginSdk/        服务端插件 SDK（公开 API）
  Aglaea.Server/           ASP.NET 宿主：插件宿主、认证、REST、SignalR、SPA 托管
plugins/                   内置插件
web/aglaea.client/         Web 外壳（Vue 3 + Naive UI）
web/packages/aglaea-web-sdk/  插件前端 SDK
tests/                     测试
vendors/ClassIsland/       ClassIsland 仓库（git submodule），供 ClassIsland 相关插件引用共享模型与 protobuf
```

## 内核职责

| 模块 | 职责 |
|---|---|
| 插件宿主 | 解析 `.cipx` 插件包，按依赖顺序在独立的 `AssemblyLoadContext` 中加载插件；安装、卸载、启用、停用（重启后生效）；为插件执行数据库迁移 |
| 身份与权限 | ASP.NET Identity（Bearer 令牌 + 刷新、锁定、TOTP 2FA）；插件注册权限点；角色是权限点的集合；角色在组织树节点上授予，对子树生效 |
| 组织树 | 学校 → 年级 → 班级等自定义层级；节点注册码与入组审批 |
| 客户端登记表 | 客户端标识、所属节点、审批状态、在线状态、客户端信息、硬件指纹、能力集合 |
| 实时推送 | 通过 SignalR 向 Web 推送在线状态、客户端信息与能力的变化 |
| 操作日志 | 记录所有管理操作 |
| Web 外壳 | 登录、组织树、客户端、用户与角色、插件管理、系统设置；动态加载插件页面，按 JSON Schema 渲染插件设置表单 |

## 插件包

服务端插件沿用 ClassIsland 客户端的 `.cipx` 格式（zip + `manifest.yml` + 入口程序集）。公共字段与客户端 `PluginManifest` 保持一致，Aglaea 额外识别以下字段：

```yaml
id: aglaea.plugins.example
name: 示例插件
version: 1.0.0
apiVersion: 1.0.0           # Aglaea PluginSdk 版本
author: ...
entranceAssembly: Aglaea.Plugins.Example.dll
dependencies: []

host: aglaea                # 标识服务端插件；缺省时视为客户端插件
web:
  entry: web/index.js       # 可选，插件前端 ESM 入口
clientPackage:              # 可选，内嵌的客户端插件
  path: client/example.cipx
  minClientVersion: 2.2.0.0
permissions:                # 插件注册的权限点
  - id: example.read
    name: 查看示例
capabilities:               # 插件功能依赖的客户端能力
  - plugin:example.client
```

- 不带 `host: aglaea` 的包被视为客户端插件。目前只支持下发服务端插件内嵌的客户端插件，单独上传客户端插件尚未实现。
- 内嵌的客户端插件由 `aglaea.classisland.clientplugins` 插件管理：管理员把它分配给组织节点（沿组织树继承）或单个客户端，插件在客户端上线、能力变化或分配变化时，向缺少该插件且具备 `plugin.install` 能力的客户端发送安装指令，取消分配后卸载由集控安装的插件。安装指令携带插件包的 SHA-256 与服务器签名（见 [v3 协议](protocol/v3.md)），客户端用加入集控时保存的服务器公钥校验，签名不符一律拒绝。客户端是否已安装以它上报的能力 `plugin:{id}@{version}` 为准。

## 客户端绑定与能力

绑定插件实现 `IClientBinding`，负责传输与协议，向内核报告注册、会话打开与关闭、心跳、客户端信息和能力。

- **在线状态**：会话打开即在线，心跳超时或会话关闭即离线。
- **客户端信息**：连接 IP、CUID、客户端版本、所有网卡的 MAC 与本地 IP、计算机名、操作系统、架构、运行时、开机时长、启动时间、CPU、内存、显示器、机器序列号（用作硬件指纹，识别重装）。
- **能力**：形如 `notify`、`restart`、`config.delivery.components`、`config.pull.logs`、`plugin.install`、`plugin.channel`、`screenshot`、`plugin:<id>@<version>`。v3 客户端在握手时上报能力并增量更新；v2 客户端由 v2 绑定按协议版本推断。
- **前端动态显示**：查看单个客户端时，只显示其具备能力的功能，缺少能力的功能给出原因与补救入口（如一键下发所需客户端插件）；对组织节点批量操作时，显示能力覆盖率并自动跳过不支持的客户端。

## ClassIsland 相关插件

- **ClassIsland.Core**：ClassIsland 配置对象存储（直接保存 ClassIsland 共享模型的 JSON，原样往返）、沿组织树的有效配置解析、按内容哈希计算的 manifest 版本、`DataUpdated` 推送。
- **ClassIsland.V2**：v2 协议兼容绑定，服务已发布的 2.x 客户端。
- **ClassIsland.V3**：v3 协议原生绑定（见 [protocol/v3.md](protocol/v3.md)），客户端密钥对签名握手、注册码入组、全量客户端信息与能力上报、通用插件消息通道。
- **功能插件**：档案、策略与凭据、设置、组件、自动化、通知、审计、诊断（含远程截图）、客户端插件下发、旧版数据导入。

## 数据

只使用 PostgreSQL。内核使用 `public` schema，每个插件使用独立的 `plugin_<id>` schema 与独立的迁移。开发时由 Aspire 自动拉起 PostgreSQL，部署时可以用导出的 docker-compose 一键拉起。

插件有两种保存数据的方式：

- **独立 schema**：继承 `PluginDbContext`，用 `services.AddPluginDbContext<T>(context)` 注册。schema 名为 `plugin_` 加上把 `.`、`-` 替换为 `_` 的插件 ID（超过 63 个字符时截断并附加哈希），迁移历史表也在该 schema 中。服务器启动时在映射插件端点之前按加载顺序执行迁移，迁移失败的插件及必需依赖它的插件标记为加载失败，不映射端点。迁移用 `dotnet ef migrations add` 生成，设计时工厂使用 `PluginDatabase.CreateDesignTimeOptions<T>(插件 ID)`；生成时 SDK 程序集需要在插件的输出目录中。
- **键值存储**：注入 `IPluginStore<插件入口类型>`，值以 JSON 保存在内核的 `PluginData` 表中，适合设置等少量数据。

插件卸载后数据保留。
