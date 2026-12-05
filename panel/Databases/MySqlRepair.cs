using System.Text.RegularExpressions;
using XamppControl.Cms;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.Updates;
using XamppControl.ViewModels;

namespace XamppControl.Databases;

/// <summary>How a repair attempt ended.</summary>
public enum MySqlRepairOutcome
{
    /// <summary>MySQL starts again.</summary>
    Repaired,

    /// <summary>The step was done, but MySQL still doesn't start; the next, deeper step may help.</summary>
    StillFailing,

    /// <summary>The step could not be done; nothing was changed, or the change was put back.</summary>
    Failed,
}

/// <summary>The result of a repair step.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Message">What happened, in the user's language.</param>
/// <param name="SavedFolder">Where the files the step replaced were kept; null when it replaced none.</param>
public sealed record MySqlRepairResult(MySqlRepairOutcome Outcome, string Message, string? SavedFolder);

/// <summary>
/// Repairs a MySQL that "shut down unexpectedly", XAMPP's best-known problem. Two steps, the gentle one first:
/// <see cref="ResetLogsAsync"/> sets aside the Aria log files a crash leaves unusable, which keeps everything;
/// <see cref="RestoreSystemTablesAsync"/> brings the server's own tables back from <c>mysql\backup</c> and keeps
/// the user's databases, which resets the database users. Nothing is deleted: what a step replaces is moved to
/// a dated folder beside the data.
/// </summary>
public static partial class MySqlRepair
{
    private const string LogTag = "mysql";
    private const string MySqlModule = "MySQL";
    private const int StartTries = 24;

    private static readonly TimeSpan _startPause = TimeSpan.FromMilliseconds(500);

    // The server's own databases: they come from mysql\backup; every other folder is a database to keep.
    private static readonly string[] _systemFolders = ["mysql", "performance_schema"];

    private static readonly string[] _localHosts = ["localhost", "127.0.0.1", "::1"];

    // Lines of mysql_error.log that mean the data, not the configuration, stops the server.
    private static readonly string[] _damageMarkers =
    [
        "Aria recovery failed",
        "Plugin 'Aria' init function returned error",
        "aria_log_control",
        "Can't open and lock privilege tables",
        "Could not open mysql.plugin table",
        "Table '.\\mysql\\",
        "Table 'mysql.",
        "is marked as crashed",
        "Incorrect file format",
        "Unknown/unsupported storage engine: InnoDB",
        "Plugin 'InnoDB' init function returned error",
    ];

