using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Hosting;

namespace UnifiedDeviceSimulator.Data;

/// <summary>
/// 旧 <c>settings.json</c> を SQLite へ一度だけ取り込む処理 (#70)。
/// 「DB が空」かつ「取り込み済みマーカー無し」のときだけ実行し、
/// 元ファイルは削除せず <c>settings.json.migrated</c> へリネームして残す。
/// </summary>
public static class SettingsJsonImporter
{
    /// <summary>マーカーテーブルで使うキー。</summary>
    public const string MarkerKey = "settings-json";

    /// <summary>旧 <c>settings.json</c> の既定の保存先。移行元としてのみ参照する (#70)。</summary>
    public static string LegacySettingsDefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".unified-device-simulator",
        "settings.json");

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>
    /// 必要なら取り込みを行う。破損 JSON でも例外を投げず、その場合は既定値のまま起動を続けさせる。
    /// </summary>
    /// <param name="db">対象のデータベースコンテキスト</param>
    /// <param name="legacyPath">旧 <c>settings.json</c> のパス。存在しなければ何もしない。</param>
    /// <param name="logger">進捗と警告を書き出すロガー。null なら出力しない。</param>
    /// <returns>取り込みを行った場合は true。</returns>
    public static async Task<bool> ImportIfNeededAsync(
        SimulatorDbContext db,
        string? legacyPath,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(legacyPath) || !File.Exists(legacyPath))
        {
            return false;
        }

        if (await db.ImportMarkers.FindAsync(MarkerKey).ConfigureAwait(false) is not null)
        {
            return false;
        }

        if (await db.AppSettings.AsNoTracking().AnyAsync(x => x.Id == AppSettingsEntity.SingletonId).ConfigureAwait(false))
        {
            // 既に設定行がある＝新しい方式で保存済み。取り込み対象にしない。
            await MarkAsync(db, legacyPath, imported: false, logger).ConfigureAwait(false);
            return false;
        }

        UiSettings? settings = null;
        try
        {
            var json = await File.ReadAllTextAsync(legacyPath!).ConfigureAwait(false);
            settings = JsonSerializer.Deserialize<UiSettings>(json, SerializerOptions);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // 旧ストアと同じく「起動を失敗させない」を優先し、既定値のまま進める。
            logger?.LogWarning("旧設定ファイル {Path} を読み込めなかったため既定値を使用します: {Message}", legacyPath, ex.Message);
        }

        if (settings is not null)
        {
            db.AppSettings.Add(ToEntity(settings));
            logger?.LogInformation("旧設定ファイル {Path} を SQLite へ取り込みました", legacyPath);
        }

        await MarkAsync(db, legacyPath!, imported: settings is not null, logger).ConfigureAwait(false);
        RenameSource(legacyPath!, logger);
        return settings is not null;
    }

    private static async Task MarkAsync(SimulatorDbContext db, string path, bool imported, ILogger? logger)
    {
        db.ImportMarkers.Add(new ImportMarkerEntity
        {
            Key = MarkerKey,
            SourcePath = Path.GetFullPath(path),
            ImportedAt = DateTimeOffset.UtcNow.ToString("O"),
        });

        try
        {
            await db.SaveChangesAsync().ConfigureAwait(false);
        }
        catch (DbUpdateException ex)
        {
            // 並列起動でマーカーが二重插入された程度は致命的ではない。
            logger?.LogDebug("取り込みマーカーの書き込みに失敗しました（二重起動の可能性）: {Message}", ex.Message);
        }
    }

    private static void RenameSource(string path, ILogger? logger)
    {
        var target = path + ".migrated";
        try
        {
            if (File.Exists(target))
            {
                File.Delete(target);
            }

            File.Move(path, target, overwrite: true);
            logger?.LogInformation("旧設定ファイルを {Target} へリネームしました", target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // リネームに失敗しても取り込み自体は完了している。次回もマーカーがあるので再実行されない。
            logger?.LogWarning("旧設定ファイルを {Target} へリネームできませんでした: {Message}", target, ex.Message);
        }
    }

    private static AppSettingsEntity ToEntity(UiSettings settings) => new()
    {
        Id = AppSettingsEntity.SingletonId,
        AutoRefresh = settings.AutoRefresh,
        RefreshIntervalMs = settings.RefreshIntervalMs,
        LogBufferLimit = settings.LogBufferLimit,
        RestoreOnStartup = settings.RestoreOnStartup,
        RestApiBaseUrl = settings.RestApiBaseUrl,
        HubUrl = settings.HubUrl,
        LogLevel = settings.LogLevel,
        EnabledProtocols = string.Join(',', settings.EnabledProtocols),
        OpcUaJson = JsonSerializer.Serialize(settings.OpcUa),
    };
}
