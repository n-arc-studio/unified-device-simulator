"""pymcprotocol ↔ UDS 三菱 MC 互換 (#151)。

実測による判定: UDS の mitsubishi シミュレータは TCP 上で **シリアル 3E 系**
(サブヘッダ ASCII "5000"/応答 "D000"、ヘッダ 11 バイト) を話す (MitsubishiMCProtocol.cs の
独自方言)。pymcprotocol が話す Ethernet 3E (サブヘッダ D0 00、ヘッダ 9 バイト) とは
フレーム構造が一致せず、応答は 0xC059/0xC050 で弾かれる。
→ 互換テストの使命はこれを検出し続けること。シミュレータ側を Ethernet 3E に
修正できるまで pymcprotocol 系は strict xfail (修正されれば XPASS として合図する)。
生のゴールデンフレームで UDS 実装の wire 仕様を回帰防止する。
"""

from __future__ import annotations

import socket

from conftest import HOST, MELSEC_PORT
import pytest
from pymcprotocol import Type3E

MC_INCOMPATIBLE = pytest.mark.xfail(
    strict=True,
    reason=(
        "UDS の MC/TCP はシリアル 3E 方言 (サブヘッダ 5000/D000)。"
        "Ethernet 3E を話す pymcprotocol とは不適合。詳細は docs/compat-matrix.md"
    ),
)


@MC_INCOMPATIBLE
def test_pymcprotocol_d_word_roundtrip(stack, melsec_sim):
    client = Type3E("Q")
    client.connect(HOST, MELSEC_PORT)
    try:
        stack.set_word(melsec_sim, "D", 100, 0x1234)
        assert client.batchread_wordunits("D100", 1) == [0x1234]
    finally:
        client.close()


@MC_INCOMPATIBLE
def test_pymcprotocol_ascii_mode(stack, melsec_sim):
    client = Type3E("Q")
    client.setaccessopt(commtype="ascii")
    client.connect(HOST, MELSEC_PORT)
    try:
        stack.set_word(melsec_sim, "D", 300, 0x1111)
        assert client.batchread_wordunits("D300", 1) == [0x1111]
    finally:
        client.close()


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


def _mc_read_request(device_code: int, addr: int, count: int, command: int = 0x0401) -> bytes:
    """UDS 実装の要求フレーム: サブヘッダ "5000" + 固定6 + データ長 + cmd/subcmd/addr/code/count。"""
    body = (
        command.to_bytes(2, "little")
        + (0x0000).to_bytes(2, "little")            # サブコマンド (ワード)
        + (addr & 0xFFFFFF).to_bytes(3, "little")
        + bytes([device_code])
        + count.to_bytes(2, "little")
    )
    return b"5000" + bytes([0x00, 0xFF]) + b"\xff\x03\x00" + len(body).to_bytes(2, "little") + body


def _mc_response(sock: socket.socket) -> bytes:
    head = _recv_exact(sock, 11)
    assert head[:4] == b"D000", f"応答サブヘッダ異常: {head[:4]!r}"
    return head + _recv_exact(sock, int.from_bytes(head[9:11], "little"))


def test_mc_serial3e_read_golden_frame(stack, melsec_sim):
    """D100=0x1234 のバッチ読み: 応答はサブヘッダ D000 + エラーコード 0000 + LE 語。"""
    stack.set_word(melsec_sim, "D", 100, 0x1234)
    with socket.create_connection((HOST, MELSEC_PORT), timeout=5) as s:
        s.sendall(_mc_read_request(0xA8, 100, 1))
        resp = _mc_response(s)
    assert int.from_bytes(resp[11:13], "little") == 0x0000
    assert resp[13:15] == b"\x34\x12"


def test_mc_unsupported_device_nak(stack, melsec_sim):
    """未サポートデバイスコード 0x01 → 0xC058 (指定デバイスなし)。"""
    with socket.create_connection((HOST, MELSEC_PORT), timeout=5) as s:
        s.sendall(_mc_read_request(0x01, 0, 1))
        resp = _mc_response(s)
    assert int.from_bytes(resp[11:13], "little") == 0xC058


def test_mc_command_error_nak(stack, melsec_sim):
    """未知コマンド (0x2401) → 0xC05C (コマンド異常)。"""
    with socket.create_connection((HOST, MELSEC_PORT), timeout=5) as s:
        s.sendall(_mc_read_request(0xA8, 100, 1, command=0x2401))
        resp = _mc_response(s)
    assert int.from_bytes(resp[11:13], "little") == 0xC05C


def test_mc_32bit_word_order_on_wire(stack, melsec_sim):
    """#85 回帰防止: 2 語の応答は語順そのままで返ること (低位語=先頭語)。"""
    stack.set_word(melsec_sim, "D", 400, [0x6789, 0x1234], size=2)
    with socket.create_connection((HOST, MELSEC_PORT), timeout=5) as s:
        s.sendall(_mc_read_request(0xA8, 400, 2))
        resp = _mc_response(s)
    assert int.from_bytes(resp[11:13], "little") == 0x0000
    assert resp[13:17] == b"\x89\x67\x34\x12"
