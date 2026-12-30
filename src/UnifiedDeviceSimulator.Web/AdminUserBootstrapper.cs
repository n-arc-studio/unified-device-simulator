using System.Text;
using Microsoft.AspNetCore.Identity;
using UnifiedDeviceSimulator.Data;
using UnifiedDeviceSimulator.Hosting.Security;

namespace UnifiedDeviceSimulator.Web;

/// <summary>
/// 初回起動時の管理者作成と、組み込みロールの確保 (#72)。
/// </summary>
/// <remarks>
/// <b>既定パスワードは用意しない。</b>管理者が 1 人もいない状態で外部に開くと、
/// 誰でもシミュレータを起動・停止しデバイス値を書き換えられるため、
/// 管理者を作成できない場合は起動を中止する。
/// パスワードの供給順は (#95)：
/// <list type="number">
///   <item><description>ブートストラップファイル（既定 <c>%ProgramData%\Unified Device Simulator\bootstrap.txt</c>、
///   <c>--bootstrap-file</c> で変更）。MSI がインストール時に 1 回限り書き出す。読了後または残存確認後に必ず削除する。</description></item>
///   <item><description>環境変数 <c>UDS_ADMIN_PASSWORD</c>（ユーザー名は <c>UDS_ADMIN_USER</c>、既定 <c>admin</c>）。
///   Docker / Linux / 手動運用用。</description></item>
///   <item><description>対話コンソールからの入力（マスク表示・2 回入力）。</description></item>
/// </list>
/// ファイル形式は 2 行の平文（1 行目ユーザー名、2 行目パスワード）。
/// MSI のプロパティ展開で書き込むため JSON エスケープが出来ないことと、
/// <c>msiexec /l*v</c> のログや MSI 本体内に平文を残さないことが理由。
/// </remarks>
internal static class AdminUserBootstrapper
{
    /// <summary>管理者ユーザー名を入れる環境変数名。</summary>
    public const string UserEnvVar = "UDS_ADMIN_USER";

    /// <summary>管理者パスワードを入れる環境変数名。</summary>
    public const string PasswordEnvVar = "UDS_ADMIN_PASSWORD";

    /// <summary>ユーザー名未指定時の既定名。</summary>
    public const string DefaultAdminUserName = "admin";

    /// <summary>インストーラが初期管理者を渡すためのブートストラップファイル既定パス (#95)。</summary>
    public static string DefaultBootstrapPath { get; } = Path.Combine(
        SimulatorDatabase.ProgramDataDirectory,
        "bootstrap.txt");

    /// <summary>
    /// 組み込みロールを確保し、管理者が 1 人もいなければ作成する。
    /// </summary>
    /// <param name="services">ルートのサービスプロバイダ</param>
    /// <param name="logger">ログ</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    /// <param name="bootstrapPath">ブートストラップファイルのパス。省略時は <see cref="DefaultBootstrapPath"/>。</param>
    /// <returns>成功時は null。起動を中止すべき場合は理由を示すメッセージ。</returns>
    public static async Task<string?> EnsureAdminAsync(
        IServiceProvider services,
        ILogger logger,
        CancellationToken cancellationToken,
        string? bootstrapPath = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(logger);

        bootstrapPath ??= DefaultBootstrapPath;

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (var role in SimulatorRoles.BuiltIn)
        {
            if (!await roleManager.RoleExistsAsync(role).ConfigureAwait(false))
            {
                var created = await roleManager.CreateAsync(new IdentityRole(role)).ConfigureAwait(false);
                if (!created.Succeeded)
                {
                    return $"ロール '{role}' を作成できませんでした: {Join(created)}";
                }
            }
        }

        var admins = await userManager.GetUsersInRoleAsync(SimulatorRoles.Admin).ConfigureAwait(false);

        // ブートストラップファイルは管理者作成の有無にかかわらず必ず消す。
        // 残すと ProgramData に平文パスワードが居座り続ける (#95)。
        var seed = TryReadBootstrapFile(bootstrapPath, logger);

        // ファイルが残っている場合、読了後・無効データにかかわらず必ず削除する。
        if (File.Exists(bootstrapPath))
        {
            DeleteBootstrapFile(bootstrapPath, logger);
        }

        if (admins.Count > 0)
        {
            if (seed.HasValue)
            {
                logger.LogInformation("管理者は既に存在するため、ブートストラップファイルのシードは破棄しました。");
            }

            return null;
        }

        var userName = Environment.GetEnvironmentVariable(UserEnvVar);
        if (string.IsNullOrWhiteSpace(userName))
        {
            userName = DefaultAdminUserName;
        }

        string? password = null;
        if (seed.HasValue)
        {
            if (!string.IsNullOrWhiteSpace(seed.Value.User))
            {
                userName = seed.Value.User;
            }

            password = seed.Value.Password;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            password = Environment.GetEnvironmentVariable(PasswordEnvVar);
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            if (!IsInteractiveConsole())
            {
                return
                    $"管理者ユーザーが未作成のため起動を中止します。環境変数 {PasswordEnvVar} にパスワードを" +
                    $"（ユーザー名は任意で {UserEnvVar} に）指定するか、対話コンソールから起動してください。" +
                    "既定パスワードは意図的に用意していません。";
            }

            password = ReadSecret($"新規管理者 '{userName}' のパスワード: ");
            var confirm = ReadSecret("確認のためもう一度入力してください: ");
            if (!string.Equals(password, confirm, StringComparison.Ordinal))
            {
                return "パスワードの入力が一致しませんでした。再度起動してください。";
            }
        }

        var user = new ApplicationUser { UserName = userName };
        var createdUser = await userManager.CreateAsync(user, password).ConfigureAwait(false);
        if (!createdUser.Succeeded)
        {
            return $"管理者 '{userName}' を作成できませんでした: {Join(createdUser)}";
        }

        var addedRole = await userManager.AddToRoleAsync(user, SimulatorRoles.Admin).ConfigureAwait(false);
        if (!addedRole.Succeeded)
        {
            return $"管理者 '{userName}' に admin ロールを付与できませんでした: {Join(addedRole)}";
        }

        logger.LogInformation("管理者ユーザー '{User}' を作成しました。", userName);
        return null;
    }

