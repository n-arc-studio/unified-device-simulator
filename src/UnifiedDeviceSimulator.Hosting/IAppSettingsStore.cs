namespace UnifiedDeviceSimulator.Hosting;

/// <summary>
/// <see cref="UiSettings"/> を永続化するストアの抽象 (#70)。
/// 実装は <c>UnifiedDeviceSimulator.Data</c> の EF Core / SQLite 版。
/// Hosting 層は EF を参照しないため、永続化手段は必ずこの抽象越しに扱う。
/// </summary>
public interface IAppSettingsStore
{
    /// <summary>現在の設定のスナップショットを取得する。</summary>
    /// <returns>現在の設定。永続化先が空の場合は既定値。</returns>
    UiSettings Get();

    /// <summary>
    /// 設定を置換し、即座に永続化する。
    /// </summary>
    /// <param name="settings">新しい設定</param>
    /// <returns>永続化された設定</returns>
    /// <exception cref="ArgumentOutOfRangeException">範囲指定が不正な場合</exception>
    /// <remarks>他プロセスが先に更新していた場合は永続化層が同時実行例外を投げる。API 層で 409 へマップする。</remarks>
    UiSettings Set(UiSettings settings);

    /// <summary>設定を既定値へ戻し、永続化する。</summary>
    UiSettings Reset();
}
