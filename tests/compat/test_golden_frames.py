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
    """FINS/TCP ノードアドレス自動獲得ハンドシェイクの応答形状 (#156)。

    要求 (20 バイト): FINS(4) + 領域長=12(4, BE) + Command=0(4) + Error=0(4)
                      + ClientNode(4, BE)。
    応答 (24 バイト): FINS(4) + 領域長=0x10(4, BE) + Command=1(4) + Error=0(4)
                      + ClientNode(4, BE) + ServerNode(4, BE)。
    ノードの 4 バイト BE 化が #151 の方言 (ClientNode(1)+ServerNode(1)+Reserved(2)+MaxFrame(4))
    との breaking 差分。PyPI fins 1.0.5 がこの形状を要求する。
    """
    with _tcp(FINS_PORT) as s:
        s.sendall(b"FINS" + (0x0C).to_bytes(4, "big") + b"\x00" * 12)
        resp = _recv_exact(s, 24)
    assert resp[:4] == b"FINS"
    assert int.from_bytes(resp[4:8], "big") == 0x10
    assert resp[8:12] == b"\x00\x00\x00\x01"   # コマンド (接続応答)
    assert resp[12:16] == b"\x00\x00\x00\x00"  # エラー 0
    assert resp[16:20] == b"\x00\x00\x00\x00"  # クライアントノード (要求を 4 バイト BE で返す)
    assert resp[20:23] == b"\x00\x00\x00"      # サーバノード (4 バイト BE)
    assert resp[23] >= 0x01                    # 0x01 から採番


def test_fins_tcp_memory_area_read_golden_frame(stack, fins_sim):
    """FINS/TCP データフレームの応答形状 (#156)。

    要求: FINS(4) + 領域長=26(4, BE) + Command=2(4) + Error=0(4) + FINS フレーム 18 バイト。
    応答: FINS(4) + 領域長=22(4, BE) + Command=2(4) + Error=0(4) + FINS 応答フレーム 14 バイト。
    FINS フレームは TCP ヘッダ 16 の直後 (応答データはオフセット 28)、UDP とバイト一致。
    データフレームの前にノード獲得ハンドシェイクが必須 (20 要求 → 24 応答)。
    """
    stack.set_word(fins_sim, "DM", 100, 0x1234)
    fins_frame = (bytes([0x80, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x02])
                  + b"\x01\x01\x82" + (100).to_bytes(2, "big") + b"\x00"
                  + (1).to_bytes(2, "big"))
    assert len(fins_frame) == 18
    with _tcp(FINS_PORT) as s:
        s.sendall(b"FINS" + (0x0C).to_bytes(4, "big") + b"\x00" * 12)  # ハンドシェイク
        handshake = _recv_exact(s, 24)
        assert handshake[:4] == b"FINS" and handshake[12:16] == b"\x00\x00\x00\x00"
        s.sendall(b"FINS" + (8 + len(fins_frame)).to_bytes(4, "big")
                  + b"\x00\x00\x00\x02" + b"\x00\x00\x00\x00" + fins_frame)
        resp = _recv_exact(s, 30)  # 16 + 12 + 2
    assert resp[:4] == b"FINS"
    assert int.from_bytes(resp[4:8], "big") == 22  # Command(4)+Error(4)+FINS応答(14)
    assert resp[8:12] == b"\x00\x00\x00\x02"       # コマンド (FINS フレーム送受信)
    assert resp[12:16] == b"\x00\x00\x00\x00"      # エラー 0
    assert resp[16] == 0xC0                        # FINS 応答はオフセット 16
    assert resp[26:28] == b"\x00\x00"              # MRC/SRC
    assert resp[28:30] == b"\x12\x34"              # データはオフセット 28 (UDP の 12 + 16)
