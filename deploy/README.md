# 部署 Aglaea

使用 Docker Compose 一键部署 PostgreSQL 与 Aglaea 服务器（包含 Web 界面）。

## 前置条件

- Docker 与 Docker Compose v2

## 部署

```bash
cd deploy
cp .env.example .env
# 编辑 .env，至少修改 POSTGRES_PASSWORD
docker compose up -d --build
```

启动后访问 `http://服务器地址:8080`（端口由 `AGLAEA_PORT` 决定）。

## 连接 ClassIsland 客户端

服务器开放两个端口：

| 端口（默认） | 协议          | 用途                               |
|---------|-------------|----------------------------------|
| `8080`  | HTTP/1.1、HTTP/2 | Web 界面、管理 API、客户端拉取集控数据      |
| `8081`  | HTTP/2（gRPC） | 客户端注册、握手与命令流                    |

ClassIsland 2.x 客户端通过导入集控配置文件加入集控（设置 → 集控 → 加入集控）。配置文件内容如下：

```json
{
  "IsManagementEnabled": true,
  "ManagementServerKind": 1,
  "ManagementServer": "http://服务器地址:8080",
  "ManagementServerGrpc": "http://服务器地址:8081",
  "ClassIdentity": "注册码"
}
```

加入对话框中的“班级标识”同样可以填写注册码。注册码在 Web 界面中为节点（如班级）生成，客户端会加入该节点；
留空或不是有效注册码时，客户端进入根节点并等待管理员审批。

## 首次初始化

首次启动时需要创建 root 用户。为防止在管理员完成初始化之前被他人抢先，创建 root 用户时需要提供初始化令牌：

- 如果在 `.env` 中设置了 `AGLAEA_SETUP_TOKEN`，使用该令牌；
- 否则查看服务器日志中输出的令牌（每次启动重新生成）：

```bash
docker compose logs aglaea | grep 初始化令牌
```

## 更新

```bash
git pull
docker compose up -d --build
```

数据库迁移在服务器启动时自动执行。

## 数据

| 卷                 | 内容                          |
|-------------------|-----------------------------|
| `aglaea-postgres` | PostgreSQL 数据               |
| `aglaea-data`     | 服务器数据：已安装的插件、插件数据等 |

备份时请同时备份这两个卷。

## 注意事项

- 服务器只提供 HTTP。对外开放时请在前面部署反向代理（如 Nginx、Caddy）并启用 HTTPS。代理 gRPC 端口时需要使用 HTTP/2 转发（如 Nginx 的 `grpc_pass`），并允许长时间连接。
- 不使用 Docker 部署时，用 `Kestrel__Endpoints__<名称>__Url` 与 `Kestrel__Endpoints__<名称>__Protocols` 配置同样的两个端口（见 `docker-compose.yml`）。
- 不使用 Docker 部署时，需要自备 PostgreSQL，并通过 `ConnectionStrings__aglaea-db` 环境变量（或 `appsettings.json` 中的 `ConnectionStrings:aglaea-db`）指定连接字符串。
