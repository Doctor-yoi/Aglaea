# Aglaea 示例插件（HelloAglaea）

一个最小但完整的第三方服务端插件，用来手动测试插件的上传安装，以及（将来的）向客户端下发安装。它演示：

- 服务端插件入口与 REST 端点：`GET /api/v1/samples/hello?name=`，返回问候语、服务器时间、有权限范围内的在线客户端数和插件版本；
- 插件注册的权限点 `samples.hello.use`；
- 插件自带的前端页面（侧边栏「示例插件」），用 `aglaea-web-sdk` 调用上面的接口；
- 在插件包里内嵌一个 ClassIsland 客户端插件（`client/aglaea.samples.hello.client.cipx`），安装后会在客户端设置中增加「Aglaea 示例」页面。

## 目录

| 路径 | 内容 |
|---|---|
| `Server/` | 服务端插件（net10.0），引用 `Aglaea.PluginSdk` |
| `Client/` | ClassIsland 客户端插件（net8.0），引用 NuGet 包 `ClassIsland.PluginSdk` |
| `../../web/samples/hello-aglaea/` | 插件前端（Vue），用 `aglaeaPlugin()` 构建 |
| `pack.sh` | 构建三部分并打包成 `.cipx` |

## 打包

需要 .NET 10 SDK（客户端插件还需要 .NET 8 targeting pack，`dotnet build` 会自动还原）、Node.js 和 pnpm，并已在 `web/` 执行过 `pnpm install`。

```bash
samples/HelloAglaea/pack.sh
```

输出 `samples/HelloAglaea/artifacts/aglaea.samples.hello-<版本>.cipx`。包结构：

```
manifest.yml                         # host: aglaea，声明权限、web.entry、clientPackage
Aglaea.Samples.HelloAglaea.dll       # 入口程序集（以及 deps.json 等）
web/index.js                         # 前端入口
client/aglaea.samples.hello.client.cipx  # 内嵌的 ClassIsland 客户端插件包
```

> 客户端插件没有使用 ClassIsland PluginSdk 自带的 `CreateCipx` 目标（它依赖 PowerShell 生成 MD5），而是直接把构建输出压缩成 zip，这与 ClassIsland 的 `.cipx` 格式一致。

## 手动测试：上传安装

1. 以 root 或有插件管理权限的账号登录 Web 控制台，打开「插件」页面。
2. 点击「上传插件」，选择上面的 `.cipx`。列表中出现「Aglaea 示例插件」，状态为「重启后安装」，详情里能看到内嵌的客户端包路径和最低客户端版本 2.0.0.0。
3. 重启 Aglaea（Docker 部署：`docker compose restart aglaea`）。日志中应出现「已安装插件 aglaea.samples.hello」「已加载插件 aglaea.samples.hello」。
4. 刷新控制台，侧边栏出现「示例插件」。输入名字点「打招呼」，应显示问候语、服务器时间、在线客户端数和插件版本。
5. 非 root 用户需要被授予包含 `samples.hello.use` 权限的角色才能看到菜单和调用接口。
6. 可以在插件页面停用、卸载插件，同样在重启后生效。

## 下发到客户端

内置的「ClassIsland 客户端插件管理」插件（`aglaea.classisland.clientplugins`）负责签名并下发服务端插件内嵌的客户端插件。客户端需要使用 v3 协议连接（ClassIsland 的 `develop/aglaea` 分支构建），已发布的 2.x 客户端只支持 v2，不能由集控安装插件。

1. 按上一节上传并重启后，打开侧边栏「客户端插件」。列表中出现「Aglaea 示例插件（客户端）」0.1.0.0，可以看到来源、大小和 SHA-256。
2. 点击「分配」，选择节点（对其下所有客户端生效）或单独的客户端。
3. 节点下在线且通过 v3 连接的客户端会立即收到安装指令；离线的客户端在上线时安装。客户端下载插件包，校验 SHA-256 和服务器签名，通过后安装，并回报「等待重启」。
4. 打开「插件安装状态」查看每台客户端的状态：已发送、等待本机确认、等待重启、已安装、本机已拒绝、校验失败、安装失败、不支持。客户端重启后上报 `plugin:aglaea.samples.hello.client@0.1.0.0`，状态变为「已安装」，设置中出现「Aglaea 示例」页面。
5. 被拒绝或校验失败的同一版本不会自动重试，可以在安装状态页或客户端列表的批量操作中「重新推送」。
6. 取消分配后，不再被任何分配覆盖的客户端会卸载由集控安装的该插件（重启后生效）。

客户端本地有「集控安装插件前需要本机确认」开关，默认关闭，只有本机管理员认证后才能开启，集控策略不能覆盖。开启后每次安装都需要在客户端上确认。

也可以手动验证客户端插件本身：把包里的 `client/aglaea.samples.hello.client.cipx` 解出来，通过客户端的插件页面从本地安装，重启客户端后在设置中找到「Aglaea 示例」页面。
