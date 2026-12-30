using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedDeviceSimulator.Web;
using Xunit;

namespace UnifiedDeviceSimulator.Tests.Web;

/// <summary>
/// インストーラが IniFile で書き出す管理者シード (bootstrap.txt) の読み取りを検証する (#95)。
/// 形式は ini の key=value（MSI の IniValues テーブルが書き出せる唯一の形式）。
/// 優先順位は ブートストラップファイル → 環境変数 → 対話コンソール。
/// </summary>
public sealed class AdminBootstrapFileTests : IDisposable
{
    private readonly string dir;

    public AdminBootstrapFileTests()
    {
        dir = Path.Combine(Path.GetTempPath(), "uds-boot-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(dir);
    }

    private string Seed(string content, string name = "bootstrap.txt")
    {
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void Reads_User_And_Password()
    {
        var path = Seed("[seed]\r\nuser=ops-admin\r\npassword=Str0ng!Passw0rd");

        var seed = AdminUserBootstrapper.TryReadBootstrapFile(path, NullLogger.Instance);

        seed.HasValue.Should().BeTrue();
        seed!.Value.User.Should().Be("ops-admin");
        seed.Value.Password.Should().Be("Str0ng!Passw0rd");
    }

    [Fact]
    public void Empty_Password_Means_No_Seed()
    {
        // インストーラで未入力だった場合、IniFile は空値の行だけを書く。
        var path = Seed("[seed]\r\nuser=admin\r\npassword=");

        var AdminUserBootstrapper_TryReadBootstrapFile = AdminUserBootstrapper.TryReadBootstrapFile(path, NullLogger.Instance);

        AdminUserBootstrapper_TryReadBootstrapFile.Should().BeNull();
    }

    [Fact]
    public void Password_Keeps_Spaces()
    {
        // パスワード内の空白は保持、ユーザー名側はトリムする。
        var path = Seed("password=Str 0ng Pass \r\nuser=  admin  ");

        var seed = AdminUserBootstrapper.TryReadBootstrapFile(path, NullLogger.Instance);

        seed.HasValue.Should().BeTrue();
        seed!.Value.User.Should().Be("admin");
        seed.Value.Password.Should().Be("Str 0ng Pass ");
    }

    [Fact]
    public void Missing_User_Line_Uses_Default()
    {
        var path = Seed("password=Str0ng!Passw0rd");

        var seed = AdminUserBootstrapper.TryReadBootstrapFile(path, NullLogger.Instance);

        seed.HasValue.Should().BeTrue();
        seed!.Value.User.Should().BeNull();
    }

    [Fact]
    public void Missing_File_Is_Not_Seed()
    {
        var seed = AdminUserBootstrapper.TryReadBootstrapFile(Path.Combine(dir, "absent.txt"), NullLogger.Instance);

        seed.Should().BeNull();
    }

    [Fact]
    public void Value_Containing_Equals_Is_Kept()
    {
        var path = Seed("password=a=b=c");

        var seed = AdminUserBootstrapper.TryReadBootstrapFile(path, NullLogger.Instance);

        seed.HasValue.Should().BeTrue();
        seed!.Value.Password.Should().Be("a=b=c");
    }

    [Fact]
    public void Junk_Lines_Are_Ignored()
    {
        var path = Seed("; comment\r\n[seed]\r\nnot-a-pair\r\n\r\nuser=u\r\npassword=pw");

        var seed = AdminUserBootstrapper.TryReadBootstrapFile(path, NullLogger.Instance);

        seed.HasValue.Should().BeTrue();
        seed!.Value.User.Should().Be("u");
        seed.Value.Password.Should().Be("pw");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (IOException)
        {
            // テンポラリ削除に失敗してもテスト結果には影響しない。
        }
    }
}
