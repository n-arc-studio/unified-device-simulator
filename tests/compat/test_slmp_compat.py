"""plc-comm-slmp ↔ UDS SLMP (Keyence KV) 互換 (#151 実測 → #157 で適合)。

#157 で UDS の keyence シミュレータを本家 SLMP バイナリ通常フレーム
(3E1: sub 50 00 / 応答 D0 00、4E1: 54 00 / D4 00) へ刷新したため、
plc-comm-slmp (lock 版 5.2.0、melsec:qnu = 3E1・QL 語順) と往復する。

plc-comm-slmp 5.2.0 は melsec デバイス表のみ持つため、KV デバイスはスレーブコードで対応:
D(0xA8) ↔ DM、M(0x90) ↔ R (内部リレー)、X(0x9C)/Y(0x9D) ↔ そのまま。
UDS 実装の wire 仕様は生ゴールデンフレームで回帰防止する。
"""

from __future__ import annotations

import socket

from conftest import HOST, SLMP_PORT
import pytest
import slmp
from slmp import SlmpConnectionOptions, SlmpTarget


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


# ------------------------------------------------------------- plc-comm-slmp 往復 --


def test_plccomsslmp_dm_roundtrip(stack, slmp_sim, slmp_client):
    """DM (スレーブコード D=0xA8) の語読み書きが REST 正典と一致する (#157)。"""
    stack.set_word(slmp_sim, "DM", 100, 0x1234)
    assert slmp.read_words_single_request_sync(slmp_client, "D100", 1) == [0x1234]

    slmp.write_words_single_request_sync(slmp_client, "D101", [0xBEEF, 0xCAFE])
    assert stack.get_words(slmp_sim, "DM", 101, 2) == [0xBEEF, 0xCAFE]


def test_plccomsslmp_bit_roundtrip(stack, slmp_sim, slmp_client):
    """ビット単位アクセス (M=0x90 ↔ KV R)。指定ビットのみ変更される (#157)。"""
    stack.set_bits(slmp_sim, "R", 100, True)
    stack.set_bits(slmp_sim, "R", 101, False)
    assert slmp.read_bits_single_request_sync(slmp_client, "M100", 2) == [True, False]

    # M100 を書き、隣接 M101 (R101) が不変であることを REST 側で確認
    slmp.write_bits_single_request_sync(slmp_client, "M100", [False])
    assert slmp.read_bits_single_request_sync(slmp_client, "M100", 2) == [False, False]

    slmp.write_bits_single_request_sync(slmp_client, "M101", [True])
    assert slmp.read_bits_single_request_sync(slmp_client, "M100", 2) == [False, True]


def test_plccomsslmp_32bit(stack, slmp_sim, slmp_client):
    """32bit 語順 (LSW 先頭) が plc-comm-slmp 経由で通る (#157 受け入れ条件)。"""
    stack.set_word(slmp_sim, "DM", 400, [0x6789, 0x1234], size=2)
    assert slmp.read_words_single_request_sync(slmp_client, "D400", 2) == [0x6789, 0x1234]
    slmp.write_dwords_single_request_sync(slmp_client, "D402", [0x11223344])
    assert stack.get_words(slmp_sim, "DM", 402, 2) == [0x3344, 0x1122]


def test_plccomsslmp_io_bits(stack, slmp_sim, slmp_client):
    """物理 I/O X/Y (0x9C/0x9D) のビット往復。"""
    slmp.write_bits_single_request_sync(slmp_client, "Y10", [True])
    assert slmp.read_bits_single_request_sync(slmp_client, "Y10", 1) == [True]
    slmp.write_bits_single_request_sync(slmp_client, "X3", [True])
    assert slmp.read_bits_single_request_sync(slmp_client, "X3", 1) == [True]


# ----------------------------------------------------------- ゴールデンフレーム --


def _recv_exact(sock: socket.socket, n: int, timeout: float = 5.0) -> bytes:
    sock.settimeout(timeout)
    data = b""
    while len(data) < n:
        chunk = sock.recv(n - len(data))
        if not chunk:
            raise AssertionError(f"connection closed after {len(data)} bytes")
        data += chunk
    return data


def _slmp3e_read_request(device_code: int, number: int, count: int,
                         subcommand: int = 0x0000) -> bytes:
    """3E1 通常要求: sub 5000 + 経路5 + 長 + timer + cmd + subcmd + device(3+1) + 点数。"""
    body = (
        (0x0010).to_bytes(2, "little")
        + (0x0401).to_bytes(2, "little")
        + subcommand.to_bytes(2, "little")
        + (number & 0xFFFFFF).to_bytes(3, "little")
        + bytes([device_code])
        + count.to_bytes(2, "little")
    )
    return b"\x50\x00" + bytes([0x00, 0xFF]) + b"\xff\x03\x00" + len(body).to_bytes(2, "little") + body


