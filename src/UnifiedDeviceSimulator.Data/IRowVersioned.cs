namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// 楽観同時実行トークンを持つエンティティ (#70)。
/// SQLite には SQL Server の <c>rowversion</c> 自動生成が無いため、
/// <see cref="SimulatorDbContext"/> が保存直前に新しい GUID へ差し替える。
/// </summary>
public interface IRowVersioned
{
    /// <summary>前回保存時に割り当てられたトークン。UPDATE の WHERE 条件に使われる。</summary>
    Guid RowVersion { get; set; }
}
