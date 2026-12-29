using FluentAssertions;
using UnifiedDeviceSimulator.Hosting;
using Xunit;

namespace UnifiedDeviceSimulator.Tests;

/// <summary>
/// 待ち受けアドレスがループバック専用かの判定 (#87)。
/// 外部に開いた起動を警告で気づけるようにするための基盤。
/// </summary>
public class LoopbackBindTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("localhost")]
    [InlineData("LOCALHOST")]
    [InlineData("Localhost")]
    [InlineData("loopback")]
    [InlineData("127.0.0.1")]
    [InlineData("127.5.6.7")]
    [InlineData("::1")]
    [InlineData("[::1]")]
    public void IsLoopback_AcceptsLoopbackOnly(string? host) =>
        LoopbackBind.IsLoopback(host).Should().BeTrue($"「{host}」はこの端末専用のはず");

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("*")]
    [InlineData("::")]
    [InlineData("[::]")]
    [InlineData("any")]
    [InlineData("192.168.1.20")]
    [InlineData("plc.example.com")]
    public void IsLoopback_RejectsExternallyReachable(string? host) =>
        LoopbackBind.IsLoopback(host).Should().BeFalse($"「{host}」は同一ネットワークから到達できるはず");
}