def _read3e(sock: socket.socket) -> bytes:
    head = _recv_exact(sock, 9)
    assert head[:2] == b"\xd0\x00", head[:2].hex()
    return head + _recv_exact(sock, int.from_bytes(head[7:9], "little"))


def test_keyence_dm_read_golden_frame(stack, slmp_sim):
    """DM (=スレーブコード 0xA8) の 3E1 バッチ読み: D000 + err 0000 + LE 語 (#157)。"""
    stack.set_word(slmp_sim, "DM", 500, 0x2468)
    with socket.create_connection((HOST, SLMP_PORT), timeout=5) as s:
        s.sendall(_slmp3e_read_request(0xA8, 500, 1))
        resp = _read3e(s)
    assert resp[2:7] == b"\x00\xff\xff\x03\x00"  # 経路エコー
    assert int.from_bytes(resp[7:9], "little") == 4  # err(2)+data(2)
    assert int.from_bytes(resp[9:11], "little") == 0x0000
    assert resp[11:13] == b"\x68\x24"


def test_keyence_bit_access_golden_frame(stack, slmp_sim):
    """ビット単位アクセス: デバイス番号はビット番号、応答は nibble 形式 (1 バイト 2 点、
    先頭点=上位ニブル) — plc-comm-slmp unpack_bit_values 実測準拠 (#157)。"""
    stack.set_bits(slmp_sim, "R", 128, True)   # 先頭点 → 0 バイト目上位ニブル
    stack.set_bits(slmp_sim, "R", 129, False)  # 第2点 → 0 バイト目下位ニブル
    stack.set_bits(slmp_sim, "R", 130, False)  # 第3点 → 1 バイト目上位ニブル
    stack.set_bits(slmp_sim, "R", 131, True)   # 第4点 → 1 バイト目下位ニブル
    with socket.create_connection((HOST, SLMP_PORT), timeout=5) as s:
        s.sendall(_slmp3e_read_request(0x90, 128, 4, subcommand=0x0001))
        resp = _read3e(s)
    assert int.from_bytes(resp[9:11], "little") == 0x0000
    assert resp[11] == 0x10  # 128:1<<4, 129:0
    assert resp[12] == 0x01  # 130:0, 131:1


def test_keyence_4e1_golden_frame(stack, slmp_sim):
    """4E1 (5400/D400) 要求も受理し、serial をエコーして同じ形で応答する (#157)。"""
    stack.set_word(slmp_sim, "DM", 600, 0x55AA)
    body = (
        (0x0010).to_bytes(2, "little")
        + (0x0401).to_bytes(2, "little")
        + (0x0000).to_bytes(2, "little")
        + (600).to_bytes(3, "little") + b"\xa8" + (1).to_bytes(2, "little")
    )
    frame = (
        b"\x54\x00" + b"\x78\x56" + b"\x00\x00"
        + bytes([0x00, 0xFF]) + b"\xff\x03\x00"
        + len(body).to_bytes(2, "little") + body
    )
    with socket.create_connection((HOST, SLMP_PORT), timeout=5) as s:
        s.sendall(frame)
        head = _recv_exact(s, 13)
        assert head[:2] == b"\xd4\x00"
        assert head[2:4] == b"\x78\x56"  # serial エコー
        assert head[4:6] == b"\x00\x00"  # 予約
        resp = head + _recv_exact(s, int.from_bytes(head[11:13], "little"))
    assert int.from_bytes(resp[13:15], "little") == 0x0000
    assert resp[15:17] == b"\xaa\x55"


def test_keyence_unknown_device_error(stack, slmp_sim):
    """未サポートデバイスコードは SLMP エンドコード 0xC058 を返す (#157)。"""
    with socket.create_connection((HOST, SLMP_PORT), timeout=5) as s:
        s.sendall(_slmp3e_read_request(0xEE, 0, 1))
        resp = _read3e(s)
    assert int.from_bytes(resp[9:11], "little") == 0xC058


def test_keyence_legacy_mc_dialect_rejected(stack, slmp_sim):
    """旧 MC 互換モード (ASCII "5000" + 11B ヘッダ) は 0xC050 で拒否 (#157 廃止確認)。"""
    body = (
        (0x0401).to_bytes(2, "little")
        + (0x0000).to_bytes(2, "little")
        + (100).to_bytes(3, "little") + b"\xa8" + (1).to_bytes(2, "little")
    )
    legacy = b"5000" + bytes([0x00, 0xFF]) + b"\xff\x03\x00" + len(body).to_bytes(2, "little") + body
    with socket.create_connection((HOST, SLMP_PORT), timeout=5) as s:
        s.sendall(legacy)
        resp = _read3e(s)
    assert int.from_bytes(resp[9:11], "little") == 0xC050
