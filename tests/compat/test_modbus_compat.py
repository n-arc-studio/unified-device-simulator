"""pymodbus ↔ UDS Modbus TCP 互換 (#151)。

正典: REST で予置した語が pymodbus からも同じ値で見え、pymodbus からの書き込みが
REST にそのまま反映される。32bit は語順の回帰防止 (#85)。
"""

from __future__ import annotations

from conftest import HOST, MODBUS_PORT
import pytest
from pymodbus.client import ModbusTcpClient


@pytest.fixture()
def modbus_client():
    client = ModbusTcpClient(HOST, port=MODBUS_PORT, timeout=5)
    assert client.connect()
    yield client
    client.close()


def test_holding_register_roundtrip(stack, modbus_sim, modbus_client):
    """REST 予置 → pymodbus 読込、pymodbus 書込 → REST 読込。"""
    stack.set_word(modbus_sim, "4X", 100, 0x1234)
    rr = modbus_client.read_holding_registers(100, count=1)
    assert not rr.isError()
    assert rr.registers == [0x1234]

    assert not modbus_client.write_register(101, 0xBEEF).isError()
    assert stack.get_words(modbus_sim, "4X", 101) == [0xBEEF]


def test_batch_read_matches_rest(stack, modbus_sim, modbus_client):
    stack.set_word(modbus_sim, "4X", 200, [0x0001, 0x0002, 0x0003], size=3)
    rr = modbus_client.read_holding_registers(200, count=3)
    assert not rr.isError()
    assert rr.registers == [0x0001, 0x0002, 0x0003]


def test_write_multiple_registers(stack, modbus_sim, modbus_client):
    assert not modbus_client.write_registers(300, [0xAAAA, 0x5555]).isError()
    assert stack.get_words(modbus_sim, "4X", 300, size=2) == [0xAAAA, 0x5555]


def test_coil_roundtrip(stack, modbus_sim, modbus_client):
    stack.set_bits(modbus_sim, "0X", 20, True)
    rr = modbus_client.read_coils(20, count=1)
    assert not rr.isError() and rr.bits[0] is True

    assert not modbus_client.write_coil(21, False).isError()
    rr2 = modbus_client.read_coils(21, count=1)
    assert not rr2.isError() and rr2.bits[0] is False
    stack.set_bits(modbus_sim, "0X", 21, True)
    rr3 = modbus_client.read_coils(21, count=1)
    assert not rr3.isError() and rr3.bits[0] is True


def test_32bit_word_order(stack, modbus_sim, modbus_client):
    """#85 回帰防止: 2 語にまたがる値の語順を固定する。

    Modbus ワイヤは register 単位 big-endian。UDS の正典ストレージ (REST の
    little-endian 語配列) と 1:1 で一致すること — つまりクライアントが
    [low, high] の順で読む限り値は反転しない — を固定する。
    """
    low, high = 0x6789, 0x1234  # 0x12346789
    stack.set_word(modbus_sim, "4X", 400, [low, high], size=2)
    rr = modbus_client.read_holding_registers(400, count=2)
    assert not rr.isError()
    assert rr.registers == [low, high], "語順反転 (#85 型回帰) を検出"
    value = (rr.registers[1] << 16) | rr.registers[0]
    assert value == 0x12346789

    assert not modbus_client.write_registers(402, [0xDCFE, 0x1234]).isError()
    assert stack.get_words(modbus_sim, "4X", 402, size=2) == [0xDCFE, 0x1234]


def test_unset_word_reads_as_zero(modbus_sim, stack, modbus_client):
    """未設定ワードの読みは Modbus 実機同様に 0 として見える (#151 マトリクス)。"""
    addr = 5000  # 予置も書込もしていない領域
    rr = modbus_client.read_holding_registers(addr, count=2)
    assert not rr.isError()
    assert rr.registers == [0, 0]