    private static string Join(IdentityResult result) =>
        string.Join(" / ", result.Errors.Select(e => e.Description));

    /// <summary>
    /// インストーラが IniFile で書き出したブートストラップファイルを読み取る (#95)。
    /// <c>user=&lt;名前&gt;</c> / <c>password=&lt;パスワード&gt;</c> の key=value 形式
    /// （MSI の IniValues テーブルは ini 形式でしか書けないため）。パスワードが
    /// 空・欠落の場合（インストール時に未入力）はシードなしとみなす。
    /// </summary>
    /// <param name="path">ファイルパス</param>
    /// <param name="logger">読み取り失敗を警告として残すロガー</param>
    /// <returns>有効なシード。無い・読めない場合は null。</returns>
    internal static (string? User, string Password)? TryReadBootstrapFile(string path, ILogger logger)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            string? user = null;
            string? password = null;
            foreach (var rawLine in File.ReadAllLines(path))
            {
                var line = rawLine.TrimStart();
                if (line.Length == 0 || line[0] == '[' || line[0] == ';')
                {
                    continue;
                }

                var eq = line.IndexOf('=', StringComparison.Ordinal);
                if (eq <= 0)
                {
                    continue;
                }

                var key = line[..eq].Trim();
                var value = line[(eq + 1)..];
                if (key.Equals("user", StringComparison.OrdinalIgnoreCase))
                {
                    user = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                }
                else if (key.Equals("password", StringComparison.OrdinalIgnoreCase))
                {
                    password = value;
                }
            }

            if (string.IsNullOrWhiteSpace(password))
            {
                return null;
            }

            return (user, password);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "ブートストラップファイル {Path} の読み取りに失敗しました。", path);
            return null;
        }
    }

    /// <summary>
    /// ブートストラップファイルを削除する。失敗しても起動は止めないが、警告として残す。
    /// </summary>
    private static void DeleteBootstrapFile(string path, ILogger logger)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "ブートストラップファイル {Path} を削除できませんでした。手動で削除してください。", path);
        }
    }

    /// <summary>
    /// 入力が対話的なコンソールかどうか。サービス起動やリダイレクト時は false。
    /// </summary>
    private static bool IsInteractiveConsole()
    {
        try
        {
            return !System.Console.IsInputRedirected && !System.Console.IsOutputRedirected;
        }
        catch (IOException)
        {
            // コンソール自体が存在しない（標準入出力が無い）環境。
            return false;
        }
    }

    /// <summary>
    /// パスワードをマスクしながら 1 行読み取る。
    /// </summary>
    /// <param name="prompt">プロンプト</param>
    /// <returns>入力された文字列</returns>
    private static string ReadSecret(string prompt)
    {
        System.Console.Write(prompt);
        var buffer = new StringBuilder();

        while (true)
        {
            var key = System.Console.ReadKey(intercept: true);

            if (key.Key == ConsoleKey.Enter)
            {
                System.Console.WriteLine();
                return buffer.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (buffer.Length > 0)
                {
                    buffer.Length--;
                    System.Console.Write("\b \b");
                }

                continue;
            }

            if (char.IsControl(key.KeyChar))
            {
                continue;
            }

            buffer.Append(key.KeyChar);
            System.Console.Write('*');
        }
    }
}
