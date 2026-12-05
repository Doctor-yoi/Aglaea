# syntax=docker/dockerfile:1
# Aglaea 服务器镜像：构建 Web 前端并与服务器一起发布。构建上下文为仓库根目录：
#   docker build -f src/Aglaea.Server/Dockerfile .

FROM node:22-alpine AS web
WORKDIR /src/web
RUN corepack enable
COPY web/package.json web/pnpm-lock.yaml web/pnpm-workspace.yaml ./
COPY web/aglaea.client/package.json aglaea.client/
COPY web/packages/aglaea-web-sdk/package.json packages/aglaea-web-sdk/
RUN --mount=type=cache,id=aglaea-pnpm,target=/root/.local/share/pnpm/store \
    pnpm install --frozen-lockfile
COPY web/ ./
RUN pnpm --filter aglaea.client build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/Aglaea.Server/Aglaea.Server.csproj src/Aglaea.Server/
COPY src/Aglaea.Kernel/Aglaea.Kernel.csproj src/Aglaea.Kernel/
COPY src/Aglaea.PluginSdk/Aglaea.PluginSdk.csproj src/Aglaea.PluginSdk/
COPY src/Aglaea.ServiceDefaults/Aglaea.ServiceDefaults.csproj src/Aglaea.ServiceDefaults/
# 内置插件与其引用的 ClassIsland 子模块（需要先执行 git submodule update --init）。
COPY plugins/ plugins/
COPY vendors/ vendors/
RUN --mount=type=cache,id=aglaea-nuget,target=/root/.nuget/packages \
    dotnet restore src/Aglaea.Server/Aglaea.Server.csproj
COPY src/ src/
COPY --from=web /src/web/aglaea.client/dist/ src/Aglaea.Server/wwwroot/
RUN --mount=type=cache,id=aglaea-nuget,target=/root/.nuget/packages \
    dotnet publish src/Aglaea.Server/Aglaea.Server.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Aglaea__DataPath=/data
RUN mkdir /data && chown "$APP_UID" /data
USER $APP_UID
COPY --from=build /app .
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["dotnet", "Aglaea.Server.dll"]
