namespace UnifiedDeviceSimulator.Core;

/// <summary>
/// リトルエンディアン（下位バイト先頭）のバイト列と、<see cref="ByteOrder"/> で指定した
/// 語順のバイト列を互変換するヘルパー (#45, #75)。
/// 3 種類の語順変換はいずれも自己逆写像なので、エンコード・デコードで同じ関数を使う。
/// </summary>
public static class ByteOrderConverter
{
    /// <summary>
    /// リトルエンディアン表記のバイト列を指定語順へ変換する（逆変換も同じ）。
    /// <see cref="ByteOrder.LittleEndian"/> は内容を変更しない。
    /// </summary>
    /// <param name="bytes">変換対象のバイト列（長さは偶数であることが望ましい）</param>
    /// <param name="order">適用する語順</param>
    public static void Apply(Span<byte> bytes, ByteOrder order)
    {
        switch (order)
        {
            case ByteOrder.BigEndian:
                bytes.Reverse();
                break;
            case ByteOrder.LittleEndianWordSwap:
                // 各 16bit 語内でバイト交換
                for (var i = 0; i + 1 < bytes.Length; i += 2)
                {
                    (bytes[i], bytes[i + 1]) = (bytes[i + 1], bytes[i]);
                }

                break;
            case ByteOrder.BigEndianWordSwap:
                // 16bit 語の順序を入れ替え（語内のバイト順は据え置き）
                var wordCount = bytes.Length / 2;
                for (var w = 0; w < wordCount / 2; w++)
                {
                    var a = w * 2;
                    var b = (wordCount - 1 - w) * 2;
                    (bytes[a], bytes[b]) = (bytes[b], bytes[a]);
                    (bytes[a + 1], bytes[b + 1]) = (bytes[b + 1], bytes[a + 1]);
                }

                break;
        }
    }

    /// <summary><see cref="Apply(Span{byte}, ByteOrder)"/> を新しい配列に適用して返す。</summary>
    public static byte[] ApplyToNewArray(byte[] bytes, ByteOrder order)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (order == ByteOrder.LittleEndian)
        {
            return bytes;
        }

        var copy = (byte[])bytes.Clone();
        Apply(copy, order);
        return copy;
    }
}
