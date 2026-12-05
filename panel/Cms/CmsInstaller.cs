using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using XamppControl.Core;
using XamppControl.Databases;
using XamppControl.Modules;
using XamppControl.Sites;
using XamppControl.Updates;
using XamppControl.ViewModels;

namespace XamppControl.Cms;

/// <summary>Everything the New site window collected.</summary>
public sealed record CmsPlan
{
    /// <summary>The system to set up.</summary>
    public required CmsSystem System { get; init; }

    /// <summary>The site's host name, such as shop.test.</summary>
    public required string Host { get; init; }

    /// <summary>The site title WordPress shows.</summary>
    public required string Title { get; init; }

    /// <summary>Full path of the folder WordPress is unpacked into; it must not exist yet, or be empty.</summary>
    public required string Folder { get; init; }

    /// <summary>The version to install.</summary>
    public required CmsRelease Release { get; init; }

    /// <summary>The language to install it in.</summary>
    public required WordPressLanguage Language { get; init; }

    /// <summary>The database to create.</summary>
    public required string Database { get; init; }

    /// <summary>The database user to create for the site; null makes the site connect as root.</summary>
    public string? DatabaseUser { get; init; }

    /// <summary>The prefix of WordPress's tables, usually "wp_".</summary>
    public required string TablePrefix { get; init; }

    /// <summary>The WordPress administrator's user name.</summary>
    public required string AdminUser { get; init; }

    /// <summary>The WordPress administrator's email address.</summary>
    public required string AdminEmail { get; init; }

    /// <summary>The WordPress administrator's password.</summary>
    public required string AdminPassword { get; init; }

    /// <summary>True turns WP_DEBUG and the debug log on in wp-config.php.</summary>
    public bool IsDebug { get; init; }
}

/// <summary>The steps of an install, in the order they run and the window lists them.</summary>
public enum CmsStep
{
    /// <summary>Download the zip and check it.</summary>
    Download,

    /// <summary>Unpack it into the site's folder.</summary>
    Unpack,

    /// <summary>Create the database.</summary>
    CreateDatabase,

    /// <summary>Create the site's own database user.</summary>
    CreateUser,

    /// <summary>Write wp-config.php.</summary>
    WriteConfig,

    /// <summary>Run WordPress's own installer.</summary>
    Install,

    /// <summary>Add the site to Apache, the hosts file and the certificate.</summary>
    AddSite,

    /// <summary>Start or restart Apache.</summary>
    RestartApache,
}

/// <summary>How an install ended.</summary>
/// <param name="IsSuccess">True when the site is set up; false when a step failed and was undone.</param>
/// <param name="Error">Why it failed; null on success.</param>
/// <param name="Warning">
/// What needs a look although the site is set up, such as an address that couldn't be added; null when all is well.
/// </param>
/// <param name="Version">The version WordPress reports after its install; otherwise the planned one.</param>
/// <param name="SiteUrl">The site's address with a trailing slash.</param>
/// <param name="DatabaseUser">The user the site connects as.</param>
/// <param name="DatabasePassword">That user's password.</param>
/// <param name="LoginFile">The file the logins were saved to; null when it couldn't be written.</param>
public sealed record CmsInstallResult(
    bool IsSuccess,
    string? Error,
    string? Warning,
    string Version,
    string SiteUrl,
    string DatabaseUser,
    string DatabasePassword,
    string? LoginFile);

/// <summary>
/// Sets up a site the way it is done by hand: download, unpack, create the database and its user, and add the
/// address to Apache. For WordPress it also writes wp-config.php and runs WordPress's installer; the other systems
/// are finished in their own installer.
/// </summary>
public static partial class CmsInstaller
{
    /// <summary>
    /// The file in the site's folder that keeps the logins; a rule in .htaccess keeps browsers out of it.
    /// </summary>
    public const string LoginFileName = ".local-login.txt";

    private const string LogTag = "cms";

    // What every system here recommends for a new database: full Unicode, with a sensible sort order.
    private const string DatabaseCharset = "utf8mb4";
    private const string DatabaseCollation = "utf8mb4_unicode_520_ci";
    // A MySQL that was just started is asked this often before the setup goes on regardless.
    private const int MySqlStartTries = 20;

    private const string MySqlModule = "MySQL";
    private const string ApacheModule = "Apache";

    // Generated passwords use letters and digits plus these two, so they survive a command line, SQL and PHP unescaped.
    private const string PasswordCharacters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789-_";
    private const int PasswordLength = 20;

    // WordPress's secret keys may hold anything but a quote or a backslash, which would end the PHP string.
    private const string SaltCharacters =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!@#$%^&*()-_[]{}<>~+=,.;:/?|";
    private const int SaltLength = 64;

    // How long to wait between two of those tries.
    private static readonly TimeSpan _mySqlStartPause = TimeSpan.FromMilliseconds(500);

    // The hosts a local connection can appear to come from; the site's user is created for each.
    private static readonly string[] _localHosts = ["localhost", "127.0.0.1", "::1"];

    private static readonly string[] _saltNames =
    [
        "AUTH_KEY", "SECURE_AUTH_KEY", "LOGGED_IN_KEY", "NONCE_KEY",
        "AUTH_SALT", "SECURE_AUTH_SALT", "LOGGED_IN_SALT", "NONCE_SALT",
    ];

    /// <summary>A new random password for a database user or as a suggestion for the administrator.</summary>
    /// <returns>
    /// <see cref="PasswordLength"/> characters from letters, digits, "-" and "_", without look-alikes.
    /// </returns>
    public static string NewPassword() => RandomNumberGenerator.GetString(PasswordCharacters, PasswordLength);

