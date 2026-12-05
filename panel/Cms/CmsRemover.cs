using System.Text.RegularExpressions;
using XamppControl.Core;
using XamppControl.Databases;
using XamppControl.Modules;
using XamppControl.Sites;
using XamppControl.Updates;
using XamppControl.ViewModels;

namespace XamppControl.Cms;

/// <summary>What deleting a site would remove, read from the site before the user is asked.</summary>
/// <param name="Host">The site's host name.</param>
/// <param name="Folder">The site's folder.</param>
/// <param name="CanDeleteFolder">
/// False when the folder is one the panel never deletes: a drive, the XAMPP folder, htdocs itself, or a folder
/// around them.
/// </param>
/// <param name="Database">The database the site's config names; null when there is none to drop.</param>
/// <param name="DatabaseUser">
/// The database user the site's config names; null for root, or when its name can't be used safely in a statement.
/// </param>
public sealed record CmsRemoval(
    string Host,
    string Folder,
    bool CanDeleteFolder,
    string? Database,
    string? DatabaseUser);

/// <summary>How deleting a site ended.</summary>
/// <param name="IsSuccess">True when everything that was to go is gone.</param>
/// <param name="Message">What was removed, or what stopped it and what is left.</param>
/// <param name="DumpFile">
/// The copy of the database saved before it was dropped; null when there was no database.
/// </param>
public sealed record CmsRemovalResult(bool IsSuccess, string Message, string? DumpFile);

/// <summary>
/// Deletes a site that runs a content management system: its database and database user, its address, and its folder.
/// </summary>
public static partial class CmsRemover
{
    private const string LogTag = "cms";

    private static readonly string[] _localHosts = ["localhost", "127.0.0.1", "::1"];

    // The server's own databases, and phpMyAdmin's: a config that names one of them never gets it dropped.
    private static readonly string[] _systemDatabases =
        ["mysql", "information_schema", "performance_schema", "sys", "phpmyadmin"];

    /// <summary>Reads what deleting a site would remove.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="site">The site.</param>
    /// <returns>
    /// The folder, and the database and user the system's own config file names. A site whose installer was never
    /// finished has no config file yet; then they come from the login notes the panel left in the folder.
    /// </returns>
    public static CmsRemoval Plan(string root, Site site)
    {
        (string? database, string? user) = DatabaseLogin(
            CmsDetector.Detect(site.Folder)?.System.Kind,
            relativeFile => ReadFile(Path.Combine(site.Folder, relativeFile)));

        // Root is never dropped, and a name that could break out of a statement is never put into one.
        bool isOwnUser = UsableName(user) is { } usable && !usable.Equals("root", StringComparison.OrdinalIgnoreCase);
        return new CmsRemoval(
            site.Host,
            site.Folder,
            CanDeleteFolder(site.Folder, root),
            IsDroppable(database) ? database : null,
            isOwnUser ? user : null);
    }

    /// <summary>A database or user name, when it is safe to write into a statement.</summary>
    /// <param name="name">The name a config file gave; null when it gave none.</param>
    /// <returns>The name when it holds only letters, digits and "_"; otherwise null.</returns>
    /// <summary>Whether a database named by a site's config may be dropped with the site.</summary>
    /// <param name="database">The name the config gave; null when it gave none.</param>
    /// <returns>False for no name, a name unsafe to put in a statement, and the server's own databases.</returns>
    internal static bool IsDroppable(string? database) =>
        UsableName(database) is { } name && !_systemDatabases.Contains(name, StringComparer.OrdinalIgnoreCase);

    private static string? UsableName(string? name) => name is not null && SafeName().IsMatch(name) ? name : null;

