"""pytest fixtures for the #151 third-party compatibility suite.

Lifecycle (policy: E2E runs in Docker, complete teardown):
  docker compose -f tests/compat/docker-compose.compat.yml up -d --build
  → wait /api/health → create simulators via REST → tests → down -v
Set UDS_COMPAT_KEEP=1 to leave the stack up for debugging, or
UDS_COMPAT_BASE to run against an externally managed stack.
"""

from __future__ import annotations

import os
import subprocess
from pathlib import Path

import pytest

from uds_rest import UdsRest

HERE = Path(__file__).resolve().parent
COMPOSE_FILE = HERE / "docker-compose.compat.yml"

BASE_URL = os.environ.get("UDS_COMPAT_BASE", "http://127.0.0.1:15080")
ADMIN_USER = os.environ.get("UDS_ADMIN_USER", "admin")
ADMIN_PASSWORD = os.environ.get("UDS_ADMIN_PASSWORD", "Compat!Test1")

# ホスト側固定ポート (compose のポート公開と必ず一致させること)。
MODBUS_PORT = int(os.environ.get("UDS_COMPAT_MODBUS_PORT", "15020"))
MELSEC_PORT = int(os.environ.get("UDS_COMPAT_MELSEC_PORT", "14999"))
MELSEC_ASCII_PORT = int(os.environ.get("UDS_COMPAT_MELSEC_ASCII_PORT", "14998"))
FINS_PORT = int(os.environ.get("UDS_COMPAT_FINS_PORT", "19600"))
SLMP_PORT = int(os.environ.get("UDS_COMPAT_SLMP_PORT", "15100"))
OPCUA_PORT = int(os.environ.get("UDS_COMPAT_OPCUA_PORT", "14840"))
HOST = "127.0.0.1"


def _compose(*args: str) -> None:
    subprocess.run(
        ["docker", "compose", "-f", str(COMPOSE_FILE), *args],
        check=True,
        cwd=str(COMPOSE_FILE.parent),
    )


@pytest.fixture(scope="session")
def stack() -> UdsRest:
    keep = os.environ.get("UDS_COMPAT_KEEP") == "1"
    external = os.environ.get("UDS_COMPAT_BASE") is not None
    if not external:
        _compose("up", "-d", "--build")
    rest = UdsRest(BASE_URL, ADMIN_USER, ADMIN_PASSWORD)
    rest.wait_healthy()
    yield rest
    if not external and not keep:
        _compose("down", "-v")


@pytest.fixture(scope="session")
def modbus_sim(stack: UdsRest) -> str:
    return stack.ensure_simulator("modbus", MODBUS_PORT)


@pytest.fixture(scope="session")
def melsec_sim(stack: UdsRest) -> str:
    return stack.ensure_simulator("mitsubishi", MELSEC_PORT)


@pytest.fixture(scope="session")
def melsec_ascii_sim(stack: UdsRest) -> str:
    return stack.ensure_simulator("mitsubishi", MELSEC_ASCII_PORT,
                                  series="QJ71E71_ASCII_Station1")


@pytest.fixture(scope="session")
def fins_sim(stack: UdsRest) -> str:
    return stack.ensure_simulator("omron", FINS_PORT, udp=FINS_PORT)


@pytest.fixture(scope="session")
def slmp_sim(stack: UdsRest) -> str:
    return stack.ensure_simulator("keyence", SLMP_PORT)