    /// <summary>Checks a plan before anything is downloaded or created.</summary>
    /// <param name="plan">The plan as typed.</param>
    /// <param name="existingSites">The sites the panel already serves.</param>
    /// <returns>The first problem as a sentence; null when the plan can be carried out.</returns>
    public static string? FindProblem(CmsPlan plan, IReadOnlyList<Site> existingSites)
    {
        var site = new Site { Host = plan.Host, Folder = plan.Folder, UseHttps = true };
        if (SiteSetup.FindProblem([site]) is { } siteProblem)
        {
            return siteProblem;
        }
        if (existingSites.Any(existing => existing.Host.Equals(plan.Host, StringComparison.OrdinalIgnoreCase)))
        {
            return Loc.T("NewSite.SiteExists", plan.Host);
        }
        bool hasFiles = !MockMachine.IsActive
            && Directory.Exists(plan.Folder)
            && Directory.EnumerateFileSystemEntries(plan.Folder).Any();
        if (hasFiles)
        {
            return Loc.T("NewSite.FolderNotEmpty", plan.Folder);
        }
        if (!DatabaseName().IsMatch(plan.Database))
        {
            return Loc.T("NewSite.BadDatabaseName");
        }
        if (plan.DatabaseUser is { } user && !DatabaseUserName().IsMatch(user))
        {
            return Loc.T("NewSite.BadDatabaseUser");
        }
        if (!plan.System.IsInstalledByPanel)
        {
            // The system's own installer asks for the table prefix and the login.
            return null;
        }
        if (!TablePrefix().IsMatch(plan.TablePrefix))
        {
            return Loc.T("NewSite.BadTablePrefix");
        }
        if (plan.AdminUser.Trim().Length == 0 || plan.AdminPassword.Length == 0)
        {
            return Loc.T("NewSite.LoginNeeded");
        }
        return plan.AdminEmail.Contains('@', StringComparison.Ordinal) ? null : Loc.T("NewSite.BadEmail");
    }

    /// <summary>Carries out a plan that passed <see cref="FindProblem"/>.</summary>
    /// <param name="main">
    /// The panel; supplies the XAMPP folder, the settings and the log, and starts the servers.
    /// </param>
    /// <param name="plan">What to install and where.</param>
    /// <param name="report">
    /// Called when a step starts (detail null) and again when it is done (detail says what it did).
    /// </param>
    /// <param name="ct">Cancels the download; later steps run to their end so nothing is left half made.</param>
    /// <returns>
    /// Success when WordPress is installed, with a warning when the address couldn't be added. A failure when a step
    /// before that failed; the folder, the database and the user it had made are removed again.
    /// </returns>
    public static async Task<CmsInstallResult> InstallAsync(
        MainViewModel main,
        CmsPlan plan,
        Action<CmsStep, string?> report,
        CancellationToken ct = default)
    {
        string siteUrl = SiteUrl(plan.Host, main.Settings.Services.ApacheSslPort);
        string databaseUser = plan.DatabaseUser ?? "root";
        string databasePassword = plan.DatabaseUser is null ? main.Settings.MySqlRootPassword ?? "" : NewPassword();
        if (MockMachine.IsActive)
        {
            await MockMachine.PlayCmsSetupAsync(report);
            return new CmsInstallResult(
                true, null, null, plan.Release.Version, siteUrl, databaseUser, databasePassword,
                Path.Combine(plan.Folder, LoginFileName));
        }

        var undo = new Undo(main, plan);
        try
        {
            await StartMySqlAsync(main);
            await CheckDatabaseIsFreeAsync(main, plan);

            await FetchFilesAsync(plan, undo, report, ct);
            await CreateDatabaseAsync(main, plan, databasePassword, undo, report);

            string databaseHost = DatabaseHost(main.Settings.Services.MySqlPort);
            string version = plan.Release.Version;
            if (plan.System.IsInstalledByPanel)
            {
                version = await InstallWordPressAsync(
                    main.Root,
                    plan,
                    databaseUser,
                    databasePassword,
                    databaseHost,
                    siteUrl,
                    report);
            }

            // From here on the site exists. A problem with the address is reported, not undone.
            string? loginFile = WriteLoginFile(plan, siteUrl, databaseUser, databasePassword, databaseHost);
            string? warning = await AddSiteAsync(main, plan, report);
            string outcome = plan.System.IsInstalledByPanel ? "is installed" : "is ready for its installer";
            main.Write(
                LogTag,
                $"{plan.System.Name} {version} {outcome} at {siteUrl} (\"{plan.Folder}\").",
                LogLevel.Ok);
            return new CmsInstallResult(
                true,
                null,
                warning,
                version,
                siteUrl,
                databaseUser,
                databasePassword,
                loginFile);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Anything can fail between a download and a database server; whatever it was, the half-made site is
            // removed and the window says why.
            main.Write(LogTag, $"Setting up {plan.System.Name} at {plan.Host} failed: {ex.Message}", LogLevel.Error);
            await undo.RunAsync();
            string reason = ex is OperationCanceledException ? Loc.T("NewSite.Canceled") : ex.Message;
            return new CmsInstallResult(false, reason, null, plan.Release.Version, siteUrl, databaseUser, "", null);
        }
    }

    /// <summary>The site's address over HTTPS.</summary>
    /// <param name="host">The host name.</param>
    /// <param name="httpsPort">Apache's HTTPS port; left out of the address when it is 443.</param>
    /// <returns>The address with a trailing slash.</returns>
    internal static string SiteUrl(string host, int httpsPort) =>
        httpsPort == 443 ? $"https://{host}/" : $"https://{host}:{httpsPort}/";

