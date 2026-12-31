"""pymcprotocol ↔ UDS 三菱 MC 互換 (#151, #155)。

#155 で UDS の MC/TCP を Ethernet 3E 標準準拠に刷新した:
- バイナリ: サブヘッダ `D0 00`/応答 `D0 01`・ヘッダ 9 バイト (標準形) を正典とし、
  pymcprotocol 0.3.0 が実際に送るシリアル 3E バイナリ形 (サブヘッダ `50 00`・
  timer@9・cmd@11) も受理する。応答は常に標準形 (pymcprotocol は応答サブヘッダを
  検査しない)。
- ASCII: `D000`/`D001` の Ethernet 3E ASCII を正典とし、pymcprotocol の
  シリアル 3E ASCII (`5000` + timer + "D*"-形式英字デバイスコード) も受理する。
旧「ASCII "5000" + 11 バイトヘッダ」方言は廃止済み (unknown サブヘッダは 0xC050)。
→ 往復を正式テストとして回帰防止する (xfail なし)。
"""

from __future__ import annotations

import socket

from conftest import HOST, MELSEC_ASCII_PORT, MELSEC_PORT
import pytest
from pymcprotocol import Type3E


def _client(**kwargs) -> Type3E:
    client = Type3E("Q")
    if kwargs:
        client.setaccessopt(**kwargs)
    return client


def test_pymcprotocol_d_word_roundtrip(stack, melsec_sim):
    client = _client()
    client.connect(HOST, MELSEC_PORT)
    try:
        stack.set_word(melsec_sim, "D", 100, 0x1234)
        assert client.batchread_wordunits("D100", 1) == [0x1234]
        # pymcprotocol 0.3.0 は書込値を signed short で範囲チェックするため 0x8000 未満を使用
        client.batchwrite_wordunits("D101", [0x7EEF])
        assert stack.get_words(melsec_sim, "D", 101) == [0x7EEF]
    finally:
        client.close()


def test_pymcprotocol_m_bit_roundtrip(stack, melsec_sim):
    client = _client()
    client.connect(HOST, MELSEC_PORT)
    try:
        stack.set_bits(melsec_sim, "M", 500, True)
        assert client.batchread_bitunits("M500", 1) == [1]
        client.batchwrite_bitunits("M501", [1])
        # REST 正典はビットデバイスも 0/1 バイトで保持
        assert stack.get_words(melsec_sim, "M", 501, size=1)[0] & 0x00FF == 1
    finally:
        client.close()


def test_pymcprotocol_32bit_word_order(stack, melsec_sim):
    """#85 回帰防止: 32bit 値は 下位語→上位語 の語順で往復する。"""
    client = _client()
    client.connect(HOST, MELSEC_PORT)
    try:
        client.batchwrite_wordunits("D600", [0x6789, 0x1234])
        assert stack.get_words(melsec_sim, "D", 600, size=2) == [0x6789, 0x1234]
        assert client.batchread_wordunits("D600", 2) == [0x6789, 0x1234]
    finally:
        client.close()


def test_pymcprotocol_ascii_mode(stack, melsec_ascii_sim):
    """Ethernet 3E ASCII 型 (バイナリ 3E の 16 進 ASCII 化) の往復 (#155)。"""
    client = _client(commtype="ascii")
    client.connect(HOST, MELSEC_ASCII_PORT)
    try:
        stack.set_word(melsec_ascii_sim, "D", 300, 0x1111)
        assert client.batchread_wordunits("D300", 1) == [0x1111]
        client.batchwrite_wordunits("D301", [0x2222])
        assert stack.get_words(melsec_ascii_sim, "D", 301) == [0x2222]
    finally:
        client.close()


# --------------------------------- ゴールデンフレーム (Ethernet 3E バイナリ) --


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
    """Ethernet 3E 要求: D0 00 + 固定6 + データ長 + cmd/subcmd/series/count/code/addr3。"""
    body = (
        command.to_bytes(2, "little")
        + (0x0000).to_bytes(2, "little")            # サブコマンド (ワード)
        + (0x0000).to_bytes(2, "little")            # ブロック順 number
        + count.to_bytes(2, "little")
        + bytes([device_code])
        + (addr & 0xFFFFFF).to_bytes(3, "little")
    )
    return b"\xd0\x00" + bytes([0x00, 0xFF]) + b"\xff\x03\x00" + len(body).to_bytes(2, "little") + body


def _mc_response(sock: socket.socket) -> bytes:
    head = _recv_exact(sock, 9)
    assert head[:2] == b"\xd0\x01", f"応答サブヘッダ異常: {head[:2].hex()}"
    return head + _recv_exact(sock, int.from_bytes(head[7:9], "little"))


