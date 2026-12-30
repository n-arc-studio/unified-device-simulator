using System.Collections.Concurrent;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// サービス実行時に %ProgramData%\Unified Device Simulator\logs へ日次ローテーションの
/// プレーンテキストログを書くプロバイダ (#94)。
/// サービスではコンソールログが捨てられるため、障害追跡用の唯一の永続ログになる。
/// </summary>
/// <remarks>
/// 外部ロガーパッケージを増やさないため、最小実装で自前保持する。
/// 日付の切り替わりはファイル名に埋めた日付を比較して判定し、書込みに失敗しても
/// アプリを止めない（初回失敗のみ内部へ記録し、以降は静かに捨てる）。
/// </remarks>
internal sealed class ServiceFileLoggerProvider : ILoggerProvider
{
    private readonly object gate = new();
    private readonly string directory;
    private readonly LogLevel minimumLevel;
    private TextWriter? writer;
    private string? currentDate;
    private bool writeFailedLogged;

    public ServiceFileLoggerProvider(string directory, LogLevel minimumLevel)
    {
        this.directory = directory;
        this.minimumLevel = minimumLevel;
    }

    public ILogger CreateLogger(string categoryName) => new ServiceFileLogger(this, categoryName);

    public void Dispose()
    {
        lock (gate)
        {
            writer?.Dispose();
            writer = null;
        }
    }

    /// <summary>1 行をファイルへ追記する。失敗しても例外は伝播させない。</summary>
    internal void Write(string categoryName, LogLevel level, string message)
    {
        try
        {
            lock (gate)
            {
                var today = DateTime.Now.ToString("yyyyMMdd");
                if (writer is null || currentDate != today)
                {
                    writer?.Dispose();
                    Directory.CreateDirectory(directory);
                    var path = Path.Combine(directory, $"uds-{today}.log");
                    writer = new StreamWriter(
                        new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read),
                        System.Text.Encoding.UTF8)
                    { AutoFlush = true };
                    currentDate = today;
                }

                writer.WriteLine($"{DateTime.Now:HH:mm:ss} {level.ToString()[..4]} [{categoryName}] {message}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ログ書込失敗で本体を止めない。警告は 1 回だけ内部コンソールへ出す。
            if (!writeFailedLogged)
            {
                writeFailedLogged = true;
                System.Console.Error.WriteLine($"サービスログの書き込みに失敗しました ({directory}): {ex.Message}");
            }
        }
    }

    private sealed class ServiceFileLogger : ILogger
    {
        private readonly ServiceFileLoggerProvider owner;
        private readonly string category;

        public ServiceFileLogger(ServiceFileLoggerProvider owner, string category)
        {
            this.owner = owner;
            this.category = category;
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= owner.minimumLevel;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            if (exception is not null)
            {
                message = $"{message}{Environment.NewLine}{exception}";
            }

            owner.Write(category, logLevel, message);
        }
    }

    private sealed class NullScope : IDisposable
    {
        internal static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }
}
