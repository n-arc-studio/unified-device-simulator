using System.Text.Json.Serialization;
using UnifiedDeviceSimulator.Core;

namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// ダッシュボードに登録するシミュレータ構成 1 件 (#70)。
/// 従来はブラウザの <c>localStorage</c>（<c>pls.profiles</c>）にしか無く、
/// マシン間共有やキャッシュクリアで消えていたためサーバー側へ移す。
/// </summary>
public sealed class SimulatorProfile
{
    /// <summary>クライアントが発行する安定 ID。起動中のサーバー側 ID とは別。</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>プロトコル識別子（mitsubishi / omron / keyence / modbus）。</summary>
    [JsonPropertyName("protocol")]
    public string Protocol { get; set; } = "mitsubishi";

    /// <summary>シリーズ名（三菱のみ）。省略時は既定シリーズ。</summary>
    [JsonPropertyName("series")]
    public string? Series { get; set; }

    /// <summary>TCP リッスンポート。null は起動時に自動払い出し。</summary>
    [JsonPropertyName("tcp")]
    public int? Tcp { get; set; }

    /// <summary>UDP リッスンポート。null は UDP 無効。</summary>
    [JsonPropertyName("udp")]
    public int? Udp { get; set; }

    /// <summary>一覧内の表示順。0 始まりの連番。</summary>
    [JsonPropertyName("position")]
    public int Position { get; set; }

    /// <summary>現在の構成のディープコピーを返す。</summary>
    public SimulatorProfile Clone() => new()
    {
        Id = Id,
        Protocol = Protocol,
        Series = Series,
        Tcp = Tcp,
        Udp = Udp,
        Position = Position,
    };

    /// <summary>
    /// 初回起動と <c>POST /api/profiles/reset</c> が使う既定構成 (#71)。
    /// 従来フロントの <c>defaultProfiles</c> に同じ。
    /// </summary>
    public static IReadOnlyList<SimulatorProfile> CreateDefaults() =>
    [
        new()
        {
            Id = "p-mitsubishi",
            Protocol = "mitsubishi",
            Series = "QJ71E71_Binary_Station1",
            Tcp = 5000,
            Udp = null,
            Position = 0,
        },
        new()
        {
            Id = "p-omron",
            Protocol = "omron",
            Series = null,
            Tcp = 9600,
            Udp = 9600,
            Position = 1,
        },
    ];
}

/// <summary>
/// シミュレータ構成一覧を永続化するストアの抽象 (#70)。
/// 実装は <c>UnifiedDeviceSimulator.Data</c> の EF Core / SQLite 版。
/// </summary>
public interface IProfileStore
{
    /// <summary>保存済みの構成一覧を表示順で取得する。</summary>
    IReadOnlyList<SimulatorProfile> Get();

    /// <summary>
    /// 構成一覧ごと置換する。
    /// </summary>
    /// <param name="profiles">新しい一覧</param>
    /// <returns>永続化された一覧</returns>
    /// <exception cref="ArgumentException">ID が重複している、または空の場合</exception>
    /// <exception cref="ArgumentOutOfRangeException">ポートが範囲外の場合</exception>
    /// <remarks>他プロセスが先に更新していた場合は永続化層が同時実行例外を投げる。API 層で 409 へマップする。</remarks>
    IReadOnlyList<SimulatorProfile> Set(IReadOnlyList<SimulatorProfile> profiles);

    /// <summary>構成一覧を <see cref="SimulatorProfile.CreateDefaults"/> へ戻し、永続化する。</summary>
    IReadOnlyList<SimulatorProfile> Reset();

    /// <summary>
    /// 構成に保存された値の自動変化ルールを表示順で取得する (#76)。
    /// シミュレータが停止していても取得できる。
    /// </summary>
    /// <param name="profileId">構成 ID</param>
    /// <returns>ルール一覧。構成が見つからなければ null</returns>
    IReadOnlyList<DynamicValueRule>? GetDynamics(string profileId);

    /// <summary>
    /// 構成の値の自動変化ルールを一覧ごと置き換える (#76)。
    /// </summary>
    /// <param name="profileId">構成 ID</param>
    /// <param name="rules">新しいルール群。空なら全削除と同じ</param>
    /// <returns>永続化されたルール一覧。構成が見つからなければ null</returns>
    /// <exception cref="ArgumentException">ルールが不正、またはルール ID が重複している場合</exception>
    /// <remarks>他プロセスが先に更新していた場合は永続化層が同時実行例外を投げる。API 層で 409 へマップする。</remarks>
    IReadOnlyList<DynamicValueRule>? ReplaceDynamics(string profileId, IEnumerable<DynamicValueRule> rules);

    /// <summary>
    /// 保存済みルールの有効 / 無効を切り替える (#76)。
    /// </summary>
    /// <param name="profileId">構成 ID</param>
    /// <param name="ruleId">ルール ID</param>
    /// <param name="enabled">有効にするか</param>
    /// <returns>切り替え結果</returns>
    DynamicRuleOutcome SetDynamicEnabled(string profileId, string ruleId, bool enabled);

    /// <summary>
    /// 保存済みルールを 1 件削除する (#76)。
    /// </summary>
    /// <param name="profileId">構成 ID</param>
    /// <param name="ruleId">ルール ID</param>
    /// <returns>削除結果</returns>
    DynamicRuleOutcome RemoveDynamic(string profileId, string ruleId);
}

/// <summary>
/// 永続ルールに対する部分更新の結果 (#76)。
/// 構成そのものが無い場合と、構成はあるがルールが無い場合でエラーメッセージを変えたい。
/// </summary>
public enum DynamicRuleOutcome
{
    /// <summary>更新できた。</summary>
    Updated,

    /// <summary>構成が見つからない。</summary>
    ProfileNotFound,

    /// <summary>構成は見つかったが、ルールが見つからない。</summary>
    RuleNotFound,
}