def test_mc_ethernet3e_read_golden_frame(stack, melsec_sim):
    """D100=0x1234 のバッチ読み: 応答はサブヘッダ D0 01 + エコー + 終了コード 0000 + LE 語。"""
    stack.set_word(melsec_sim, "D", 100, 0x1234)
    with socket.create_connection((HOST, MELSEC_PORT), timeout=5) as s:
        s.sendall(_mc_read_request(0xA8, 100, 1))
        resp = _mc_response(s)
    # 要求ヘッダのエコーバック (net 00 / station FF / IO FF03 / CPU 00)
    assert resp[2:7] == b"\x00\xff\xff\x03\x00"
    assert int.from_bytes(resp[9:11], "little") == 0x0000
    assert resp[11:13] == b"\x34\x12"


def test_mc_unsupported_device_nak(stack, melsec_sim):
    """未サポートデバイスコード 0x01 → 0xC058 (指定デバイスなし)。"""
    with socket.create_connection((HOST, MELSEC_PORT), timeout=5) as s:
        s.sendall(_mc_read_request(0x01, 0, 1))
        resp = _mc_response(s)
    assert int.from_bytes(resp[9:11], "little") == 0xC058


def test_mc_command_error_nak(stack, melsec_sim):
    """未知コマンド (0x2401) → 0xC05C (コマンド異常)。"""
    with socket.create_connection((HOST, MELSEC_PORT), timeout=5) as s:
        s.sendall(_mc_read_request(0xA8, 100, 1, command=0x2401))
        resp = _mc_response(s)
    assert int.from_bytes(resp[9:11], "little") == 0xC05C


def test_mc_unknown_subheader_rejected(stack, melsec_sim):
    """既知サブヘッダ (D0 00 / 50 00) 以外 → 0xC050 (フレーム異常) (#155)。"""
    body = (
        (0x0401).to_bytes(2, "little") + (0x0000).to_bytes(2, "little")
        + (0x0000).to_bytes(2, "little")  # series (長さ合わせ)
        + (100 & 0xFFFFFF).to_bytes(3, "little") + b"\xa8" + (1).to_bytes(2, "little")
    )
    req = b"\x12\x34" + bytes([0x00, 0xFF]) + b"\xff\x03\x00" + len(body).to_bytes(2, "little") + body
    with socket.create_connection((HOST, MELSEC_PORT), timeout=5) as s:
        s.sendall(req)
        head = _recv_exact(s, 9)
        assert head[:2] == b"\xd0\x01"
        resp = head + _recv_exact(s, int.from_bytes(head[7:9], "little"))
    assert int.from_bytes(resp[9:11], "little") == 0xC050


def test_mc_32bit_word_order_on_wire(stack, melsec_sim):
    """#85 回帰防止: 2 語の応答は語順そのままで返ること (低位語=先頭語)。"""
    stack.set_word(melsec_sim, "D", 400, [0x6789, 0x1234], size=2)
    with socket.create_connection((HOST, MELSEC_PORT), timeout=5) as s:
        s.sendall(_mc_read_request(0xA8, 400, 2))
        resp = _mc_response(s)
    assert int.from_bytes(resp[9:11], "little") == 0x0000
    assert resp[11:15] == b"\x89\x67\x34\x12"


# ----------------------------------- ゴールデンフレーム (Ethernet 3E ASCII) --


def _mc_ascii_read_request(device_code: int, addr: int, count: int) -> bytes:
    """Ethernet 3E ASCII 要求: 'D000' + 16 進 ASCII (数値は LE バイト順)。"""
    command = (
        "0401" + "0000" + "0000"
        + f"{count:04X}"
        + f"{device_code:02X}"
        + f"{addr & 0xFF:02X}{(addr >> 8) & 0xFF:02X}{(addr >> 16) & 0xFF:02X}"
    )
    head = "D000" + "00" + "FF" + "FF03" + "00" + f"{len(command):04X}"
    return (head + command).encode("ascii")


def _mc_ascii_response(sock: socket.socket) -> bytes:
    head = _recv_exact(sock, 18)
    assert head[:4] == b"D001", f"応答サブヘッダ異常: {head[:4]!r}"
    return head + _recv_exact(sock, int(head[14:18], 16))


def test_mc_ascii3e_read_golden_frame(stack, melsec_ascii_sim):
    """ASCII シミュレータ (14998): D300=0x1111 が Ethernet 3E ASCII で往復する。"""
    stack.set_word(melsec_ascii_sim, "D", 300, 0x1111)
    with socket.create_connection((HOST, MELSEC_ASCII_PORT), timeout=5) as s:
        s.sendall(_mc_ascii_read_request(0xA8, 300, 1))
        resp = _mc_ascii_response(s)
    assert resp[4:14] == b"00FFFF0300"
    err = int(resp[18:22].decode("ascii"), 16)
    assert err == 0x0000
    assert resp[22:26] == b"1111"
