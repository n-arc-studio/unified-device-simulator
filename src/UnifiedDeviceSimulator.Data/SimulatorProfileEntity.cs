namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// ダッシュボードに登録するシミュレータ構成 1 件 (#70)。
/// <c>localStorage</c> の <c>pls.profiles</c> をサーバー側へ移したもので、
/// 起動中の状態（接続数など）は持たない。
/// </summary>
public sealed class SimulatorProfileEntity : IRowVersioned
{
    /// <summary>クライアントが発行する安定 ID。主キー。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>プロトコル識別子。</summary>
    public string Protocol { get; set; } = "mitsubishi";

    /// <summary>シリーズ名（三菱のみ）。</summary>
    public string? Series { get; set; }

    /// <summary>TCP リッスンポート。null は自動払い出し。</summary>
    public int? Tcp { get; set; }

    /// <summary>UDP リッスンポート。null は UDP 無効。</summary>
    public int? Udp { get; set; }

    /// <summary>一覧内の表示順。</summary>
    public int Position { get; set; }

    /// <inheritdoc />
    public Guid RowVersion { get; set; }
}