    /// <summary>The DB_HOST value for wp-config.php.</summary>
    /// <param name="port">MySQL's port; left out when it is 3306.</param>
    /// <returns>"localhost", or "localhost:3307".</returns>
    internal static string DatabaseHost(int port) => port == 3306 ? "localhost" : $"localhost:{port}";

    /// <summary>The statements that create the site's database user.</summary>
    /// <param name="user">The user name, already checked to hold only letters, digits and "_".</param>
    /// <param name="password">A generated password.</param>
    /// <param name="database">The database the user may use, already checked the same way.</param>
    /// <returns>CREATE USER and GRANT for every local host name, in one string.</returns>
    internal static string CreateUserSql(string user, string password, string database)
    {
        var sql = new StringBuilder();
        foreach (string host in _localHosts)
        {
            sql.Append($"CREATE USER '{user}'@'{host}' IDENTIFIED BY '{password}'; ");
            sql.Append($"GRANT ALL PRIVILEGES ON `{database}`.* TO '{user}'@'{host}'; ");
        }
        sql.Append("FLUSH PRIVILEGES");
        return sql.ToString();
    }

    /// <summary>Turns wp-config-sample.php into the site's wp-config.php.</summary>
    /// <param name="sample">The text of wp-config-sample.php.</param>
    /// <param name="plan">Supplies the database name, the table prefix and the debug switch.</param>
    /// <param name="databaseUser">The user the site connects as.</param>
    /// <param name="databasePassword">That user's password.</param>
    /// <param name="databaseHost">The DB_HOST value.</param>
    /// <returns>
    /// The sample with the database login, utf8mb4, eight fresh secret keys, the table prefix and the debug switch
    /// filled in; every other line is kept as it was.
    /// </returns>
    internal static string BuildConfig(
        string sample,
        CmsPlan plan,
        string databaseUser,
        string databasePassword,
        string databaseHost)
    {
        var values = new Dictionary<string, string>
        {
            ["DB_NAME"] = PhpString(plan.Database),
            ["DB_USER"] = PhpString(databaseUser),
            ["DB_PASSWORD"] = PhpString(databasePassword),
            ["DB_HOST"] = PhpString(databaseHost),
            ["DB_CHARSET"] = PhpString(DatabaseCharset),
            ["WP_DEBUG"] = plan.IsDebug ? "true" : "false",
        };
        foreach (string salt in _saltNames)
        {
            values[salt] = PhpString(RandomNumberGenerator.GetString(SaltCharacters, SaltLength));
        }

        string lineBreak = FileTools.LineBreakOf(sample);
        var config = new StringBuilder();
        foreach (string line in sample.Split('\n'))
        {
            string text = line.TrimEnd('\r');
            Match define = DefineLine().Match(text);
            if (define.Success && values.TryGetValue(define.Groups["name"].Value, out string? value))
            {
                text = $"define( '{define.Groups["name"].Value}', {value} );";
                if (define.Groups["name"].Value == "WP_DEBUG" && plan.IsDebug)
                {
                    // Errors go to wp-content/debug.log as well, where they survive a page reload.
                    text += $"{lineBreak}define( 'WP_DEBUG_LOG', true );";
                }
            }
            else if (TablePrefixLine().IsMatch(text))
            {
                text = $"$table_prefix = {PhpString(plan.TablePrefix)};";
            }
            config.Append(text).Append(lineBreak);
        }
        return config.ToString().TrimEnd('\r', '\n') + lineBreak;
    }

