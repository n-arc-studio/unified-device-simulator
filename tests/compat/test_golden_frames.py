"""ゴールデンフレーム検査 (#151)。

Wireshark 目視確認の自動化代替: raw socket で仕様バイト列を送り、応答フレームの
固定オフセット / 長さ / エラーコードを仕様値でアサートする。MC 系統は
 test_melsec_compat.py (Ethernet 3E 準拠、#155) に置いた。
"""

from __future__ import annotations

import socket

from conftest import FINS_PORT, HOST, MODBUS_PORT


def _recv_exact(sock: socket.socket, n: int, timeout: float = 5.0) -> bytes:
    sock.settimeout(timeout)
    data = b""
    while len(data) < n:
        chunk = sock.recv(n - len(data))
        if not chunk:
            raise AssertionError(f"connection closed after {len(data)} bytes")
        data += chunk
    return data


def _tcp(port: int) -> socket.socket:
    return socket.create_connection((HOST, port), timeout=5)


# ---------------------------------------------------------------- Modbus --


def _modbus_read_holding(tx: int, addr: int, qty: int, unit: int = 1) -> bytes:
    return (
        tx.to_bytes(2, "big")
        + b"\x00\x00"          # protocol id
        + (qty * 2 + 2).to_bytes(2, "big")  # length = unit + fc + addr + qty
        + bytes([unit])
        + b"\x03"
        + addr.to_bytes(2, "big")
        + qty.to_bytes(2, "big")
    )


def test_modbus_read_holding_golden_frame(stack, modbus_sim):
    stack.set_word(modbus_sim, "4X", 100, [0x1234, 0x5678], size=2)
    with _tcp(MODBUS_PORT) as s:
        s.sendall(_modbus_read_holding(0x0001, 100, 2))
        resp = _recv_exact(s, 13)
    # MBAP: txId | proto 0000 | len=0007 (unit+fc+bc+4) | unit | fc | bytecount=4
    assert resp[:8] == b"\x00\x01\x00\x00\x00\x07\x01\x03"
    assert resp[8] == 4
    # ワイヤは register 単位 big-endian
    assert resp[9:13] == b"\x12\x34\x56\x78"


def test_modbus_exception_unsupported_function(modbus_sim):
    """未サポート関数コード → fc|0x80 + 例外コード 0x01 (Illegal Function)。"""
    with _tcp(MODBUS_PORT) as s:
        req = b"\x00\x02\x00\x00\x00\x02\x01\x17"  # FC 0x17 (未サポート)
        s.sendall(req)
        resp = _recv_exact(s, 9)
    assert resp[0:2] == b"\x00\x02"
    assert resp[4:6] == b"\x00\x03"
    assert resp[6] == 0x01          # unit
    assert resp[7] == 0x17 | 0x80   # 例外関数
    assert resp[8] == 0x01          # Illegal Function


# ---------------------------------------------------------------- FINS --


def test_fins_tcp_node_handshake_golden_frame(fins_sim):
    """FINS/TCP ノードアドレス自動獲得ハンドシェイクの応答形状。

    応答: FINS(4) + Length=0x10(4) + Command=0x00000001(4) + Error=0(4)
          + ClientNode(1) + ServerNode(1) + Reserved(2) + MaxFrame(4) = 24 バイト。
    """
    with _tcp(FINS_PORT) as s:
        s.sendall(b"FINS" + (0x10).to_bytes(4, "big")
                  + b"\x00\x00\x00\x00" + b"\x00\x00\x00\x00"
                  + b"\x00" + b"\x00" * 5)
        resp = _recv_exact(s, 24)
    assert resp[:4] == b"FINS"
    assert int.from_bytes(resp[4:8], "big") == 0x10
    assert resp[8:12] == b"\x00\x00\x00\x01"  # コマンド (接続応答)
    assert resp[12:16] == b"\x00\x00\x00\x00"  # エラー 0
    assert resp[16] == 0x00                     # クライアントノード (要求を返す)
    assert resp[17] >= 0x01                     # サーバノード (0x01 から採番)
    assert resp[20:24] == b"\x00\x00\x0a\x00"   # 最大 FINS フレーム 2560
