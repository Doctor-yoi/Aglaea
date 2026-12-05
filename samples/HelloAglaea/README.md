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

插件包已经内嵌客户端插件，但**向客户端下发安装目前还不可用**：

- 服务端需要 ClientPlugins 插件（计划 A5）对客户端包签名并下发；
- ClassIsland 客户端需要支持 Cyrene_MSP v3 的插件安装指令和签名校验，现有 2.x 客户端没有这项能力。

在此之前，可以手动验证客户端插件本身：把包里的 `client/aglaea.samples.hello.client.cipx` 解出来，放进 ClassIsland 的插件目录或通过客户端的插件页面从本地安装，重启客户端后在设置中找到「Aglaea 示例」页面。