    /// <summary>Finds the line of MySQL's error log that says its data is damaged.</summary>
    /// <param name="logLines">The last lines of <c>mysql_error.log</c>, oldest first.</param>
    /// <returns>
    /// The newest error line that names damaged tables or logs; null when the lines show none, as with a port in
    /// use or a mistake in my.ini.
    /// </returns>
    public static string? FindDamage(IEnumerable<string> logLines) =>
        logLines.LastOrDefault(line =>
            line.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase)
            && _damageMarkers.Any(marker => line.Contains(marker, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether the XAMPP folder has what the deeper repair step restores from.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <returns>True when <c>mysql\backup</c> holds the server's own tables.</returns>
    public static bool HasBackup(string root) =>
        MockMachine.IsActive || Directory.Exists(Path.Combine(root, "mysql", "backup", "mysql"));

    /// <summary>The gentle step: sets the Aria log files aside and starts MySQL.</summary>
    /// <param name="main">The panel, which owns the MySQL module.</param>
    /// <param name="status">Receives a line for each stage.</param>
    /// <returns>
    /// <see cref="MySqlRepairOutcome.Repaired"/> when MySQL starts; <see cref="MySqlRepairOutcome.StillFailing"/>
    /// when it doesn't, with the files kept in the saved folder.
    /// </returns>
    public static async Task<MySqlRepairResult> ResetLogsAsync(MainViewModel main, Action<string> status)
    {
        if (MockMachine.IsActive)
        {
            await Task.Delay(MockMachine.ActionDelay);
            return new MySqlRepairResult(MySqlRepairOutcome.StillFailing, Loc.T("Repair.StillFailing"), null);
        }
        if (FindStopper(main, out ModuleViewModel? mySql) is { } stopper)
        {
            return Failed(stopper);
        }
        if (mySql is null)
        {
            return Failed(Loc.T("NewSite.MySqlMissing"));
        }

        string data = DataFolder(main.Root);
        string saved = Path.Combine(main.Root, "mysql", "repair-" + FileTools.Stamp());
        try
        {
            status(Loc.T("Repair.SettingLogsAside"));
            int moved = await Task.Run(() => MoveAriaLogs(data, saved));
            main.Write(LogTag, $"Repair: set {moved} Aria log file(s) aside in \"{saved}\".", LogLevel.Warn);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Failed(Loc.T("Repair.FilesInUse", ex.Message));
        }

        status(Loc.T("Repair.Starting"));
        if (await StartsAsync(main, mySql))
        {
            main.Write(LogTag, "Repair: MySQL starts again.", LogLevel.Ok);
            return new MySqlRepairResult(MySqlRepairOutcome.Repaired, Loc.T("Repair.RepairedLogs"), saved);
        }
        return new MySqlRepairResult(MySqlRepairOutcome.StillFailing, Loc.T("Repair.StillFailing"), saved);
    }

    /// <summary>
    /// The deeper step: moves the data folder aside, starts from <c>mysql\backup</c>, and copies every database
    /// and the shared InnoDB file back in. Afterwards root's password and the logins of the CMS sites are set
    /// again from what the panel and the sites' own config files know.
    /// </summary>
    /// <param name="main">The panel, which owns the MySQL module and the sites.</param>
    /// <param name="status">Receives a line for each stage.</param>
    /// <returns>The outcome; the old data folder is kept whole in the saved folder either way.</returns>
    public static async Task<MySqlRepairResult> RestoreSystemTablesAsync(MainViewModel main, Action<string> status)
    {
        if (MockMachine.IsActive)
        {
            await Task.Delay(MockMachine.ActionDelay);
            return new MySqlRepairResult(MySqlRepairOutcome.Repaired, Loc.T("Repair.RepairedTables", 2), null);
        }
        if (FindStopper(main, out ModuleViewModel? mySql) is { } stopper)
        {
            return Failed(stopper);
        }
        if (mySql is null)
        {
            return Failed(Loc.T("NewSite.MySqlMissing"));
        }
        if (!HasBackup(main.Root))
        {
            return Failed(Loc.T("Repair.NoBackup"));
        }

        string data = DataFolder(main.Root);
        string backup = Path.Combine(main.Root, "mysql", "backup");
        string saved = Path.Combine(main.Root, "mysql", "data-before-repair-" + FileTools.Stamp());
        try
        {
            status(Loc.T("Repair.RestoringTables"));
            await Task.Run(() => RestoreSystemTables(data, backup, saved));
            main.Write(LogTag, $"Repair: system tables restored; the old data folder is \"{saved}\".", LogLevel.Warn);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Failed(Loc.T("Repair.FilesInUse", ex.Message));
        }

        status(Loc.T("Repair.Starting"));
        if (!await StartsAsync(main, mySql))
        {
            string stillFailing = Loc.T("Repair.StillFailingAfterRestore");
            return new MySqlRepairResult(MySqlRepairOutcome.StillFailing, stillFailing, saved);
        }

        status(Loc.T("Repair.RestoringLogins"));
        int logins = await RestoreLoginsAsync(main);
        main.Write(LogTag, $"Repair: MySQL starts again; {logins} site login(s) set again.", LogLevel.Ok);
        return new MySqlRepairResult(MySqlRepairOutcome.Repaired, Loc.T("Repair.RepairedTables", logins), saved);
    }

    /// <summary>Moves the Aria log files out of the data folder; MySQL writes new ones when it starts.</summary>
    /// <param name="data">The data folder.</param>
    /// <param name="saved">The folder that receives them; created when a file is moved.</param>
    /// <returns>How many files were moved.</returns>
    internal static int MoveAriaLogs(string data, string saved)
    {
        string[] files = [.. Directory.GetFiles(data, "aria_log.*"), .. Directory.GetFiles(data, "aria_log_control")];
        foreach (string file in files)
        {
            Directory.CreateDirectory(saved);
            File.Move(file, Path.Combine(saved, Path.GetFileName(file)), overwrite: true);
        }
        return files.Length;
    }

    /// <summary>
    /// Replaces the data folder with <c>mysql\backup</c> plus the user's databases and the shared InnoDB file from
    /// the old one. When anything fails halfway the old folder is put back.
    /// </summary>
    /// <param name="data">The data folder.</param>
    /// <param name="backup">XAMPP's <c>mysql\backup</c> folder: a data folder as installed.</param>
    /// <param name="saved">Where the old data folder is moved to, whole.</param>
    internal static void RestoreSystemTables(string data, string backup, string saved)
    {
        Directory.Move(data, saved);
        try
        {
            FileTools.CopyDirectory(backup, data);
            foreach (string folder in Directory.GetDirectories(saved))
            {
                string name = Path.GetFileName(folder);
                if (_systemFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                // A database the backup has too (phpmyadmin, test) is taken from the old data: its tables belong
                // to the old shared InnoDB file, which is copied below.
                string target = Path.Combine(data, name);
                if (Directory.Exists(target))
                {
                    Directory.Delete(target, recursive: true);
                }
                FileTools.CopyDirectory(folder, target);
            }

            string sharedFile = Path.Combine(saved, "ibdata1");
            if (File.Exists(sharedFile))
            {
                File.Copy(sharedFile, Path.Combine(data, "ibdata1"), overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileTools.TryDelete(data);
            Directory.Move(saved, data);
            throw;
        }
    }

    /// <summary>Reads the database login a CMS site uses from its config, or from the panel's notes.</summary>
    /// <param name="kind">The system in the site's folder; null when none was recognized.</param>
    /// <param name="read">Returns the text of a file in the site's folder by relative path; empty when missing.</param>
    /// <returns>
    /// The database, its user and the password; null when one is missing, the user is root, or a value has
    /// characters that are not safe to put in a statement.
    /// </returns>
    internal static (string Database, string User, string Password)? SiteLogin(CmsKind? kind, Func<string, string> read)
    {
        (string? database, string? user) = CmsRemover.DatabaseLogin(kind, read);
        string? password = kind switch
        {
            CmsKind.WordPress => CmsRemover.Setting(read("wp-config.php"), "DB_PASSWORD"),
            CmsKind.Joomla => Last(JoomlaPassword(), read("configuration.php")),
            CmsKind.Drupal => Last(DrupalPassword(), read(@"sites\default\settings.php")),
            _ => null,
        };
        password ??= Last(NotedPassword(), read(CmsInstaller.LoginFileName));

        bool isUsable = CmsRemover.IsDroppable(database)
            && user is not null
            && SafeName().IsMatch(user)
            && !user.Equals("root", StringComparison.OrdinalIgnoreCase)
            && password is not null
            && SafePassword().IsMatch(password);
        return isUsable ? (database!, user!, password!) : null;
    }

    private static string? Last(Regex pattern, string text) =>
        pattern.Matches(text).LastOrDefault()?.Groups["value"].Value;

    private static MySqlRepairResult Failed(string message) => new(MySqlRepairOutcome.Failed, message, null);

    private static string DataFolder(string root) => Path.Combine(root, "mysql", "data");

    /// <summary>What stands in the way of a repair.</summary>
    /// <param name="main">The panel.</param>
    /// <param name="mySql">Receives the MySQL module when it is installed.</param>
    /// <returns>The reason in the user's language; null when a repair can go ahead.</returns>
    private static string? FindStopper(MainViewModel main, out ModuleViewModel? mySql)
    {
        mySql = main.FindModule(MySqlModule);
        if (mySql is not { IsInstalled: true })
        {
            return Loc.T("NewSite.MySqlMissing");
        }
        if (mySql.IsRunning || IsListening(main.Settings.Services.MySqlPort))
        {
            return Loc.T("Repair.MySqlRuns");
        }
        return Directory.Exists(DataFolder(main.Root)) ? null : Loc.T("Repair.NoDataFolder");
    }

    /// <summary>Starts MySQL and waits until it listens on its port.</summary>
    /// <param name="main">Supplies the port.</param>
    /// <param name="mySql">The MySQL module.</param>
    /// <returns>True when the server accepts connections within twelve seconds.</returns>
    private static async Task<bool> StartsAsync(MainViewModel main, ModuleViewModel mySql)
    {
        await mySql.StartIfStoppedAsync();
        for (int attempt = 0; attempt < StartTries; attempt++)
        {
            if (IsListening(main.Settings.Services.MySqlPort))
            {
                return true;
            }
            await Task.Delay(_startPause);
        }
        return false;
    }

    private static bool IsListening(int port) => PortTable.ListAll().Any(listener => listener.Port == port);

    /// <summary>
    /// Sets root's password and the CMS sites' database logins again; the restored system tables know neither.
    /// </summary>
    /// <param name="main">Supplies the saved root password and the sites.</param>
    /// <returns>How many site logins were created.</returns>
    private static async Task<int> RestoreLoginsAsync(MainViewModel main)
    {
        // The restored server has root without a password, so the statements log in that way.
        AppSettings blank = main.Settings.Clone();
        blank.MySqlRootPassword = null;

        int restored = 0;
        foreach (Site site in main.Settings.Sites)
        {
            (string Database, string User, string Password)? login = SiteLogin(
                CmsDetector.Detect(site.Folder)?.System.Kind,
                relativeFile => ReadFile(Path.Combine(site.Folder, relativeFile)));
            if (login is not { } found)
            {
                continue;
            }

            try
            {
                string sql = CmsInstaller.CreateUserSql(found.User, found.Password, found.Database);
                await DatabaseTools.ExecuteAsync(main.Root, blank, sql);
                restored++;
            }
            catch (InvalidOperationException ex)
            {
                string reason = $"Repair: the login of {site.Host} couldn't be set again: {ex.Message}";
                main.Write(LogTag, reason, LogLevel.Warn);
            }
        }

        if (main.Settings.MySqlRootPassword is { Length: > 0 } rootPassword)
        {
            await RestoreRootPasswordAsync(main, blank, rootPassword);
        }
        return restored;
    }

    private static async Task RestoreRootPasswordAsync(MainViewModel main, AppSettings blank, string rootPassword)
    {
        if (!SafePassword().IsMatch(rootPassword))
        {
            main.Write(
                LogTag,
                "Repair: root has no password now. Set it again in phpMyAdmin, or clear it under Config.",
                LogLevel.Warn);
            return;
        }

        try
        {
            string sql = string.Join(
                "; ",
                _localHosts.Select(host => $"ALTER USER IF EXISTS 'root'@'{host}' IDENTIFIED BY '{rootPassword}'"));
            await DatabaseTools.ExecuteAsync(main.Root, blank, sql);
        }
        catch (InvalidOperationException ex)
        {
            main.Write(LogTag, "Repair: root's password couldn't be set again: " + ex.Message, LogLevel.Warn);
        }
    }

    private static string ReadFile(string file)
    {
        try
        {
            return File.Exists(file) ? File.ReadAllText(file) : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // A config that can't be read only means that site's login is not set again.
            return "";
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9_]{1,64}$")]
    private static partial Regex SafeName();

    // What a statement on the command line carries unchanged: no quotes, backslashes, spaces or percent signs.
    [GeneratedRegex(@"^[A-Za-z0-9_\-.!@#*+=,:~]{1,64}$")]
    private static partial Regex SafePassword();

    [GeneratedRegex(@"^\s*public\s+\$password\s*=\s*'(?<value>[^']*)'", RegexOptions.Multiline)]
    private static partial Regex JoomlaPassword();

    [GeneratedRegex(@"^\s*'password'\s*=>\s*'(?<value>[^']*)'", RegexOptions.Multiline)]
    private static partial Regex DrupalPassword();

    [GeneratedRegex(@"^DB password\s+(?<value>\S+)", RegexOptions.Multiline)]
    private static partial Regex NotedPassword();
}
