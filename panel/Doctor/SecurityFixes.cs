using System.Text;
using System.Text.RegularExpressions;
using XamppControl.Cms;
using XamppControl.Core;
using XamppControl.Databases;
using XamppControl.Modules;
using XamppControl.Updates;
using XamppControl.ViewModels;

namespace XamppControl.Doctor;

/// <summary>
/// The Doctor's two security fixes: a password for MySQL's root, and MySQL answering this PC only. XAMPP ships
/// with neither, which is fine on a PC nobody else reaches and worth closing on a laptop that joins other
/// networks.
/// </summary>
public static partial class SecurityFixes
{
    private const string LogTag = "doctor";
    private const string LocalAddress = "127.0.0.1";

    private static readonly string[] _localHosts = ["localhost", "127.0.0.1", "::1"];

    /// <summary>
    /// Gives root a generated password, saves it in the panel's settings and writes it to phpMyAdmin's config, so
    /// the panel and phpMyAdmin keep working.
    /// </summary>
    /// <param name="main">The panel; MySQL must run, and root must have no password yet.</param>
    /// <returns>What happened, in the user's language; on success it names the password.</returns>
    public static async Task<string> SetRootPasswordAsync(MainViewModel main)
    {
        if (MockMachine.IsActive)
        {
            await Task.Delay(MockMachine.ActionDelay);
            return Loc.T("Security.RootPasswordSet", "Kq7mVx2-hTnR8wLb_cDe");
        }

        string password = CmsInstaller.NewPassword();
        try
        {
            string sql = string.Join(
                "; ",
                _localHosts.Select(host => $"ALTER USER IF EXISTS 'root'@'{host}' IDENTIFIED BY '{password}'"));
            await DatabaseTools.ExecuteAsync(main.Root, main.Settings, sql + "; FLUSH PRIVILEGES");
        }
        catch (InvalidOperationException ex)
        {
            return Loc.T("Security.RootPasswordFailed", ex.Message);
        }

        // Saved before phpMyAdmin's file is touched: the panel must know the password whatever happens next.
        main.Settings.MySqlRootPassword = password;
        main.Settings.Save();
        main.Write(LogTag, "MySQL's root has a password now; it is saved under Config.", LogLevel.Ok);

        string config = Path.Combine(main.Root, "phpMyAdmin", "config.inc.php");
        try
        {
            if (File.Exists(config))
            {
                string text = FileTools.ReadText(config, out Encoding encoding);
                File.WriteAllText(config, WithPhpMyAdminPassword(text, password), encoding);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            main.Write(LogTag, "phpMyAdmin's config.inc.php couldn't be updated: " + ex.Message, LogLevel.Warn);
            return Loc.T("Security.RootPasswordSetButNotPhpMyAdmin", password);
        }
        return Loc.T("Security.RootPasswordSet", password);
    }

    /// <summary>Makes MySQL listen on this PC only (bind-address in my.ini) and restarts it when it runs.</summary>
    /// <param name="main">The panel.</param>
    /// <returns>What happened, in the user's language.</returns>
    public static async Task<string> LimitMySqlToThisPcAsync(MainViewModel main)
    {
        if (MockMachine.IsActive)
        {
            await Task.Delay(MockMachine.ActionDelay);
            return Loc.T("Security.MySqlLimited");
        }

        string ini = Path.Combine(main.Root, "mysql", "bin", "my.ini");
        try
        {
            string text = FileTools.ReadText(ini, out Encoding encoding);
            File.WriteAllText(ini, WithBindAddress(text), encoding);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Loc.T("Security.MyIniNotWritten", ex.Message);
        }

        main.Write(LogTag, "my.ini: bind-address=127.0.0.1, so MySQL answers this PC only.", LogLevel.Ok);
        bool isRestarted = main.FindModule("MySQL") is not { } mySql || await mySql.RestartForConfigChangeAsync();
        return Loc.T(isRestarted ? "Security.MySqlLimited" : "Security.MySqlLimitedRestartNeeded");
    }

    /// <summary>my.ini with the server bound to this PC.</summary>
    /// <param name="myIni">The file's text.</param>
    /// <returns>
    /// The text with <c>bind-address=127.0.0.1</c> in the [mysqld] section: an existing setting there is replaced,
    /// otherwise the line is added right under the section's heading. Text without that section is returned as
    /// it is.
    /// </returns>
    internal static string WithBindAddress(string myIni)
    {
        string lineBreak = FileTools.LineBreakOf(myIni);
        var lines = myIni.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        int section = lines.FindIndex(line => line.Trim().Equals("[mysqld]", StringComparison.OrdinalIgnoreCase));
        if (section < 0)
        {
            return myIni;
        }

        int next = lines.FindIndex(section + 1, line => line.TrimStart().StartsWith('['));
        int end = next < 0 ? lines.Count : next;
        int existing = lines.FindIndex(section + 1, end - section - 1, line => BindAddressLine().IsMatch(line));
        string setting = "bind-address=" + LocalAddress;
        if (existing >= 0)
        {
            lines[existing] = setting;
        }
        else
        {
            lines.Insert(section + 1, setting);
        }
        return string.Join(lineBreak, lines);
    }

    /// <summary>phpMyAdmin's config with root's password filled in.</summary>
    /// <param name="config">The text of <c>config.inc.php</c>.</param>
    /// <param name="password">The password; it holds no quote or backslash.</param>
    /// <returns>The text with the server's 'password' line set; unchanged when it has none.</returns>
    internal static string WithPhpMyAdminPassword(string config, string password) =>
        PhpMyAdminPassword().Replace(config, match => $"{match.Groups["before"].Value}'{password}';", 1);

    // An uncommented bind-address (or bind_address) setting.
    [GeneratedRegex(@"^\s*bind[-_]address\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex BindAddressLine();

    // $cfg['Servers'][$i]['password'] = '';  -- not 'controlpass', which belongs to phpMyAdmin's own user.
    [GeneratedRegex(@"(?<before>\$cfg\['Servers'\]\[\$i\]\['password'\]\s*=\s*)'[^']*';")]
    private static partial Regex PhpMyAdminPassword();
}
