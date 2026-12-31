# Unified Device Simulator — 唯一の Docker イメージ
# React SPA と .NET Web ホスト（REST API + SignalR + OPC UA 公開）を同一イメージに同梱し、
# 単一ポートから UI と API を配信する。OPC UA は 4840 で別途リッスンする (#47)。
# OPC UA だけを単独で使いたい場合もこのイメージで、4840 を見ればよい。
#
#   docker compose up --build -d      # http://localhost:5080/
#   docker build -t unified-device-simulator/web .
#
# ci.yml の docker ジョブ（context: . / linux/amd64,linux/arm64 → GHCR）からビルドされる。
#
# 起動には管理者パスワードが必須 (#72)。コンテナは対話コンソールを持たないため、
# UDS_ADMIN_PASSWORD を渡さない限り初回起動で終了する（既定パスワードは意図的に無い）。
#   docker run -e UDS_ADMIN_PASSWORD='...' -p 5080:5080 -p 4840:4840 unified-device-simulator/web
# compose は同じディレクトリの .env を読む（.env.example をコピーして作成する）。

# ---------- Stage 1: React SPA ビルド ----------
FROM node:24-alpine AS spa
WORKDIR /spa

# npm ci のレイヤをキャッシュするため、まずマニフェストのみコピーする。
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci --no-audit --no-fund

COPY frontend/ ./
RUN npm run build

# ---------- Stage 2: .NET publish ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# タグ名（例 v1.2.3 の 1.2.3）。未指定なら Directory.Build.props の既定値を使う。
# DLL のファイルバージョンと Web GUI 右上の表記 (#108) がこの値になる。
ARG VERSION

# 依存関係の復元をキャッシュするため、まずプロジェクトファイルのみをコピーする。
COPY ["UnifiedDeviceSimulator.sln", "Directory.Build.props", "./"]
# Directory.Build.props の ApplicationIcon / PackageIcon が assets/brand を参照するため必須 (#93)。
COPY ["assets/", "assets/"]
COPY ["src/", "src/"]

# SPA は Stage 1 の成果物を後段で直接配置するため、ImportSpaDist ターゲットは発火しない。
# 参照プロジェクトの .nupkg 生成（GeneratePackageOnBuild）は Docker ビルドでは不要なので無効化。
# VERSION が渡されたときだけ -p:Version を付ける（未指定は props の既定値のまま）。
RUN set -eu; \
    [ -n "${VERSION:-}" ] && VER="/p:Version=${VERSION}" || VER=""; \
    dotnet publish src/UnifiedDeviceSimulator.Web/UnifiedDeviceSimulator.Web.csproj \
    -c Release -o /app/publish \
    /p:UseAppHost=false /p:GeneratePackageOnBuild=false ${VER}

# ---------- Stage 3: runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# コンテナ内は常に本番設定。バインドアドレスはイメージ内で固定（0.0.0.0）し、
# 公開ポートは compose / docker run の -p で制御する。
ENV ASPNETCORE_ENVIRONMENT=Production
ENV HOME=/data

# 管理者ユーザー名 (#72)。パスワードはイメージに焼き込まない — 必ず実行時に -e / environment で渡す。
ENV UDS_ADMIN_USER=admin

COPY --from=build /app/publish ./
COPY --from=spa /spa/dist ./wwwroot/

# ヘルスチェック用の HTTP クライアント。イメージ軽量化のため最小構成で導入する。
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /data \
    && chown -R $APP_UID:$APP_UID /data

USER $APP_UID

EXPOSE 5080
EXPOSE 4840

HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=3 \
    CMD curl -fsS http://127.0.0.1:5080/api/health || exit 1

ENTRYPOINT ["dotnet", "UnifiedDeviceSimulator.Web.dll", "--bind", "0.0.0.0", "--port", "5080"]
