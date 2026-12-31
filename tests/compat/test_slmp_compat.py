"""plc-comm-slmp ↔ UDS SLMP (Keyence KV) 互換 (#151)。

実測判定: UDS の keyence シミュレータは KV の MC 互換モードではなく
**シリアル MC 方言** (サブヘッダ ASCII "5000" / 応答 "D000"、Mitsubishi と同型)。
plc-comm-slmp が話す本家 SLMP (サブヘッダ 02 00、データ長・アドレス形式が異なる)
とはフレームが一致せず、接続後に読み取りがタイムアウトする。
→ strict xfail。UDS 実装の wire 仕様は生ゴールデンフレームで回帰防止する。
"""

from __future__ import annotations

import socket

from conftest import HOST, SLMP_PORT
import pytest
import slmp
from slmp import SlmpConnectionOptions, SlmpTarget

SLMP_INCOMPATIBLE = pytest.mark.xfail(
    strict=True,
    reason=(
        "UDS の keyence はサブヘッダ 5000/D000 の MC 方言。"
        "本家 SLMP を話す plc-comm-slmp とは不適合。詳細は docs/compat-matrix.md"
    ),
)


@pytest.fixture()
def slmp_client():
    options = SlmpConnectionOptions(
        host=HOST,
        plc_profile="melsec:qnu",
        port=SLMP_PORT,
        transport="tcp",
        default_target=SlmpTarget(network=0, station=0xFF, module_io=0x03FF, multidrop=0),
        timeout=3.0,
    )
    client = slmp.open_and_connect_sync(options)
    yield client
    client.close()


@SLMP_INCOMPATIBLE
def test_plccomsslmp_dm_roundtrip(stack, slmp_sim, slmp_client):
    stack.set_word(slmp_sim, "DM", 100, 0x1234)
    assert slmp.read_words_single_request_sync(slmp_client, "DM100", 1) == [0x1234]


@SLMP_INCOMPATIBLE
def test_plccomsslmp_32bit(stack, slmp_sim, slmp_client):
    stack.set_word(slmp_sim, "DM", 400, [0x6789, 0x1234], size=2)
    assert slmp.read_words_single_request_sync(slmp_client, "DM400", 2) == [0x6789, 0x1234]


# ------------------------------------------- ゴールデンフレーム (UDS 方言) --


def _recv_exact(sock: socket.socket, n: int, timeout: float = 5.0) -> bytes:
    sock.settimeout(timeout)
    data = b""
    while len(data) < n:
        chunk = sock.recv(n - len(data))
        if not chunk:
            raise AssertionError(f"connection closed after {len(data)} bytes")
        data += chunk
    return data


def _mc_read_request(device_code: int, addr: int, count: int) -> bytes:
    body = (
        (0x0401).to_bytes(2, "little")
        + (0x0000).to_bytes(2, "little")
        + (addr & 0xFFFFFF).to_bytes(3, "little")
        + bytes([device_code])
        + count.to_bytes(2, "little")
    )
    return b"5000" + bytes([0x00, 0xFF]) + b"\xff\x03\x00" + len(body).to_bytes(2, "little") + body


def test_keyence_dm_read_golden_frame(stack, slmp_sim):
    """DM (=コード 0xA8) のバッチ読み: D000 + err 0000 + LE 語。"""
    stack.set_word(slmp_sim, "DM", 500, 0x2468)
    with socket.create_connection((HOST, SLMP_PORT), timeout=5) as s:
        s.sendall(_mc_read_request(0xA8, 500, 1))
        head = _recv_exact(s, 11)
        assert head[:4] == b"D000"
        resp = head + _recv_exact(s, int.from_bytes(head[9:11], "little"))
    assert int.from_bytes(resp[11:13], "little") == 0x0000
    assert resp[13:15] == b"\x68\x24"
