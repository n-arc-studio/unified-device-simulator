namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// ダッシュボードで編集する「値の自動変化」ルール 1 件 (#76)。
/// シミュレータ構成 (<see cref="SimulatorProfileEntity"/>) に 1:N でぶら下がる。
/// </summary>
/// <remarks>
/// 次実行時刻や現在値などの実行状態は持たない。実行状態はメモリ上の
/// <c>DynamicValueEngine</c> だけが知っており、DB に書くと停止中の値が
/// 正しくないのに「正しい」ように見えてしまう。一覧は起動中の状態とマージして返す。
/// </remarks>
public sealed class DynamicRuleEntity : IRowVersioned
{
    /// <summary>親となるシミュレータ構成の ID。</summary>
    public string ProfileId { get; set; } = string.Empty;

    /// <summary>ルール ID。構成内で一意。未指定時は <c>{種別}{アドレス}</c>。</summary>
    public string RuleId { get; set; } = string.Empty;

    /// <summary>変化の種別（increment / decrement / random / sine / toggle / sequence）。</summary>
    public string Kind { get; set; } = "increment";

    /// <summary>対象デバイスの種別（D / M / W など）。</summary>
    public string DeviceType { get; set; } = string.Empty;

    /// <summary>対象アドレス（先頭ワード）。</summary>
    public int Address { get; set; }

    /// <summary>書き込み間隔（ミリ秒）。</summary>
    public int IntervalMs { get; set; } = 1000;

    /// <summary>
    /// 種別固有パラメータ（step / min / max / wrap / format / size / byteOrder / values / periodMs / initial）。
    /// 一覧やクエリに使う項目は列として切り出し、編集でしか使わない項目はここにまとめる。
    /// </summary>
    public string Params { get; set; } = "{}";

    /// <summary>有効・無効。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>一覧内の表示順。</summary>
    public int Position { get; set; }

    /// <inheritdoc />
    public Guid RowVersion { get; set; }

    /// <summary>親となるシミュレータ構成。削除時はカスケードでルールも消える。</summary>
    public SimulatorProfileEntity? Profile { get; set; }
}
