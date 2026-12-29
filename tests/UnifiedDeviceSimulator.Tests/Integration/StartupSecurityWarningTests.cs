using FluentAssertions;
using Microsoft.Extensions.Logging;
using UnifiedDeviceSimulator.Hosting;
using UnifiedDeviceSimulator.Web;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Integration;

/// <summary>
/// 起動設定のセキュリティ警告 (#87) を検証する。
/// 対外バインドや <c>--allow-any-path</c> を「気づかないまま動かせる」ことが本題なので、
/// 警告が出る／出ない境界と、警告文が実際の状態（OPC UA・CLI・パス制限）を反映するかを見る。
/// </summary>
public sealed class StartupSecurityWarningTests
{
    private static OpcUaStatusDto OpcUa(bool enabled, bool running, string endpointUrl = "") =>
        new(enabled, running, endpointUrl, 4840, 100, "127.0.0.1", false, false, Array.Empty<string>(), null);

    [Fact]
    public void LoopbackBind_WithRestrictedPath_IsSilent()
    {
        var logger = new CapturingLogger();
        var options = new WebHostOptions { Bind = "localhost", AllowedPathRoot = @"C:\snapshots" };

        Program.LogStartupSecurityWarnings(logger, options, OpcUa(true, true, "opc.tcp://127.0.0.1:4840/x"));

        logger.Messages.Should().BeEmpty("この端末専用の通常起動を警告で騒がせない");
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("192.168.1.20")]
    public void ExternalBind_WarnsAndDescribesActualExposure(string bind)
    {
        var logger = new CapturingLogger();
        var options = new WebHostOptions { Bind = bind, AllowedPathRoot = @"C:\snapshots", EnableCliBridge = true };

        Program.LogStartupSecurityWarnings(logger, options, OpcUa(true, true, "opc.tcp://0.0.0.0:4840/x"));

        logger.Messages.Should().HaveCount(1);
        var warning = logger.Messages[0];
        warning.Should().Contain(bind);
        warning.Should().Contain("anonymous-access-audit.md");
        warning.Should().Contain("有効", "CLI ブリッジはホスト上でコマンドを実行できるため状態を明記する");
        warning.Should().Contain(@"C:\snapshots 配下に限定");
        warning.Should().Contain("opc.tcp://0.0.0.0:4840/x", "実際に開いているエンドポイントを示す");
    }

    [Fact]
    public void AllowAnyPath_WarnsSeparately_EvenOnLoopback()
    {
        var logger = new CapturingLogger();
        var options = new WebHostOptions { Bind = "localhost", AllowedPathRoot = null };

        Program.LogStartupSecurityWarnings(logger, options, OpcUa(false, false));

        logger.Messages.Should().ContainSingle()
            .Which.Should().Contain("--allow-any-path").And.Contain("--path-root");
    }

    [Fact]
    public void ExternalBind_And_AllowAnyPath_ProduceTwoWarnings()
    {
        var logger = new CapturingLogger();
        var options = new WebHostOptions { Bind = "0.0.0.0", AllowedPathRoot = null, EnableCliBridge = false };

        Program.LogStartupSecurityWarnings(logger, options, OpcUa(false, false));

        logger.Messages.Should().HaveCount(2);
        logger.Messages.Should().Contain(m => m.Contains("CLI ブリッジ") && m.Contains("無効"));
        logger.Messages.Should().Contain(m => m.Contains("--allow-any-path"));
    }

    [Fact]
    public void OpcUaExposure_OnlyClaimsOpen_WhenActuallyRunning()
    {
        // 「無効」「起動失敗」なのに接続可能と書くと、警告文自体が誤情報になる。
        Program.DescribeOpcUaExposure(OpcUa(true, true, "opc.tcp://0.0.0.0:4840/x"))
            .Should().Contain("認証なし").And.Contain("opc.tcp://0.0.0.0:4840/x");

        Program.DescribeOpcUaExposure(OpcUa(false, false))
            .Should().Contain("無効").And.NotContain("認証なし");

        Program.DescribeOpcUaExposure(OpcUa(true, false))
            .Should().Contain("失敗").And.NotContain("認証なし");
    }

    /// <summary>整形済みのログメッセージだけを拾う最小のロガー。</summary>
    private sealed class CapturingLogger : ILogger
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
