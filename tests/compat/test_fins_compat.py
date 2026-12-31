"""fins (PyPI: Omron FINS Driver in Python) ↔ UDS オムロン FINS 互換 (#151)。

実測判定 (#151 の成果そのもの):
- FINS **UDP** は標準準拠: 10 バイト FINS ヘッダの標準フレームで往復できる。
  → 生フレームで回帰防止する (購読対象の DM / W、32bit 語順 #85、未設定=0)。
- FINS **TCP** は UDS 固有ダイアレクト (コマンドが TCP フレームオフセット 26、
  ノードアドレスは握手 16 バイト目) で、PyPI の `fins` が話す標準レイアウトと
  不適合。ハンドシェイク応答の 4 バイトノード解釈でも OverflowError。
  → fins クライアント経由ケースは strict xfail (直れば XPASS で合図)。
"""

from __future__ import annotations

import socket

from conftest import FINS_PORT, HOST
import pytest

FINS_LIB_INCOMPATIBLE = pytest.mark.xfail(
    strict=True,
    reason=(
        "UDS の FINS/TCP は独自レイアウト (コマンド @26 バイト目)。"
        "PyPI fins が話す標準 FINS/TCP と不適合。詳細は docs/compat-matrix.md"
    ),
)


@FINS_LIB_INCOMPATIBLE
def test_fins_lib_tcp_read(stack, fins_sim):
    from fins.tcp import TCPFinsConnection

    c = TCPFinsConnection()
    c.connect(HOST, FINS_PORT)
    stack.set_word(fins_sim, "DM", 100, 0x1234)
    assert c.read("d", 100, "w", 1) == [0x1234]


@FINS_LIB_INCOMPATIBLE
def test_fins_lib_udp_read(stack, fins_sim):
    from fins.udp import UDPFinsConnection

    u = UDPFinsConnection()
    u.connect(HOST, FINS_PORT, bind_port=20200)
    stack.set_word(fins_sim, "DM", 100, 0x1234)
    assert u.read("d", 100, "w", 1) == [0x1234]


# -------------------------------------------------- 標準 FINS/UDP 生フレーム --

DM, W = 0x82, 0x31


def _udp_read(addr: int, area: int = DM, count: int = 1, bind: int = 20210) -> list[int]:
    """標準 FINS/UDP メモリエリア読み (応答データ = big-endian 語列)。

    UDS (と標準 FINS) のアドレス部は 2 バイトアドレス + 1 バイトビット位置。
    """
    frame = (bytes([0x80, 0x00, 0x02, 0x00, 0x01, 0x00, 0x00, 0x01, 0x00, 0x02])
             + b"\x01\x01" + bytes([area]) + addr.to_bytes(2, "big") + b"\x00"
             + count.to_bytes(2, "big"))
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    s.bind(("127.0.0.1", bind))
    s.settimeout(5)
    try:
        s.sendto(frame, (HOST, FINS_PORT))
        data, _ = s.recvfrom(512)
    finally:
        s.close()
    assert len(data) >= 12, f"応答が短すぎる: {data.hex()}"
    assert data[0] == 0xC0, "応答 ICF が不正"
    mrc, src = data[10], data[11]
    assert (mrc, src) == (0x00, 0x00), f"FINS エンドコード 0x{mrc:02X}{src:02X}"
    body = data[12:]
    assert len(body) == 2 * count
    return [int.from_bytes(body[2 * i : 2 * i + 2], "big") for i in range(count)]


def _udp_write(addr: int, words: list[int], area: int = DM, bind: int = 20211) -> None:
    body = b"".join(w.to_bytes(2, "big") for w in words)
    frame = (bytes([0x80, 0x00, 0x02, 0x00, 0x01, 0x00, 0x00, 0x01, 0x00, 0x02])
             + b"\x01\x02" + bytes([area]) + addr.to_bytes(2, "big") + b"\x00"
             + len(words).to_bytes(2, "big") + body)
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    s.bind(("127.0.0.1", bind))
    s.settimeout(5)
    try:
        s.sendto(frame, (HOST, FINS_PORT))
        data, _ = s.recvfrom(512)
    finally:
        s.close()
    assert (data[10], data[11]) == (0x00, 0x00), f"書込拒否 0x{data[10]:02X}{data[11]:02X}"


def test_fins_udp_dm_roundtrip(stack, fins_sim):
    stack.set_word(fins_sim, "DM", 300, 0x1234)
    assert _udp_read(300) == [0x1234]
    _udp_write(301, [0xBEEF])
    assert stack.get_words(fins_sim, "DM", 301) == [0xBEEF]


def test_fins_udp_32bit_word_order(stack, fins_sim):
    """#85 回帰防止: ワイヤは語単位 big-endian、語順 (低位語=低アドレス) は不変。"""
    stack.set_word(fins_sim, "DM", 400, [0x6789, 0x1234], size=2)
    assert _udp_read(400, count=2) == [0x6789, 0x1234]


def test_fins_udp_unset_word_reads_as_zero(fins_sim):
    assert _udp_read(5000, count=2) == [0, 0]
