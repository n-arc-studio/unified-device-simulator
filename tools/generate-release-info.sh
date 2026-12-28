#!/usr/bin/env bash
# GitHub Releases / NuGet.org / GHCR の配布状況を収集して Markdown を生成する。
#
#   bash tools/generate-release-info.sh [出力ファイル]
#
# 出力先省略時は stdout。CI の docs ジョブが master push 時に再生成し、
# ローカルビルドでも使えるようコミット済みの docs/release-info.md を上書きする。
# 各チャネルは個別に失敗を吸収する（未取得ならプレースホルダを出力して続行）。
set -uo pipefail

REPO="${GITHUB_REPOSITORY:-n-arc-studio/unified-device-simulator}"
NAME="${REPO##*/}"
NUGET_PACKAGE="${NUGET_PACKAGE:-UnifiedDeviceSimulator}"
OUT="${1:-}"
TMP="$(mktemp)"

CURL=(curl -fsSL --retry 3 --retry-delay 2 --connect-timeout 10)
AUTH=()
if [[ -n "${GITHUB_TOKEN:-}" ]]; then
  AUTH=(-H "Authorization: Bearer ${GITHUB_TOKEN}")
fi

# ---------- GitHub Releases -------------------------------------------------
if json=$("${CURL[@]}" "${AUTH[@]}" -H "Accept: application/vnd.github+json" \
  "https://api.github.com/repos/${REPO}/releases?per_page=5" 2>/dev/null); then
  releases_md=$(printf '%s' "$json" | jq -r '
    .[] | "| [\(.tag_name)](\(.html_url)) | \(.published_at[0:10] // "-") | \(.prerelease and "プレリリース" or "安定版") | \([.assets[] | select(.name | test("\\.(msi|tar\\.gz)$")) | "[\(.name)](\(.browser_download_url))"] | if length == 0 then "-" else join(" / ") end) | \([.assets[] | select(.name | endswith(".nupkg")) | .name] | if length == 0 then "-" else "\(length) 件" end)"' 2>/dev/null)
fi
[[ -n "${releases_md:-}" ]] || releases_md='| 取得できず | - | - | - | - |'

# ---------- NuGet.org -------------------------------------------------------
nuget_version='-'
nuget_downloads='-'
lc_package=$(printf '%s' "$NUGET_PACKAGE" | tr '[:upper:]' '[:lower:]')
if json=$("${CURL[@]}" "https://api.nuget.org/v3-flatcontainer/${lc_package}/index.json" 2>/dev/null); then
  stable=$(printf '%s' "$json" | jq -r '[.versions[] | select(. | contains("-") | not)] | last // empty')
  [[ -n "$stable" ]] && nuget_version="$stable"
fi
if json=$("${CURL[@]}" "https://azuresearch-usnc.nuget.org/query?q=packageid:${NUGET_PACKAGE}&prerelease=false" 2>/dev/null); then
  d=$(printf '%s' "$json" | jq -r '.data[0].totalDownloads // empty')
  [[ -n "$d" ]] && nuget_downloads="$d"
fi

# ---------- GHCR ------------------------------------------------------------
ghcr_tags='-'
ghcr_latest='-'
lc_repo=$(printf '%s' "$REPO" | tr '[:upper:]' '[:lower:]')
if token=$("${CURL[@]}" "https://ghcr.io/token?scope=repository:${lc_repo}:pull" 2>/dev/null | jq -r '.token // empty'); then
  if json=$("${CURL[@]}" -H "Authorization: Bearer ${token}" \
    "https://ghcr.io/v2/${lc_repo}/tags/list" 2>/dev/null); then
    tags=$(printf '%s' "$json" | jq -r '.tags // [] | join(", ")')
    [[ -n "$tags" ]] && ghcr_tags="$tags"
    ghcr_latest=$(printf '%s' "$json" | jq -r '
      [.tags[]? | select(. | test("^[0-9]+\\.[0-9]+\\.[0-9]+$"))] | sort | last // "-"')
  fi
fi

# ---------- 出力 ------------------------------------------------------------
{
  echo '<!-- このファイルは tools/generate-release-info.sh が生成する。手編集しないこと。 -->'
  echo
  echo "最終更新: $(date -u +%Y-%m-%d)"
  echo
  echo '| チャネル | 最新 | 詳細・取得 |'
  echo '| --- | --- | --- |'
  echo "| NuGet | [![NuGet](https://img.shields.io/nuget/v/${NUGET_PACKAGE}.svg)](https://www.nuget.org/packages/${NUGET_PACKAGE}/) \`${nuget_version}\` | [パッケージページ](https://www.nuget.org/packages/${NUGET_PACKAGE}/) ・ [![ダウンロード](https://img.shields.io/nuget/dt/${NUGET_PACKAGE}.svg)](https://www.nuget.org/packages/${NUGET_PACKAGE}/)（${nuget_downloads}） |"
  echo "| Docker (GHCR) | \`${ghcr_latest}\` | [ghcr.io/${lc_repo}](https://github.com/${REPO}/pkgs/container/${NAME,,}) ・ タグ: ${ghcr_tags} |"
  echo "| GitHub Release | [![リリース](https://img.shields.io/github/v/release/${REPO}.svg)](https://github.com/${REPO}/releases/latest) | [![ダウンロード合計](https://img.shields.io/github/downloads/${REPO}/total.svg)](https://github.com/${REPO}/releases) |"
  echo
  echo "## リリース一覧"
  echo
  echo '| タグ | 公開日 | 種別 | インストーラ | nupkg |'
  echo '| --- | --- | --- | --- | --- |'
  echo "$releases_md"
  echo
  echo "インストーラ（MSI / tar.gz）と Docker イメージは \`v*\` タグの push で CI が自動生成する。"
  echo "Docker イメージは \`linux/amd64\` と \`linux/arm64\` のマルチアーキテクチャ。"
} > "$TMP"

if [[ -n "$OUT" ]]; then
  mv "$TMP" "$OUT"
else
  cat "$TMP"
  rm -f "$TMP"
fi
