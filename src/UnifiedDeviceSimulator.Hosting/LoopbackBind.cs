using System.Net;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// 待ち受けアドレスがループバックのみを指すかの判定 (#87)。
/// 「外部に開いた起動」を警告や API で可視化するための共通判定で、
/// 名前解決は行わず文字列と IP リテラルだけを見る（解決結果は環境ごとに変わるため）。
/// </summary>
public static class LoopbackBind
{
    /// <summary>
    /// 指定アドレスがループバック専用かを判定する。
    /// </summary>
    /// <param name="host">待ち受けアドレス（<c>--bind</c> の値など）</param>
    /// <returns>この端末からの接続しか受け付けない場合は true。ワイルドカードや NIC アドレスは false。</returns>
    public static bool IsLoopback(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return true;
        }

        var value = host.Trim().Trim('[', ']');
        return value.ToLowerInvariant() switch
        {
            "localhost" or "loopback" => true,
            "*" or "any" => false,
            _ => IPAddress.TryParse(value, out var address) && IPAddress.IsLoopback(address),
        };
    }
}
