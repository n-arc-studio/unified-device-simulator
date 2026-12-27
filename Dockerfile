# Unified Device Simulator OPC UA 単体イメージ (#47)
# シミュレータを内蔵し、それらを OPC UA で公開するコンテナ。
# Web GUI 付きで運用する場合は Dockerfile.web（OPC UA 公開を内包）を使う。
# ci.yml の docker ジョブ（context: . / linux/amd64,linux/arm64 → GHCR）からビルドされる。

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# 依存関係の復元をキャッシュするため、まずプロジェクトファイルのみをコピー。
COPY ["UnifiedDeviceSimulator.sln", "Directory.Build.props", "./"]
COPY ["src/", "src/"]

# OPC UA スタックはリフレクションに依存するためトリミングしない。
# 参照プロジェクトの .nupkg 生成（GeneratePackageOnBuild）は Docker ビルドでは不要なので無効化。
RUN dotnet publish src/UnifiedDeviceSimulator.OpcUaServer/UnifiedDeviceSimulator.OpcUaServer.csproj \
    -c Release -o /app/publish \
    /p:UseAppHost=false /p:GeneratePackageOnBuild=false

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish ./

# OPC UA 標準ポート。環境変数 OPCUA_PORT / OPCUA_PKI_ROOT で上書き可能。
EXPOSE 4840
ENV OPCUA_PORT=4840
ENV OPCUA_PKI_ROOT=/app/pki

ENTRYPOINT ["dotnet", "UnifiedDeviceSimulator.OpcUaServer.dll"]
