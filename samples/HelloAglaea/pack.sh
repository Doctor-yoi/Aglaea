#!/usr/bin/env bash
# 构建并打包 Aglaea 示例插件，输出 artifacts/aglaea.samples.hello-<版本>.cipx。
# 需要 .NET 10 SDK、Node.js 与 pnpm，并已在 web 目录执行过 pnpm install。
set -euo pipefail

cd "$(dirname "$0")"
root="$(cd ../.. && pwd)"
version="$(sed -n 's/^version: *//p' Server/manifest.yml)"
stage="artifacts/stage"

rm -rf artifacts
mkdir -p "$stage/web" "$stage/client"

echo "==> 构建前端"
(cd "$root/web" && pnpm --filter aglaea-plugin-sample-hello build)

echo "==> 构建服务端插件"
dotnet build Server -c Release --nologo -v quiet

echo "==> 构建客户端插件"
dotnet build Client -c Release --nologo -v quiet

echo "==> 打包"
cp -R Server/bin/Release/net10.0/. "$stage/"
cp -R "$root/web/samples/hello-aglaea/dist/." "$stage/web/"
# 内嵌的客户端插件包：ClassIsland 的 cipx 就是插件构建输出的 zip。
(cd Client/bin/Release/net8.0 && zip -qr -X "../../../../$stage/client/aglaea.samples.hello.client.cipx" . -x '*.pdb')
(cd "$stage" && zip -qr -X "../aglaea.samples.hello-$version.cipx" . -x '*.pdb')
rm -rf "$stage"

echo "完成：$(pwd)/artifacts/aglaea.samples.hello-$version.cipx"
