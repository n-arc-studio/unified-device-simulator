using FluentAssertions;
using UnifiedDeviceSimulator.Web;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Web;

/// <summary>
/// <see cref="WebHostOptions.Parse"/> の境界値を検証する (#95)。
/// インストーラのポート入力 (既定 5080 / 1-65535) と同じ契約を CLI 側でも保証する。
/// </summary>
public sealed class WebHostOptionsTests
{
    [Fact]
    public void Defaults_Are_Loopback_5080_And_Bootstrap_Default()
    {
        var o = WebHostOptions.Parse(Array.Empty<string>());

        o.Port.Should().Be(5080);
        o.Bind.Should().Be("localhost");
        o.BootstrapFilePath.Should().BeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5080)]
    [InlineData(65535)]
    public void Port_Accepts_Valid_Range(int port)
    {
        var o = WebHostOptions.Parse(["--port", port.ToString()]);

        o.Port.Should().Be(port);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Port_Rejects_Out_Of_Range(int port)
    {
        var act = () => WebHostOptions.Parse(["--port", port.ToString()]);

        act.Should().Throw<ArgumentException>().WithMessage("*範囲外*");
    }

    [Fact]
    public void Port_Rejects_Non_Numeric()
    {
        var act = () => WebHostOptions.Parse(["--port", "http"]);

        act.Should().Throw<ArgumentException>().WithMessage("*数値*");
    }

    [Fact]
    public void BootstrapFilePath_Is_Parsed()
    {
        var o = WebHostOptions.Parse(["--bootstrap-file", @"C:\temp\bootstrap.txt"]);

        o.BootstrapFilePath.Should().Be(@"C:\temp\bootstrap.txt");
    }

    [Fact]
    public void BootstrapFilePath_Without_Value_Throws()
    {
        var act = () => WebHostOptions.Parse(["--bootstrap-file"]);

        act.Should().Throw<ArgumentException>().WithMessage("*--bootstrap-file*");
    }

    [Fact]
    public void PathRoot_Is_Not_Marked_Specified_By_Default()
    {
        var o = WebHostOptions.Parse([]);

        o.PathRootSpecified.Should().BeFalse();
    }

    [Fact]
    public void PathRoot_Specified_Flag_Set_By_Explicit_Options()
    {
        WebHostOptions.Parse(["--path-root", @"D:\share"]).PathRootSpecified.Should().BeTrue();
        WebHostOptions.Parse(["--allow-any-path"]).PathRootSpecified.Should().BeTrue();
    }
}
