#!/usr/bin/env bash
# #151 サードパーティ互換テスト 一コマンド実行。
#   docker compose up -d --build → /api/health 待ち → pytest (+ node-opcua) → down -v
# 後片付けは trap で必ず行う (リポジトリにも Docker にもゴミを残さない)。
#
#   KEEP=1 bash tests/compat/run.sh     # デバッグ用にスタックを残す
set -euo pipefail
cd "$(dirname "$0")"

COMPOSE="docker compose -f docker-compose.compat.yml"
PY="${PYTHON:-python}"
VENV="${UDS_COMPAT_VENV:-.venv}"

cleanup() {
  if [ "${KEEP:-0}" != "1" ]; then
    $COMPOSE down -v || true
  else
    echo "KEEP=1: スタックを保持します (${COMPOSE} down -v で破棄)"
  fi
}
trap cleanup EXIT

echo "== build + up =="
$COMPOSE up -d --build

echo "== wait /api/health =="
for i in $(seq 1 60); do
  if curl -fsS http://127.0.0.1:15080/api/health >/dev/null 2>&1; then
    echo "healthy"
    break
  fi
  if [ "$i" = 60 ]; then
    echo "healthcheck timeout" >&2
    $COMPOSE logs --tail 50 web >&2 || true
    exit 1
  fi
  sleep 2
done

echo "== venv + locked deps =="
if [ ! -x "$VENV/Scripts/python.exe" ] && [ ! -x "$VENV/bin/python" ]; then
  "$PY" -m venv "$VENV"
fi
if [ -x "$VENV/Scripts/python.exe" ]; then VPY="$VENV/Scripts/python.exe"; else VPY="$VENV/bin/python"; fi
"$VPY" -m pip install --quiet --disable-pip-version-check -r requirements.lock

if [ ! -d opcua/node_modules ]; then
  echo "== npm ci (opcua) =="
  (cd opcua && npm ci --no-audit --no-fund)
fi

echo "== pytest =="
# スタックは run.sh が管理する: conftest に外部管理と認識させ、pytest 終了時の
# down -v を抑止する (でないと npm test の前にスタックが消える)。
export UDS_COMPAT_BASE="http://127.0.0.1:15080"
export UDS_COMPAT_OPCUA_URL="opc.tcp://127.0.0.1:14840"
PYTEST_STATUS=0
"$VPY" -m pytest -v . || PYTEST_STATUS=$?

echo "== node-opcua =="
( cd opcua && npm test ) || { [ "$PYTEST_STATUS" -eq 0 ] && PYTEST_STATUS=1; }

exit $PYTEST_STATUS
