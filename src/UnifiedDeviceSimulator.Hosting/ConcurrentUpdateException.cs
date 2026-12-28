namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// 他プロセスが先に同じレコードを更新していたことを示す例外 (#70)。
/// 永続化層（EF Core の <c>DbUpdateConcurrencyException</c>）を Hosting 側へ翻訳するマーカーで、
/// API 層はこれを <c>409 Conflict</c> へマップする。JSON 時代の「黙って上書き」を防ぐため。
/// </summary>
public sealed class ConcurrentUpdateException : InvalidOperationException
{
    /// <summary>新しいインスタンスを初期化する。</summary>
    /// <param name="message">理由を示すメッセージ</param>
    public ConcurrentUpdateException(string message)
        : base(message)
    {
    }

    /// <summary>新しいインスタンスを初期化する。</summary>
    /// <param name="message">理由を示すメッセージ</param>
    /// <param name="inner">永続化層で発生した元の例外</param>
    public ConcurrentUpdateException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
