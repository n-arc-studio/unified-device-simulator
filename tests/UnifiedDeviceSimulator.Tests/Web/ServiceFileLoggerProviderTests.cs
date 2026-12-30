using FluentAssertions;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Web;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Web;

/// <summary>
/// サービス実行時のファイルログ (#94) を検証する。
/// 日次ファイル uds-yyyyMMdd.log への追記と、書込失敗時の安全側失敗 (例外を伝播させない) を見る。
/// </summary>
public sealed class ServiceFileLoggerProviderTests : IDisposable
{
    private readonly string dir;

    public ServiceFileLoggerProviderTests()
    {
        dir = Path.Combine(Path.GetTempPath(), "uds-log-" + Guid.NewGuid().ToString("n"));
    }

    [Fact]
    public void Writes_Entry_To_Dated_File()
    {
        using var provider = new ServiceFileLoggerProvider(dir, LogLevel.Information);
        var logger = provider.CreateLogger("Test.Category");

        logger.LogInformation("サービス開始 {Value}", 42);
        provider.Dispose();

        var path = Path.Combine(dir, $"uds-{DateTime.Now:yyyyMMdd}.log");
        File.Exists(path).Should().BeTrue();
        var text = File.ReadAllText(path);
        text.Should().Contain("Info [Test.Category] サービス開始 42");
    }

    [Fact]
    public void Filters_Below_Minimum_Level()
    {
        using (var provider = new ServiceFileLoggerProvider(dir, LogLevel.Warning))
        {
            var logger = provider.CreateLogger("Test.Category");
            logger.LogDebug("出ない");
            logger.LogWarning("出る");
        }

        var text = File.ReadAllText(Path.Combine(dir, $"uds-{DateTime.Now:yyyyMMdd}.log"));
        text.Should().NotContain("出ない");
        text.Should().Contain("出る");
    }

    [Fact]
    public void Directory_Is_Created_Lazily()
    {
        var nested = Path.Combine(dir, "logs");
        using (var provider = new ServiceFileLoggerProvider(nested, LogLevel.Information))
        {
            provider.CreateLogger("X").LogInformation("遅延作成");
        }

        File.Exists(Path.Combine(nested, $"uds-{DateTime.Now:yyyyMMdd}.log")).Should().BeTrue();
    }

    [Fact]
    public void Write_Failure_Does_Not_Throw()
    {
        // ログ出力先をファイル同名にして Directory.CreateDirectory を失敗させる。
        File.WriteAllText(dir, "placeholder");
        using var provider = new ServiceFileLoggerProvider(dir, LogLevel.Information);

        var act = () => provider.CreateLogger("X").LogInformation("書けない");

        act.Should().NotThrow();
    }

    public void Dispose()
    {
        if (File.Exists(dir))
        {
            File.Delete(dir);
            return;
        }

        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
