"""UDS REST API クライアント (#151)。

互換テストの「正」は REST 側に置く: サードパーティクライアントが見る値を、
OpenAPI の正典である REST (PUT/GET /api/devices/...) で予置・検証する。
"""

from __future__ import annotations

import time
from typing import Any

import requests


class UdsRest:
    def __init__(self, base_url: str, user: str, password: str) -> None:
        self.base = base_url.rstrip("/")
        self.session = requests.Session()
        self._login(user, password)

    def _login(self, user: str, password: str) -> None:
        # ログインは AuthApiEndpoints (#72)。フィールド名は userName (シグネチャ通り)。
        r = self.session.post(
            f"{self.base}/api/auth/login",
            json={"userName": user, "password": password},
            timeout=10,
        )
        r.raise_for_status()

    def wait_healthy(self, timeout_s: float = 120.0) -> None:
        deadline = time.monotonic() + timeout_s
        last: str = ""
        while time.monotonic() < deadline:
            try:
                r = requests.get(f"{self.base}/api/health", timeout=3)
                if r.ok:
                    return
                last = f"{r.status_code}"
            except Exception as exc:  # noqa: BLE001 - startup race
                last = repr(exc)
            time.sleep(1.0)
        raise TimeoutError(f"UDS did not become healthy: {last}")

    # ---- simulators -------------------------------------------------------

    def list_simulators(self) -> list[dict[str, Any]]:
        r = self.session.get(f"{self.base}/api/simulators", timeout=10)
        r.raise_for_status()
        return r.json()

    def ensure_simulator(self, protocol: str, tcp: int, udp: int | None = None,
                         series: str | None = None) -> str:
        """指定プロトコル / ポートのシミュレータを起動し、ID を返す。

        compose のポート公開は静的なので、テストのたびに同一ポートで再利用する。
        起動済み (同ポート・同プロトコル) なら既存を使う。
        """
        for info in self.list_simulators():
            if info.get("protocol") == protocol and info.get("tcp") == tcp:
                return info["id"]

        body: dict[str, Any] = {"protocol": protocol, "tcp": tcp}
        if udp is not None:
            body["udp"] = udp
        if series is not None:
            body["series"] = series
        r = self.session.post(f"{self.base}/api/simulators", json=body, timeout=15)
        # 競合時は「既に起動」= 狙い通り。他は即失敗。
        if r.status_code not in (200, 201, 409):
            raise RuntimeError(f"POST /api/simulators failed: {r.status_code} {r.text}")
        for _ in range(20):
            for info in self.list_simulators():
                if info.get("protocol") == protocol and info.get("tcp") == tcp:
                    return info["id"]
            time.sleep(0.25)
        raise RuntimeError(f"simulator for {protocol}:{tcp} never appeared")

    # ---- devices ----------------------------------------------------------

    def set_word(self, sim_id: str, dev_type: str, address: int, word: int,
                 size: int = 1) -> None:
        """1〜size ワードを little-endian バイト列として書き込む。"""
        values = word if size > 1 else [word]
        if not isinstance(values, list):
            values = [values]
        assert all(0 <= v <= 0xFFFF for v in values), values
        b = bytearray()
        for v in values:
            b += v.to_bytes(2, "little")
        self._put_device(sim_id, dev_type, address, list(b), size)

    def set_bits(self, sim_id: str, dev_type: str, address: int, bit: bool) -> None:
        self._put_device(sim_id, dev_type, address, [1 if bit else 0], 1)

    def _put_device(self, sim_id: str, dev_type: str, address: int,
                    byte_values: list[int], size: int) -> None:
        r = self.session.put(
            f"{self.base}/api/devices/{sim_id}/{dev_type}/{address}",
            params={"size": size},
            json={"bytes": byte_values},
            timeout=10,
        )
        r.raise_for_status()

    def get_words(self, sim_id: str, dev_type: str, address: int, size: int = 1) -> list[int]:
        r = self.session.get(
            f"{self.base}/api/devices/{sim_id}/{dev_type}/{address}",
            params={"size": size},
            timeout=10,
        )
        r.raise_for_status()
        data = r.json()
        raw = bytes(data["bytes"])
        assert len(raw) >= 2 * size, (dev_type, address, raw)
        return [int.from_bytes(raw[2 * i : 2 * i + 2], "little") for i in range(size)]

    # ---- opcua ------------------------------------------------------------

    def get_opcua_status(self) -> dict[str, Any]:
        r = self.session.get(f"{self.base}/api/opcua", timeout=10)
        r.raise_for_status()
        return r.json()

    def put_opcua_settings(self, settings: dict[str, Any]) -> dict[str, Any]:
        r = self.session.put(f"{self.base}/api/opcua", json=settings, timeout=30)
        r.raise_for_status()
        return r.json()