    /// <summary>Deletes a site after the user confirmed it.</summary>
    /// <param name="main">The panel; supplies the XAMPP folder, the settings and the log, and starts MySQL.</param>
    /// <param name="removal">What to remove, from <see cref="Plan"/>.</param>
    /// <param name="status">Receives a short progress line before each step.</param>
    /// <returns>
    /// Success when the database, the address and the folder are gone. A failure names the step that stopped it;
    /// the steps run in an order that leaves the files for last, so a failed delete never leaves a site without them.
    /// </returns>
    public static async Task<CmsRemovalResult> RemoveAsync(
        MainViewModel main,
        CmsRemoval removal,
        Action<string> status)
    {
        if (MockMachine.IsActive)
        {
            await Task.Delay(MockMachine.ActionDelay);
            return new CmsRemovalResult(true, Loc.T("Cms.Deleted", removal.Host), null);
        }

        string? dumpFile = null;
        try
        {
            if (removal.Database is { } database)
            {
                dumpFile = await DropDatabaseAsync(main, removal, database, status);
            }

            status(Loc.T("Cms.RemovingAddress", removal.Host));
            List<Site> remaining = main.Settings.Sites
                .Where(site => !site.Host.Equals(removal.Host, StringComparison.OrdinalIgnoreCase))
                .ToList();
            SiteSetupResult sites = await SiteSetup.ApplyAsync(main, remaining, _ => { });
            if (!sites.IsSuccess)
            {
                string leftover = Loc.T("Cms.AddressNotRemoved", removal.Host, sites.Message);
                return new CmsRemovalResult(false, leftover, dumpFile);
            }

            if (removal.CanDeleteFolder)
            {
                status(Loc.T("Cms.DeletingFolder", removal.Folder));
                await Task.Run(() =>
                {
                    // Drupal write-protects its settings folder; a read-only file would stop the delete.
                    FileTools.ClearReadOnly(removal.Folder);
                    FileTools.TryDelete(removal.Folder);
                });
                if (Directory.Exists(removal.Folder))
                {
                    return new CmsRemovalResult(false, Loc.T("Cms.FolderNotDeleted", removal.Folder), dumpFile);
                }
            }

            main.Write(LogTag, $"Deleted the site {removal.Host} (\"{removal.Folder}\").", LogLevel.Warn);
            string message = removal.CanDeleteFolder
                ? Loc.T("Cms.Deleted", removal.Host)
                : Loc.T("Cms.DeletedButFolderKept", removal.Host, removal.Folder);
            return new CmsRemovalResult(true, message, dumpFile);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // A refused statement, a failed dump or an unwritable config: the delete stops where it is and says so.
            main.Write(LogTag, $"Deleting {removal.Host} stopped: {ex.Message}", LogLevel.Error);
            return new CmsRemovalResult(false, Loc.T("Cms.DeleteStopped", ex.Message), dumpFile);
        }
    }

    /// <summary>Whether a database user was made for one database only, judged by its grants.</summary>
    /// <param name="grants">The output of SHOW GRANTS for the user.</param>
    /// <param name="database">The site's database.</param>
    /// <returns>
    /// True when every grant is either the bare right to connect or a grant on that database; false when the user
    /// can reach anything else, or has no grants at all.
    /// </returns>
    internal static bool IsUserOnlyFor(string grants, string database)
    {
        string[] lines = grants.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length > 0 && lines.All(line =>
        {
            Match grant = GrantLine().Match(line);
            if (!grant.Success)
            {
                return false;
            }

            // phpMyAdmin writes "_" in a database name as "\_"; both mean the same database.
            string target = grant.Groups["on"].Value.Replace("\\", "", StringComparison.Ordinal);
            bool isConnectOnly = grant.Groups["what"].Value == "USAGE" && target == "*.*";
            return isConnectOnly || target == $"`{database}`.*";
        });
    }

    /// <summary>Finds the database and its user in a site's files.</summary>
    /// <param name="kind">The system in the folder; null when it is none the panel knows.</param>
    /// <param name="read">Reads a file by its path below the site's folder; gives "" for a missing one.</param>
    /// <returns>The database and the user; each null when no file names it.</returns>
    internal static (string? Database, string? User) DatabaseLogin(CmsKind? kind, Func<string, string> read)
    {
        (string? database, string? user) = kind switch
        {
            CmsKind.WordPress => FromWordPress(read("wp-config.php")),
            CmsKind.Joomla => FromPattern(read("configuration.php"), JoomlaDatabase(), JoomlaUser()),
            CmsKind.Drupal => FromPattern(read(@"sites\default\settings.php"), DrupalDatabase(), DrupalUser()),
            _ => (null, null),
        };
        if (database is not null)
        {
            return (database, user);
        }

        // The notes the panel wrote when it set the site up: "Database    shop", "DB user     shop".
        return FromPattern(read(CmsInstaller.LoginFileName), NotedDatabase(), NotedUser());
    }

    private static (string? Database, string? User) FromWordPress(string config) =>
        (Setting(config, "DB_NAME"), Setting(config, "DB_USER"));

    // The last match counts: Drupal's settings.php is full of commented examples, and the real values come last.
    private static (string? Database, string? User) FromPattern(string text, Regex database, Regex user) =>
        (LastValue(database, text), LastValue(user, text));

    private static string? LastValue(Regex pattern, string text) =>
        pattern.Matches(text).LastOrDefault()?.Groups["value"].Value;

    /// <summary>Reads a define() from a wp-config.php.</summary>
    /// <param name="config">The file's text.</param>
    /// <param name="name">The constant, e.g. "DB_NAME".</param>
    /// <returns>Its value; null when the file doesn't define it as a plain string.</returns>
    internal static string? Setting(string config, string name)
    {
        Match match = Regex.Match(
            config,
            $@"^\s*define\(\s*['""]{Regex.Escape(name)}['""]\s*,\s*['""](?<value>[^'""]*)['""]\s*\)",
            RegexOptions.Multiline);
        return match.Success ? match.Groups["value"].Value : null;
    }

    /// <summary>Whether a site's folder may be deleted with everything in it.</summary>
    /// <param name="folder">The site's folder.</param>
    /// <param name="root">The XAMPP folder.</param>
    /// <returns>
    /// False for a drive's root, a folder directly under it, and any folder that is, or holds, the XAMPP folder or
    /// its htdocs.
    /// </returns>
    internal static bool CanDeleteFolder(string folder, string root)
    {
        if (!Path.IsPathFullyQualified(folder))
        {
            return false;
        }

        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (Path.GetDirectoryName(full) is not { } parent || Path.GetDirectoryName(parent) is null)
        {
            return false;
        }

        string xampp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string htdocs = Path.Combine(xampp, "htdocs");
        return !IsSameOrParentOf(full, xampp) && !IsSameOrParentOf(full, htdocs);
    }

