"""fins (PyPI: Omron FINS Driver in Python) ↔ UDS オムロン FINS 互換 (#151, #156)。

実測判定 (#156 時点で更新):
- FINS **TCP** は標準レイアウト (#156): 「FINS(4)+領域長(4,BE)+コマンド(4,BE)+エラー(4,BE)」の
  TCP ヘッダ 16 バイトの後ろに UDP と同一の FINS フレームが続く。PyPI `fins` (fins==1.0.5)
  の `TCPFinsConnection` でハンドシェイク → メモリアクセス往復が成立する。
- ただし `fins` 1.0.5 の `FinsResponseFrame` パーサは応答フレームにコマンドコードのエコーが
  ある前提 (データ開始が 2 バイト後ろへずれる) のバグがあり、`read()/write()` のハイレベル
  API は標準応答を正しく解釈できない。したがって TCP の検証はフレームレベル
  (`memory_area_read/write` の返り値を標準オフセットで検査) でおこなう。
- 同バグは UDP のハイレベル API にも影響する (#156 のスコープ外 = ライブラリ側バグ) ため、
  UDP を `fins` 経由で読むケースは strict xfail のまま (直れば XPASS で合図)。
- FINS **UDP** は生フレームで回帰防止を継続 (購読対象の DM / W、32bit 語順 #85、未設定=0)。
"""

from __future__ import annotations

import socket

from conftest import FINS_PORT, HOST
import pytest

FINS_LIB_UDP_BUG = pytest.mark.xfail(
    strict=True,
    reason=(
        "fins 1.0.5 の FinsResponseFrame が応答にコマンドコードのエコーを想定し、"
        "データ開始が 2 バイト後ろへずれる (ライブラリ側バグ、#156 スコープ外)。"
        "TCP は #156 でフレームレベルに昇格済み。詳細は docs/compat-matrix.md"
    ),
)


def _tcp_conn():
    """標準 FINS/TCP ハンドシェイク済みの fins クライアント (#156)。"""
    from fins.tcp import TCPFinsConnection

    c = TCPFinsConnection()
    c.connect(HOST, FINS_PORT)
    return c


def _assert_response_frame(resp: bytes) -> None:
    """標準 FINS 応答フレーム: ICF@0 ... SID@9, MRC@10, SRC@11, データ@12。"""
    assert resp[0] == 0xC0, f"応答 ICF が不正: {resp[:4].hex()}"
    assert resp[10:12] == b"\x00\x00", f"FINS エンドコード 0x{resp[10]:02X}{resp[11]:02X}"


def test_fins_tcp_lib_handshake_assigns_nodes(fins_sim):
    """#156 受け入れ条件: `fins` の TCP ハンドシェイクが成立する。

    サーバノードが 4 バイト big-endian で返り、1 バイト範囲のノードアドレスとして
    解釈できること (旧レイアウトでは 24 バイト目の MaxFrame をノードと誤読し
    fins_common.py:268 で OverflowError になっていた)。
    """
    c = _tcp_conn()
    try:
        assert 0 < c.dest_node_add <= 0xFF, f"サーバノードが範囲外: {c.dest_node_add}"
    finally:
        c.fins_socket.close()


def test_fins_tcp_lib_dm_read_write_roundtrip(stack, fins_sim):
    """#156 受け入れ条件: fins 経由の TCP で DM read/write が往復する (フレームレベル検証)。"""
    c = _tcp_conn()
    try:
        stack.set_word(fins_sim, "DM", 100, 0x1234)
        resp = c.memory_area_read(b"\x82", (100).to_bytes(2, "big") + b"\x00", 1)
        _assert_response_frame(resp)
        assert resp[12:14] == b"\x12\x34", f"読み取り語が不正: {resp[12:].hex()}"

        resp = c.memory_area_write(b"\x82", (101).to_bytes(2, "big") + b"\x00", b"\xbe\xef", 1)
        _assert_response_frame(resp)
        assert stack.get_words(fins_sim, "DM", 101) == [0xBEEF]
    finally:
        c.fins_socket.close()


def test_fins_tcp_lib_w_area_read_write_roundtrip(stack, fins_sim):
    """#156 受け入れ条件: W (内部補助リレー / WORK_WORD 0xB1) も TCP で往復する。"""
    c = _tcp_conn()
    try:
        resp = c.memory_area_write(b"\xB1", (10).to_bytes(2, "big") + b"\x00", b"\x12\x34", 1)
        _assert_response_frame(resp)

        resp = c.memory_area_read(b"\xB1", (10).to_bytes(2, "big") + b"\x00", 1)
        _assert_response_frame(resp)
        assert resp[12:14] == b"\x12\x34"
    finally:
        c.fins_socket.close()


def test_fins_tcp_lib_32bit_word_order(stack, fins_sim):
    """#85 回帰防止: TCP でも語内 big-endian・語順 (低位語=低アドレス) が維持される。"""
    c = _tcp_conn()
    try:
        stack.set_word(fins_sim, "DM", 400, [0x6789, 0x1234], size=2)
        resp = c.memory_area_read(b"\x82", (400).to_bytes(2, "big") + b"\x00", 2)
        _assert_response_frame(resp)
        assert resp[12:16] == b"\x67\x89\x12\x34"
    finally:
        c.fins_socket.close()


@FINS_LIB_UDP_BUG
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