    /// <summary>A text as a PHP single-quoted string.</summary>
    /// <param name="text">Any text.</param>
    /// <returns>The text in single quotes, with backslashes and single quotes escaped.</returns>
    internal static string PhpString(string text) =>
        "'" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal) + "'";

    /// <summary>Downloads the system and unpacks it into the site's folder.</summary>
    /// <param name="plan">What to download and where to unpack it.</param>
    /// <param name="undo">Told that the folder now holds files, so a later failure removes them.</param>
    /// <param name="report">Receives the Download and Unpack steps.</param>
    /// <param name="ct">Cancels the download and the unpacking.</param>
    /// <returns>A task that completes when the folder holds the system's files.</returns>
    private static async Task FetchFilesAsync(
        CmsPlan plan,
        Undo undo,
        Action<CmsStep, string?> report,
        CancellationToken ct)
    {
        report(CmsStep.Download, null);
        (string zip, string? languageZip, string downloaded) = await DownloadAsync(plan, ct);
        report(CmsStep.Download, downloaded);

        report(CmsStep.Unpack, null);
        undo.HasCreatedFolder = !Directory.Exists(plan.Folder);
        undo.HasFilledFolder = true;
        int fileCount = await Task.Run(() => Unpack(zip, languageZip, plan), ct);
        report(CmsStep.Unpack, Loc.Plural("NewSite.FilesUnpacked", fileCount));
    }

    /// <summary>Creates the site's database, and its own user when the plan asks for one.</summary>
    /// <param name="main">Supplies the XAMPP folder and the root login.</param>
    /// <param name="plan">Names the database and the user; a null user means the site connects as root.</param>
    /// <param name="userPassword">The password for the new user; unused when the site connects as root.</param>
    /// <param name="undo">Told what was created, so a later failure removes it.</param>
    /// <param name="report">Receives the CreateDatabase and CreateUser steps.</param>
    /// <returns>A task that completes when the database and the user exist.</returns>
    /// <exception cref="InvalidOperationException">The server refused a statement.</exception>
    private static async Task CreateDatabaseAsync(
        MainViewModel main,
        CmsPlan plan,
        string userPassword,
        Undo undo,
        Action<CmsStep, string?> report)
    {
        report(CmsStep.CreateDatabase, null);
        await DatabaseTools.ExecuteAsync(
            main.Root,
            main.Settings,
            $"CREATE DATABASE `{plan.Database}` CHARACTER SET {DatabaseCharset} COLLATE {DatabaseCollation}");
        undo.HasDatabase = true;
        report(CmsStep.CreateDatabase, DatabaseCollation);

        report(CmsStep.CreateUser, null);
        if (plan.DatabaseUser is not { } user)
        {
            report(CmsStep.CreateUser, Loc.T("NewSite.ConnectsAsRoot"));
            return;
        }

        // Marked before the statements run: they create the user once per local host name, and a failure
        // halfway must still remove the ones already made. The check before the setup found no such user.
        undo.HasUser = true;
        string createUser = CreateUserSql(user, userPassword, plan.Database);
        await DatabaseTools.ExecuteAsync(main.Root, main.Settings, createUser);
        report(CmsStep.CreateUser, Loc.T("NewSite.UserCreated", plan.Database));
    }

    /// <summary>Writes wp-config.php and runs WordPress's own installer.</summary>
    /// <param name="root">The XAMPP folder, for its PHP.</param>
    /// <param name="plan">The site, the login and the language.</param>
    /// <param name="databaseUser">The user the site connects as.</param>
    /// <param name="databasePassword">That user's password.</param>
    /// <param name="databaseHost">The DB_HOST value.</param>
    /// <param name="siteUrl">The site's address with a trailing slash.</param>
    /// <param name="report">Receives the WriteConfig and Install steps.</param>
    /// <returns>The version WordPress reports; the planned one when it didn't say.</returns>
    /// <exception cref="InvalidOperationException">PHP is missing, or the installer reported an error.</exception>
    private static async Task<string> InstallWordPressAsync(
        string root,
        CmsPlan plan,
        string databaseUser,
        string databasePassword,
        string databaseHost,
        string siteUrl,
        Action<CmsStep, string?> report)
    {
        report(CmsStep.WriteConfig, null);
        await WriteConfigAsync(plan, databaseUser, databasePassword, databaseHost);
        report(CmsStep.WriteConfig, Loc.T(plan.IsDebug ? "NewSite.ConfigWrittenDebug" : "NewSite.ConfigWritten"));

        report(CmsStep.Install, null);
        string version = await RunInstallerAsync(root, plan, siteUrl) ?? plan.Release.Version;
        report(CmsStep.Install, Loc.T("NewSite.TablesCreated", plan.AdminUser));
        return version;
    }

    /// <summary>Starts MySQL when it is stopped; the database steps need it.</summary>
    /// <param name="main">The panel, which owns the MySQL module.</param>
    /// <returns>A task that completes when MySQL runs.</returns>
    /// <exception cref="InvalidOperationException">MySQL isn't installed, or didn't start.</exception>
    internal static async Task StartMySqlAsync(MainViewModel main)
    {
        if (main.FindModule(MySqlModule) is not { IsInstalled: true } mySql)
        {
            throw new InvalidOperationException(Loc.T("NewSite.MySqlMissing"));
        }

        bool wasStopped = !mySql.IsRunning;
        await mySql.StartIfStoppedAsync();
        if (!mySql.IsRunning)
        {
            throw new InvalidOperationException(Loc.T("NewSite.MySqlDidntStart"));
        }
        if (wasStopped)
        {
            await WaitUntilMySqlAnswersAsync(main);
        }
    }

    /// <summary>
    /// Waits until a MySQL that was just started accepts connections; its process runs a moment before it does.
    /// </summary>
    /// <param name="main">Supplies the XAMPP folder and the root login.</param>
    /// <returns>
    /// A task that completes when a query was answered, or after <see cref="MySqlStartTries"/> tries. It never
    /// throws: when the server still refuses, the next step reports why (a wrong root password, for one).
    /// </returns>
    private static async Task WaitUntilMySqlAnswersAsync(MainViewModel main)
    {
        for (int attempt = 0; attempt < MySqlStartTries; attempt++)
        {
            try
            {
                await DatabaseTools.QueryAsync(main.Root, main.Settings, "SELECT 1");
                return;
            }
            catch (InvalidOperationException)
            {
                // Not answering yet, or refusing the login: wait and ask again.
                await Task.Delay(_mySqlStartPause);
            }
        }
    }

    /// <summary>
    /// Refuses to go on when the database or the user already exists; nothing of theirs is ever replaced.
    /// </summary>
    /// <param name="main">Supplies the XAMPP folder and the root login.</param>
    /// <param name="plan">Names the database and the user to look for.</param>
    /// <returns>A task that completes when both names are known to be free.</returns>
    /// <exception cref="InvalidOperationException">One of them exists, or the server can't be asked.</exception>
    private static async Task CheckDatabaseIsFreeAsync(MainViewModel main, CmsPlan plan)
    {
        string databases = await DatabaseTools.QueryAsync(
            main.Root,
            main.Settings,
            $"SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name = '{plan.Database}'");
        if (databases.Trim() != "0")
        {
            throw new InvalidOperationException(Loc.T("NewSite.DatabaseExists", plan.Database));
        }
        if (plan.DatabaseUser is not { } user)
        {
            return;
        }

        string users = await DatabaseTools.QueryAsync(
            main.Root,
            main.Settings,
            $"SELECT COUNT(*) FROM mysql.user WHERE User = '{user}'");
        if (users.Trim() != "0")
        {
            throw new InvalidOperationException(Loc.T("NewSite.UserExists", user));
        }
    }

    /// <summary>
    /// Downloads the system's zip, checks it against the checksum when one is published, and fetches the language
    /// pack.
    /// </summary>
    /// <param name="plan">The release and the language to download.</param>
    /// <param name="ct">Cancels the download.</param>
    /// <returns>The zip, the language pack's zip (null for English), and a line saying what was downloaded.</returns>
    /// <exception cref="InvalidOperationException">
    /// The zip doesn't match its checksum, or a release that should have one has none.
    /// </exception>
    private static async Task<(string Zip, string? LanguageZip, string Detail)> DownloadAsync(
        CmsPlan plan,
        CancellationToken ct)
    {
        string downloads = Path.Combine(Path.GetTempPath(), "XamppControl");
        string zip = Path.Combine(downloads, $"{plan.System.Name.ToLowerInvariant()}-{plan.Release.Version}.zip");
        await ReleaseFeeds.DownloadAsync(plan.Release.ZipUrl, zip, _ => { }, ct);
        string size = FileTools.FormatSize(new FileInfo(zip).Length);

        string checksumNote = await VerifyAsync(plan.Release, zip, ct);

        string? languageZip = null;
        if (plan.Language.PackageUrl is { } packageUrl)
        {
            languageZip = Path.Combine(downloads, $"wordpress-{plan.Language.Locale}.zip");
            await ReleaseFeeds.DownloadAsync(packageUrl, languageZip, _ => { }, ct);
        }
        return (zip, languageZip, Loc.T("NewSite.Downloaded", Path.GetFileName(zip), size, checksumNote));
    }

    /// <summary>Checks a downloaded zip against the checksum its release publishes.</summary>
    /// <param name="release">The release; only wordpress.org's release zips come with a checksum.</param>
    /// <param name="zip">The downloaded file; deleted when it can't be trusted.</param>
    /// <param name="ct">Cancels the request for the checksum.</param>
    /// <returns>A few words for the step's line: that the checksum matched, or that none is published.</returns>
    /// <exception cref="InvalidOperationException">
    /// The zip doesn't match its checksum, or a finished release that should have one has none.
    /// </exception>
    private static async Task<string> VerifyAsync(CmsRelease release, string zip, CancellationToken ct)
    {
        if (release.ChecksumUrl is not { } checksumUrl)
        {
            return Loc.T("NewSite.NoChecksum");
        }

        string? published = await PublishedSha1Async(checksumUrl, ct);
        if (published is null)
        {
            if (release.IsPrerelease)
            {
                return Loc.T("NewSite.NoChecksum");
            }

            // A finished WordPress release always has a checksum; without one the download is not trusted.
            FileTools.TryDeleteFile(zip);
            throw new InvalidOperationException(Loc.T("NewSite.ChecksumMissing"));
        }

        string actual = await Sha1Async(zip);
        if (!actual.Equals(published, StringComparison.OrdinalIgnoreCase))
        {
            FileTools.TryDeleteFile(zip);
            throw new InvalidOperationException(Loc.T("NewSite.ChecksumMismatch"));
        }
        return Loc.T("NewSite.ChecksumVerified");
    }

    /// <summary>Reads the SHA-1 published next to a zip.</summary>
    /// <param name="url">The address of the checksum file.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>
    /// The checksum as 40 hex characters; null when there is no such file or it holds something else.
    /// </returns>
    private static async Task<string?> PublishedSha1Async(string url, CancellationToken ct)
    {
        try
        {
            string text = (await ReleaseFeeds.Http.GetStringAsync(url, ct)).Trim();
            return Sha1Text().IsMatch(text) ? text : null;
        }
        catch (HttpRequestException)
        {
            // No checksum file: the caller decides whether that is acceptable for this kind of build.
            return null;
        }
    }

    /// <summary>
    /// Computes a file's SHA-1, the checksum wordpress.org publishes next to its zips. It guards against a damaged
    /// download; the connection itself is HTTPS.
    /// </summary>
    /// <param name="file">Full path of the file to hash.</param>
    /// <returns>The checksum as 40 lowercase hex characters.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Security",
        "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "The checksum wordpress.org publishes.")]
    private static async Task<string> Sha1Async(string file)
    {
        await using FileStream stream = File.OpenRead(file);
        return Convert.ToHexString(await SHA1.HashDataAsync(stream)).ToLowerInvariant();
    }

    /// <summary>
    /// Unpacks the system into the site's folder, and WordPress's language pack into wp-content\languages.
    /// </summary>
    /// <param name="zip">The downloaded zip.</param>
    /// <param name="languageZip">The downloaded language pack; null when there is none.</param>
    /// <param name="plan">Names the folder, and the system whose files the zip must hold.</param>
    /// <returns>How many files the folder holds afterwards.</returns>
    /// <exception cref="InvalidOperationException">The zip doesn't hold the system.</exception>
    private static int Unpack(string zip, string? languageZip, CmsPlan plan)
    {
        string staging = Path.Combine(Path.GetTempPath(), "XamppControl", "cms-staging");
        string unpacked = FileTools.ExtractToStaging(zip, staging);
        if (!File.Exists(Path.Combine(unpacked, plan.System.MarkerFile)))
        {
            throw new InvalidOperationException(Loc.T("NewSite.NotTheSystemsZip", plan.System.Name));
        }

        string folder = plan.Folder;
        FileTools.CopyDirectory(unpacked, folder);
        FileTools.TryDelete(staging);
        if (languageZip is not null)
        {
            string languages = Path.Combine(folder, "wp-content", "languages");
            Directory.CreateDirectory(languages);
            ZipFile.ExtractToDirectory(languageZip, languages, overwriteFiles: true);
        }
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count();
    }

    /// <summary>Writes the site's wp-config.php from the sample WordPress ships.</summary>
    /// <param name="plan">
    /// The site; supplies the folder, the database name, the table prefix and the debug switch.
    /// </param>
    /// <param name="databaseUser">The user the site connects as.</param>
    /// <param name="databasePassword">That user's password.</param>
    /// <param name="databaseHost">The DB_HOST value.</param>
    /// <returns>A task that completes when the file is written.</returns>
    private static async Task WriteConfigAsync(
        CmsPlan plan,
        string databaseUser,
        string databasePassword,
        string databaseHost)
    {
        string sample = await File.ReadAllTextAsync(Path.Combine(plan.Folder, "wp-config-sample.php"));
        string config = BuildConfig(sample, plan, databaseUser, databasePassword, databaseHost);
        await File.WriteAllTextAsync(Path.Combine(plan.Folder, "wp-config.php"), config, new UTF8Encoding(false));
    }

    /// <summary>Runs WordPress's installer with XAMPP's PHP: creates the tables and the administrator.</summary>
    /// <param name="root">The XAMPP folder, for its PHP.</param>
    /// <param name="plan">The site, the administrator and the language.</param>
    /// <param name="siteUrl">The site's address with a trailing slash.</param>
    /// <returns>The version WordPress reports; null when it didn't say.</returns>
    /// <exception cref="InvalidOperationException">PHP is missing, or the installer reported an error.</exception>
    private static async Task<string?> RunInstallerAsync(string root, CmsPlan plan, string siteUrl)
    {
        string php = Path.Combine(root, "php", "php.exe");
        if (!File.Exists(php))
        {
            throw new InvalidOperationException(Loc.T("NewSite.NoPhp", php));
        }

        // The script and its answers live in the temp folder, not in the site, so they are never served.
        string work = Path.Combine(Path.GetTempPath(), "XamppControl", "wordpress-install");
        Directory.CreateDirectory(work);
        string script = Path.Combine(work, "install.php");
        string answers = Path.Combine(work, "install.json");
        try
        {
            await File.WriteAllTextAsync(script, InstallScript, new UTF8Encoding(false));
            await File.WriteAllTextAsync(answers, JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["folder"] = plan.Folder,
                ["url"] = siteUrl.TrimEnd('/'),
                ["title"] = plan.Title,
                ["user"] = plan.AdminUser.Trim(),
                ["email"] = plan.AdminEmail.Trim(),
                ["password"] = plan.AdminPassword,
                ["locale"] = plan.Language.Locale,
            }));

            Shell.RunResult result = await Shell.RunAsync(
                php,
                $"\"{script}\" \"{answers}\"",
                plan.Folder,
                TimeSpan.FromMinutes(3));
            return ReadInstallerAnswer(result);
        }
        finally
        {
            // The answers hold the administrator's password.
            FileTools.TryDeleteFile(answers);
            FileTools.TryDeleteFile(script);
        }
    }

    /// <summary>Reads what the install script printed.</summary>
    /// <param name="result">The finished PHP process.</param>
    /// <returns>The installed version; null when the script didn't name one.</returns>
    /// <exception cref="InvalidOperationException">
    /// The script reported an error, or PHP failed before it could.
    /// </exception>
    internal static string? ReadInstallerAnswer(Shell.RunResult result)
    {
        // The script prints one JSON line last; anything before it is a PHP notice.
        string? lastLine = result.Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(line => line.StartsWith('{'));
        if (lastLine is not null && TryParse(lastLine) is { } answer)
        {
            using (answer)
            {
                if (answer.RootElement.TryGetProperty("error", out JsonElement error))
                {
                    throw new InvalidOperationException(error.GetString() ?? Loc.T("NewSite.InstallerFailed"));
                }
                return answer.RootElement.TryGetProperty("version", out JsonElement version)
                    ? version.GetString()
                    : null;
            }
        }

        string output = (result.Error + "\n" + result.Output).Trim();
        string reason = result.TimedOut || output.Length == 0
            ? Loc.T("NewSite.InstallerFailed")
            : output.Split('\n')[^1].Trim();
        throw new InvalidOperationException(reason);
    }

    /// <summary>Parses a line as JSON without throwing.</summary>
    /// <param name="line">A line of the install script's output that starts with "{".</param>
    /// <returns>The document, which the caller disposes; null when the line isn't JSON after all.</returns>
    private static JsonDocument? TryParse(string line)
    {
        try
        {
            return JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            // Part of an error page that happens to start with a brace, not the script's answer.
            return null;
        }
    }

    /// <summary>The text of the login notes saved in the site's folder.</summary>
    /// <param name="plan">The site and, for WordPress, its administrator.</param>
    /// <param name="siteUrl">The site's address with a trailing slash.</param>
    /// <param name="databaseUser">The user the site connects as.</param>
    /// <param name="databasePassword">That user's password.</param>
    /// <param name="databaseHost">The server the site connects to.</param>
    /// <returns>
    /// One value per line, each after a fixed label. <see cref="CmsRemover"/> reads the "Database" and "DB user"
    /// lines back when a site is deleted before its own installer wrote a config file, so those labels must stay.
    /// </returns>
    internal static string BuildLoginNotes(
        CmsPlan plan,
        string siteUrl,
        string databaseUser,
        string databasePassword,
        string databaseHost)
    {
        string wayIn = plan.System.IsInstalledByPanel
            ? $"Admin       {siteUrl}{plan.System.AdminPath}\r\n" +
              $"Username    {plan.AdminUser.Trim()}\r\n" +
              $"Password    {plan.AdminPassword}\r\n"
            : $"Installer   {siteUrl}{plan.System.InstallerPath}\r\n";
        return
            $"Local {plan.System.Name} site, set up by Modern XAMPP Control Panel.\r\n" +
            "This file is only for you; .htaccess keeps browsers out of it. Delete it when you don't need it.\r\n" +
            "\r\n" +
            $"Site        {siteUrl}\r\n" +
            wayIn +
            "\r\n" +
            $"Database    {plan.Database}\r\n" +
            $"DB user     {databaseUser}\r\n" +
            $"DB password {databasePassword}\r\n" +
            $"DB host     {databaseHost}\r\n";
    }

    /// <summary>Saves the logins next to the site and keeps browsers away from the file.</summary>
    /// <param name="plan">The site and, for WordPress, its administrator.</param>
    /// <param name="siteUrl">The site's address with a trailing slash.</param>
    /// <param name="databaseUser">The user the site connects as.</param>
    /// <param name="databasePassword">That user's password.</param>
    /// <param name="databaseHost">The server the site connects to.</param>
    /// <returns>The file written; null when the folder refused it, which the install survives.</returns>
    private static string? WriteLoginFile(
        CmsPlan plan,
        string siteUrl,
        string databaseUser,
        string databasePassword,
        string databaseHost)
    {
        string file = Path.Combine(plan.Folder, LoginFileName);
        try
        {
            File.WriteAllText(file, BuildLoginNotes(plan, siteUrl, databaseUser, databasePassword, databaseHost));

            // The systems keep their own rules in the same file: WordPress between its "# BEGIN" and "# END"
            // marks, Drupal above this block. None of them touches a block it didn't write.
            File.AppendAllText(
                Path.Combine(plan.Folder, ".htaccess"),
                $"""

                # Modern XAMPP Control Panel: the local login notes are not for the browser.
                <Files "{LoginFileName}">
                    Require all denied
                </Files>


                """);
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The window still shows the logins once; only the copy on disk is missing.
            return null;
        }
    }

    /// <summary>
    /// Adds the site to the panel's sites, which writes the virtual host, the hosts entry and the certificate.
    /// </summary>
    /// <param name="main">The panel; supplies the stored sites and starts Apache.</param>
    /// <param name="plan">Names the host and the folder.</param>
    /// <param name="report">Receives the AddSite and RestartApache steps.</param>
    /// <returns>Null when the address works; otherwise why it doesn't yet.</returns>
    private static async Task<string?> AddSiteAsync(
        MainViewModel main,
        CmsPlan plan,
        Action<CmsStep, string?> report)
    {
        report(CmsStep.AddSite, null);
        var site = new Site { Host = plan.Host, Folder = plan.Folder, UseHttps = true };
        SiteSetupResult result;
        try
        {
            result = await SiteSetup.ApplyAsync(main, [.. main.Settings.Sites, site], _ => { });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Applying writes Apache's config and the hosts file; WordPress itself is installed either way.
            result = new SiteSetupResult(false, ex.Message);
        }
        if (!result.IsSuccess)
        {
            main.Write(
                LogTag,
                $"The site is set up, but {plan.Host} could not be added: {result.Message}",
                LogLevel.Warn);
            return Loc.T("NewSite.AddressNotAdded", plan.Host, result.Message);
        }
        report(CmsStep.AddSite, Loc.T("NewSite.SiteAdded"));

        report(CmsStep.RestartApache, null);
        if (main.FindModule(ApacheModule) is { IsInstalled: true } apache)
        {
            // Applying the sites restarts an Apache that runs; one that was stopped is started here.
            await apache.StartIfStoppedAsync();
            if (!apache.IsRunning)
            {
                return Loc.T("NewSite.ApacheDidntStart");
            }
        }
        report(CmsStep.RestartApache, Loc.T("NewSite.ApacheRuns"));
        return null;
    }

    /// <summary>What a failed install has made so far, and how to take it back.</summary>
    private sealed class Undo(MainViewModel main, CmsPlan plan)
    {
        /// <summary>
        /// True once files were unpacked into the site's folder; before that the folder is never touched.
        /// </summary>
        public bool HasFilledFolder { get; set; }

        /// <summary>True when the install created the site's folder; false when it was there, empty, before.</summary>
        public bool HasCreatedFolder { get; set; }

        /// <summary>True when the install created the database.</summary>
        public bool HasDatabase { get; set; }

        /// <summary>True when the install created the database user.</summary>
        public bool HasUser { get; set; }

        /// <summary>
        /// Removes what was made. Each part is tried on its own; one that fails is logged and the rest go on.
        /// </summary>
        /// <returns>A task that completes when everything that could be removed is gone.</returns>
        public async Task RunAsync()
        {
            if (HasUser && plan.DatabaseUser is { } user)
            {
                string drops = string.Join("; ", _localHosts.Select(host => $"DROP USER IF EXISTS '{user}'@'{host}'"));
                await TryAsync(
                    () => DatabaseTools.ExecuteAsync(main.Root, main.Settings, drops),
                    $"database user {user}");
            }
            if (HasDatabase)
            {
                string drop = $"DROP DATABASE IF EXISTS `{plan.Database}`";
                await TryAsync(
                    () => DatabaseTools.ExecuteAsync(main.Root, main.Settings, drop),
                    $"database {plan.Database}");
            }
            if (!HasFilledFolder)
            {
                return;
            }

            if (HasCreatedFolder)
            {
                FileTools.TryDelete(plan.Folder);
            }
            else if (Directory.Exists(plan.Folder))
            {
                // The folder was there, empty, before the install: it is emptied again, not removed.
                foreach (string entry in Directory.EnumerateFileSystemEntries(plan.Folder).ToList())
                {
                    if (Directory.Exists(entry))
                    {
                        FileTools.TryDelete(entry);
                    }
                    else
                    {
                        FileTools.TryDeleteFile(entry);
                    }
                }
            }
        }

        /// <summary>Runs one removal and logs how it went.</summary>
        /// <param name="removal">Removes one thing.</param>
        /// <param name="what">The thing, for the log: "database shop".</param>
        /// <returns>A task that completes when the removal has run, whether it worked or not.</returns>
        private async Task TryAsync(Func<Task> removal, string what)
        {
            try
            {
                await removal();
                main.Write(LogTag, $"Removed the {what} again.", LogLevel.Info);
            }
            catch (InvalidOperationException ex)
            {
                // Undoing is best effort: the log says what is left so it can be removed by hand.
                main.Write(LogTag, $"Could not remove the {what}: {ex.Message}", LogLevel.Warn);
            }
        }
    }

    // Runs inside the new site with XAMPP's php.exe. It does what wp-admin/install.php does after its form is sent:
    // loads WordPress in install mode, switches to the chosen language when its pack is there, and calls wp_install().
    // It prints exactly one line of JSON, which ReadInstallerAnswer reads.
    private const string InstallScript =
        """
        <?php
        $panel_answers = json_decode( file_get_contents( $argv[1] ), true );
        $panel_fail = function ( $panel_message ) {
            echo "\n" . json_encode( array( 'error' => $panel_message ) ) . "\n";
            exit( 1 );
        };
        if ( ! is_array( $panel_answers ) ) {
            $panel_fail( 'The install answers could not be read.' );
        }

        // WordPress works out its address from the request; from the command line there is none.
        $panel_address = parse_url( $panel_answers['url'] );
        $panel_port                 = isset( $panel_address['port'] ) ? ':' . $panel_address['port'] : '';
        $_SERVER['HTTP_HOST']       = $panel_address['host'] . $panel_port;
        $_SERVER['SERVER_NAME']     = $panel_address['host'];
        $_SERVER['SERVER_PORT']     = isset( $panel_address['port'] ) ? $panel_address['port'] : 443;
        $_SERVER['HTTPS']           = 'on';
        $_SERVER['REQUEST_URI']     = '/wp-admin/install.php';
        $_SERVER['REQUEST_METHOD']  = 'GET';
        $_SERVER['SERVER_PROTOCOL'] = 'HTTP/1.1';
        $_SERVER['PHP_SELF']        = '/wp-admin/install.php';

        define( 'WP_INSTALLING', true );
        define( 'WP_SITEURL', $panel_answers['url'] );
        define( 'WP_HOME', $panel_answers['url'] );

        // A database that refuses the login makes WordPress print an error page and stop; say so in one line instead.
        register_shutdown_function( function () use ( &$panel_done ) {
            if ( ! $panel_done ) {
                $panel_last = error_get_last();
                $panel_why  = $panel_last
                    ? $panel_last['message']
                    : 'WordPress stopped before the install finished. Check the database login.';
                echo "\n" . json_encode( array( 'error' => $panel_why ) ) . "\n";
            }
        } );
        $panel_done = false;
        ob_start();

        // Everything this script keeps is named $panel_...: WordPress has globals of its own,
        // $locale among them.

        require $panel_answers['folder'] . '/wp-load.php';
        require_once ABSPATH . 'wp-admin/includes/upgrade.php';
        require_once ABSPATH . 'wp-admin/includes/translation-install.php';

        if ( is_blog_installed() ) {
            ob_end_clean();
            $panel_done = true;
            $panel_fail( 'WordPress is already installed in this database.' );
        }

        $panel_locale = $panel_answers['locale'];
        $panel_language = '';
        if ( 'en_US' !== $panel_locale && file_exists( WP_LANG_DIR . '/' . $panel_locale . '.mo' ) ) {
            $panel_language = $panel_locale;
            load_default_textdomain( $panel_language );
            $GLOBALS['wp_locale'] = new WP_Locale();
        }

        $panel_result = wp_install(
            $panel_answers['title'],
            $panel_answers['user'],
            $panel_answers['email'],
            true,
            '',
            wp_slash( $panel_answers['password'] ),
            $panel_language
        );
        if ( is_wp_error( $panel_result ) ) {
            ob_end_clean();
            $panel_done = true;
            $panel_fail( $panel_result->get_error_message() );
        }

        update_option( 'siteurl', $panel_answers['url'] );
        update_option( 'home', $panel_answers['url'] );
        if ( '' !== $panel_language ) {
            update_option( 'WPLANG', $panel_language );
        }

        ob_end_clean();
        $panel_done = true;
        echo "\n" . json_encode( array( 'version' => get_bloginfo( 'version' ) ) ) . "\n";
        """;

    [GeneratedRegex(@"^[A-Za-z0-9_]{1,64}$")]
    private static partial Regex DatabaseName();

    [GeneratedRegex(@"^[A-Za-z0-9_]{1,32}$")]
    private static partial Regex DatabaseUserName();

    [GeneratedRegex(@"^[A-Za-z0-9_]{1,20}$")]
    private static partial Regex TablePrefix();

    [GeneratedRegex(@"^\s*define\(\s*'(?<name>[A-Z_]+)'\s*,")]
    private static partial Regex DefineLine();

    [GeneratedRegex(@"^\s*\$table_prefix\s*=")]
    private static partial Regex TablePrefixLine();

    [GeneratedRegex(@"^[0-9a-fA-F]{40}$")]
    private static partial Regex Sha1Text();
}