    private static bool IsSameOrParentOf(string folder, string other) =>
        other.Equals(folder, StringComparison.OrdinalIgnoreCase)
        || other.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads one of the site's files.</summary>
    /// <param name="file">Full path of the file.</param>
    /// <returns>Its text; empty when it is missing or can't be read.</returns>
    private static string ReadFile(string file)
    {
        try
        {
            return File.Exists(file) ? File.ReadAllText(file) : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Without the file there is no database to name; the folder and the address can still go.
            return "";
        }
    }

    /// <summary>
    /// Saves a copy of the database, drops it, and drops its user when that user was only for this site.
    /// </summary>
    /// <param name="main">Supplies the XAMPP folder and the root login, and starts MySQL.</param>
    /// <param name="removal">Names the database user, when the site has one of its own.</param>
    /// <param name="database">The database to drop.</param>
    /// <param name="status">Receives a short progress line before each step.</param>
    /// <returns>The copy's file; null when the database was already gone.</returns>
    /// <exception cref="InvalidOperationException">
    /// MySQL didn't start, the copy failed, or a statement was refused.
    /// </exception>
    private static async Task<string?> DropDatabaseAsync(
        MainViewModel main,
        CmsRemoval removal,
        string database,
        Action<string> status)
    {
        await CmsInstaller.StartMySqlAsync(main);

        string exists = await DatabaseTools.QueryAsync(
            main.Root,
            main.Settings,
            $"SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name = '{database}'");
        string? dumpFile = null;
        if (exists.Trim() != "0")
        {
            // The copy comes first: if it can't be written, nothing is dropped.
            status(Loc.T("Cms.SavingCopy", database));
            dumpFile = await DatabaseTools.ExportAsync(
                main.Root,
                database,
                DatabaseTools.RootConnection(main.Settings),
                DatabaseTools.RootEnvironment(main.Settings));
            status(Loc.T("Cms.DroppingDatabase", database));
            await DatabaseTools.ExecuteAsync(main.Root, main.Settings, $"DROP DATABASE `{database}`");
            main.Write(LogTag, $"Dropped database {database}; a copy is in \"{dumpFile}\".", LogLevel.Warn);
        }

        if (removal.DatabaseUser is { } user && await IsUserOnlyForAsync(main, user, database))
        {
            string drops = string.Join("; ", _localHosts.Select(host => $"DROP USER IF EXISTS '{user}'@'{host}'"));
            await DatabaseTools.ExecuteAsync(main.Root, main.Settings, drops);
            main.Write(LogTag, $"Dropped database user {user}.", LogLevel.Warn);
        }
        return dumpFile;
    }

    /// <summary>Asks the server whether a user was made for one database only.</summary>
    /// <param name="main">Supplies the XAMPP folder and the root login.</param>
    /// <param name="user">The database user.</param>
    /// <param name="database">The site's database.</param>
    /// <returns>
    /// True when its grants reach that database and nothing else; false also when they can't be read.
    /// </returns>
    private static async Task<bool> IsUserOnlyForAsync(MainViewModel main, string user, string database)
    {
        try
        {
            string grants = await DatabaseTools.QueryAsync(
                main.Root,
                main.Settings,
                $"SHOW GRANTS FOR '{user}'@'localhost'");
            return IsUserOnlyFor(grants, database);
        }
        catch (InvalidOperationException)
        {
            // No such user, or its grants can't be read: it is left alone.
            return false;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9_]{1,64}$")]
    private static partial Regex SafeName();

    [GeneratedRegex(@"^\s*public\s+\$db\s*=\s*'(?<value>[^']*)'", RegexOptions.Multiline)]
    private static partial Regex JoomlaDatabase();

    [GeneratedRegex(@"^\s*public\s+\$user\s*=\s*'(?<value>[^']*)'", RegexOptions.Multiline)]
    private static partial Regex JoomlaUser();

    [GeneratedRegex(@"^\s*'database'\s*=>\s*'(?<value>[^']*)'", RegexOptions.Multiline)]
    private static partial Regex DrupalDatabase();

    [GeneratedRegex(@"^\s*'username'\s*=>\s*'(?<value>[^']*)'", RegexOptions.Multiline)]
    private static partial Regex DrupalUser();

    [GeneratedRegex(@"^Database\s+(?<value>\S+)", RegexOptions.Multiline)]
    private static partial Regex NotedDatabase();

    [GeneratedRegex(@"^DB user\s+(?<value>\S+)", RegexOptions.Multiline)]
    private static partial Regex NotedUser();

    [GeneratedRegex(@"^GRANT (?<what>.+?) ON (?<on>\S+) TO ")]
    private static partial Regex GrantLine();
}
