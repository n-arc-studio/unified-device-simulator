namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// 旧 <c>settings.json</c> からの一度きりの取り込み状態を記録する行 (#70)。
/// 「DB が空」と「取り込み済み」を区別しないと、空の設定で起動するたびに再取り込みしてしまう。
/// </summary>
public sealed class ImportMarkerEntity
{
    /// <summary>取り込み種別ごとの一意キー（例: <c>settings-json</c>）。主キー。</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>取り込みに使用した元ファイルの絶対パス。</summary>
    public string SourcePath { get; set; } = string.Empty;

    /// <summary>取り込み完了時刻（UTC、ISO-8601）。</summary>
    public string ImportedAt { get; set; } = string.Empty;
}
