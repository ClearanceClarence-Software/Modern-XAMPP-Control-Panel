using XamppControl.Cms;
using XamppControl.Core;
using XamppControl.Databases;
using XamppControl.Doctor;
using XamppControl.Modules;
using XamppControl.Updates;
using XamppControl.ViewModels;

namespace XamppControl.Tests;

/// <summary>The parts of the CMS feature that read and write a site's folder, tried on real files.</summary>
public sealed class CmsFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "XamppControlTests", Guid.NewGuid().ToString("N"));

    public CmsFilesTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Detect_FindsWordPressAndItsVersion()
    {
        Write(@"wp-includes\version.php", "<?php\n$wp_version = '7.1.5';\n");

        InstalledCms? installed = CmsDetector.Detect(_folder);

        Assert.Equal(CmsKind.WordPress, installed?.System.Kind);
        Assert.Equal("7.1.5", installed?.Version);
        Assert.Equal("WordPress 7.1.5", installed?.Label);
    }

    [Fact]
    public void Detect_FindsJoomlaAndItsVersion()
    {
        Write(@"administrator\manifests\files\joomla.xml", "<extension><version>5.4.2</version></extension>");

        InstalledCms? installed = CmsDetector.Detect(_folder);

        Assert.Equal(CmsKind.Joomla, installed?.System.Kind);
        Assert.Equal("Joomla 5.4.2", installed?.Label);
    }

    [Fact]
    public void Detect_FindsDrupalAndItsVersion()
    {
        Write(@"core\lib\Drupal.php", "<?php\nclass Drupal {\n  const VERSION = '11.3.1';\n}\n");

        InstalledCms? installed = CmsDetector.Detect(_folder);

        Assert.Equal(CmsKind.Drupal, installed?.System.Kind);
        Assert.Equal("Drupal 11.3.1", installed?.Label);
    }

    [Fact]
    public void Detect_StillNamesTheSystemWhenItsVersionLineIsUnreadable()
    {
        Write(@"wp-includes\version.php", "<?php // nothing here");

        InstalledCms? installed = CmsDetector.Detect(_folder);

        Assert.Equal(CmsKind.WordPress, installed?.System.Kind);
        Assert.Equal("WordPress", installed?.Label);
    }

    [Fact]
    public void Detect_GivesNullForAPlainFolderAndAMissingOne()
    {
        Write("index.php", "<?php echo 'hello';");

        Assert.Null(CmsDetector.Detect(_folder));
        Assert.Null(CmsDetector.Detect(Path.Combine(_folder, "not-there")));
    }

    [Fact]
    public void Plan_ReadsTheDatabaseAndItsUserFromWpConfig()
    {
        Write(@"wp-includes\version.php", "<?php\n$wp_version = '7.1.5';\n");
        Write("wp-config.php", "<?php\ndefine( 'DB_NAME', 'shop_db' );\ndefine( 'DB_USER', 'shop' );\n");

        CmsRemoval removal = CmsRemover.Plan(@"C:\xampp", ShopSite());

        Assert.Equal("shop.test", removal.Host);
        Assert.Equal("shop_db", removal.Database);
        Assert.Equal("shop", removal.DatabaseUser);
    }

    [Fact]
    public void Plan_NeverNamesRootOrAnUnsafeNameForDropping()
    {
        Write(@"wp-includes\version.php", "<?php\n$wp_version = '7.1.5';\n");
        Write("wp-config.php", "<?php\ndefine( 'DB_NAME', 'shop`; DROP' );\ndefine( 'DB_USER', 'root' );\n");

        CmsRemoval removal = CmsRemover.Plan(@"C:\xampp", ShopSite());

        Assert.Null(removal.Database);
        Assert.Null(removal.DatabaseUser);
    }

    [Fact]
    public void Plan_ReadsThePanelsNotesForASiteWhoseInstallerNeverRan()
    {
        Write(@"administrator\manifests\files\joomla.xml", "<extension><version>5.4.2</version></extension>");
        CmsPlan plan = JoomlaPlan();
        Write(
            CmsInstaller.LoginFileName,
            CmsInstaller.BuildLoginNotes(plan, "https://blog.test/", "blog_user", "secret", "localhost"));

        CmsRemoval removal = CmsRemover.Plan(@"C:\xampp", ShopSite());

        Assert.Equal("blog_db", removal.Database);
        Assert.Equal("blog_user", removal.DatabaseUser);
    }

    [Fact]
    public void Plan_PrefersTheSystemsOwnConfigOverThePanelsNotes()
    {
        Write(@"administrator\manifests\files\joomla.xml", "<extension><version>5.4.2</version></extension>");
        Write(
            CmsInstaller.LoginFileName,
            CmsInstaller.BuildLoginNotes(JoomlaPlan(), "https://blog.test/", "blog_user", "secret", "localhost"));
        Write(
            "configuration.php",
            "<?php\nclass JConfig {\n\tpublic $user = 'renamed';\n\tpublic $db = 'renamed_db';\n}\n");

        CmsRemoval removal = CmsRemover.Plan(@"C:\xampp", ShopSite());

        Assert.Equal("renamed_db", removal.Database);
        Assert.Equal("renamed", removal.DatabaseUser);
    }

    [Fact]
    public void Plan_HasNoDatabaseForAFolderWithoutConfigOrNotes()
    {
        CmsRemoval removal = CmsRemover.Plan(@"C:\xampp", ShopSite());

        Assert.Null(removal.Database);
        Assert.Null(removal.DatabaseUser);
    }

    [Fact]
    public void FindProblem_RefusesAFolderThatAlreadyHasFiles()
    {
        CmsPlan plan = JoomlaPlan() with { Folder = _folder };
        Assert.Null(CmsInstaller.FindProblem(plan, []));

        Write("index.php", "<?php");

        Assert.NotNull(CmsInstaller.FindProblem(plan, []));
    }

    [Fact]
    public void BuildLoginNotes_GivesWordPressItsLoginAndTheOthersTheirInstaller()
    {
        CmsPlan wordPress = JoomlaPlan() with
        {
            System = CmsSystem.WordPress,
            AdminUser = " admin ",
            AdminPassword = "pass word",
        };

        const string siteUrl = "https://blog.test/";
        string wordPressNotes = CmsInstaller.BuildLoginNotes(wordPress, siteUrl, "u", "p", "localhost:3307");
        string joomlaNotes = CmsInstaller.BuildLoginNotes(JoomlaPlan(), siteUrl, "u", "p", "localhost");

        Assert.Contains("Admin       https://blog.test/wp-admin/\r\n", wordPressNotes, StringComparison.Ordinal);
        Assert.Contains("Username    admin\r\n", wordPressNotes, StringComparison.Ordinal);
        Assert.Contains("Password    pass word\r\n", wordPressNotes, StringComparison.Ordinal);
        Assert.Contains("DB host     localhost:3307\r\n", wordPressNotes, StringComparison.Ordinal);
        Assert.Contains(
            "Installer   https://blog.test/installation/index.php\r\n",
            joomlaNotes,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Username", joomlaNotes, StringComparison.Ordinal);
    }

    [Fact]
    public void RootConnection_UsesThePortAndKeepsThePasswordOffTheCommandLine()
    {
        var settings = new AppSettings { MySqlRootPassword = "hunter2" };
        settings.Services.MySqlPort = 3307;

        string arguments = DatabaseTools.RootConnection(settings);
        Dictionary<string, string> environment = DatabaseTools.RootEnvironment(settings);

        Assert.Contains("-P 3307", arguments, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", arguments, StringComparison.Ordinal);
        Assert.Equal("hunter2", environment["MYSQL_PWD"]);
        Assert.Empty(DatabaseTools.RootEnvironment(new AppSettings()));
    }

    [Fact]
    public void SiteRow_ShowsTheSystemInItsFolderAndForgetsItWhenTheFolderChanges()
    {
        Write(@"core\lib\Drupal.php", "<?php\nclass Drupal {\n  const VERSION = '11.3.1';\n}\n");
        var row = new SiteRow(ShopSite(), new ServiceSettings(), () => null, () => null, @"C:\xampp");
        var changed = new List<string?>();
        row.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        Assert.True(row.IsCms);
        Assert.Equal("Drupal 11.3.1", row.SystemLabel);
        Assert.Equal("Log in", row.AdminLabel);

        row.Folder = Path.Combine(_folder, "elsewhere");

        Assert.False(row.IsCms);
        Assert.Equal("", row.SystemLabel);
        Assert.Contains(nameof(SiteRow.IsCms), changed);
        Assert.Contains(nameof(SiteRow.SystemLabel), changed);
    }

    [Fact]
    public void Repair_FindDamage_NamesTheNewestDamageLineAndIgnoresOtherErrors()
    {
        string[] damaged =
        [
            "2026-12-05 10:00:01 0 [Note] InnoDB: Buffer pool(s) load completed",
            "2026-12-05 10:00:02 0 [ERROR] mysqld.exe: Aria recovery failed. Please run aria_chk -r on all Aria tables",
            "2026-12-05 10:00:02 0 [ERROR] Plugin 'Aria' init function returned error.",
            "2026-12-05 10:00:03 0 [ERROR] Aborting",
        ];
        string[] portInUse =
        [
            "2026-12-05 10:00:02 0 [ERROR] Can't start server: Bind on TCP/IP port. Got error: 10048",
            "2026-12-05 10:00:02 0 [ERROR] Do you already have another mysqld server running on port: 3306 ?",
            "2026-12-05 10:00:03 0 [Note] Table 'mysql.gtid_slave_pos' was read",
        ];

        Assert.Contains("Plugin 'Aria'", MySqlRepair.FindDamage(damaged), StringComparison.Ordinal);
        Assert.Null(MySqlRepair.FindDamage(portInUse));
        Assert.Null(MySqlRepair.FindDamage([]));
    }

    [Fact]
    public void Repair_MoveAriaLogs_MovesOnlyTheAriaLogFiles()
    {
        Write(@"data\aria_log.00000001", "log");
        Write(@"data\aria_log_control", "control");
        Write(@"data\ibdata1", "shared");
        string data = Path.Combine(_folder, "data");
        string saved = Path.Combine(_folder, "saved");

        Assert.Equal(2, MySqlRepair.MoveAriaLogs(data, saved));

        Assert.False(File.Exists(Path.Combine(data, "aria_log.00000001")));
        Assert.True(File.Exists(Path.Combine(saved, "aria_log_control")));
        Assert.True(File.Exists(Path.Combine(data, "ibdata1")));
        Assert.Equal(0, MySqlRepair.MoveAriaLogs(data, Path.Combine(_folder, "none")));
        Assert.False(Directory.Exists(Path.Combine(_folder, "none")));
    }

    [Fact]
    public void Repair_RestoreSystemTables_TakesSystemTablesFromBackupAndKeepsTheDatabases()
    {
        Write(@"data\mysql\user.frm", "damaged");
        Write(@"data\shop\wp_posts.ibd", "posts");
        Write(@"data\phpmyadmin\pma__bookmark.ibd", "old bookmarks");
        Write(@"data\ibdata1", "old shared");
        Write(@"data\aria_log_control", "old control");
        Write(@"backup\mysql\user.frm", "fresh");
        Write(@"backup\phpmyadmin\pma__bookmark.ibd", "fresh bookmarks");
        Write(@"backup\ibdata1", "fresh shared");
        Write(@"backup\aria_log_control", "fresh control");
        string data = Path.Combine(_folder, "data");
        string saved = Path.Combine(_folder, "data-before");

        MySqlRepair.RestoreSystemTables(data, Path.Combine(_folder, "backup"), saved);

        Assert.Equal("fresh", File.ReadAllText(Path.Combine(data, "mysql", "user.frm")));
        Assert.Equal("posts", File.ReadAllText(Path.Combine(data, "shop", "wp_posts.ibd")));
        Assert.Equal("old bookmarks", File.ReadAllText(Path.Combine(data, "phpmyadmin", "pma__bookmark.ibd")));
        Assert.Equal("old shared", File.ReadAllText(Path.Combine(data, "ibdata1")));
        Assert.Equal("fresh control", File.ReadAllText(Path.Combine(data, "aria_log_control")));
        Assert.Equal("damaged", File.ReadAllText(Path.Combine(saved, "mysql", "user.frm")));
    }

    [Fact]
    public void Repair_SiteLogin_ReadsThePasswordAndRefusesRootAndUnsafeValues()
    {
        string wordPress = "<?php\ndefine( 'DB_NAME', 'shop_db' );\ndefine( 'DB_USER', 'shop' );\n"
            + "define( 'DB_PASSWORD', 'Abc-123_x' );\n";
        string asRoot = wordPress.Replace("'shop'", "'root'", StringComparison.Ordinal);
        string unsafePassword = wordPress.Replace("Abc-123_x", "pass word", StringComparison.Ordinal);

        (string Database, string User, string Password)? login = MySqlRepair.SiteLogin(CmsKind.WordPress, _ => wordPress);

        Assert.Equal("shop_db", login?.Database);
        Assert.Equal("shop", login?.User);
        Assert.Equal("Abc-123_x", login?.Password);
        Assert.Null(MySqlRepair.SiteLogin(CmsKind.WordPress, _ => asRoot));
        Assert.Null(MySqlRepair.SiteLogin(CmsKind.WordPress, _ => unsafePassword));
        Assert.Null(MySqlRepair.SiteLogin(null, _ => ""));
    }

    [Fact]
    public void Repair_SiteLogin_FallsBackToThePanelsNotes()
    {
        string notes = CmsInstaller.BuildLoginNotes(JoomlaPlan(), "https://blog.test/", "blog_user", "s3cret-pw", "localhost");

        (string Database, string User, string Password)? login = MySqlRepair.SiteLogin(
            CmsKind.Joomla,
            file => file == CmsInstaller.LoginFileName ? notes : "");

        Assert.Equal("blog_db", login?.Database);
        Assert.Equal("blog_user", login?.User);
        Assert.Equal("s3cret-pw", login?.Password);
    }

    [Fact]
    public void Doctor_MissingHosts_IgnoresCommentsAndCase()
    {
        string hosts = "127.0.0.1 localhost\r\n127.0.0.1\tShop.test blog.test # mine\r\n# 127.0.0.1 api.test\r\n";

        List<string> missing = DoctorChecks.MissingHosts(hosts, ["shop.test", "blog.test", "api.test"]);

        Assert.Equal(new[] { "api.test" }, missing);
    }

    [Fact]
    public void Doctor_RequiredPhp_ReadsWhatWordPressStates()
    {
        Assert.Equal("7.4", DoctorChecks.RequiredPhp("<?php\n$wp_version = '7.1.5';\n$required_php_version = '7.4';\n"));
        Assert.Null(DoctorChecks.RequiredPhp("<?php // nothing"));
    }

    [Fact]
    public void DoctorRow_ShowsTheStateAndOffersAFixOnlyWhenThereIsOne()
    {
        var fine = new DoctorRow(new DoctorFinding("Hosts file", DoctorState.Ok, "fine"));
        var broken = new DoctorRow(new DoctorFinding("MySQL data", DoctorState.Problem, "damaged", DoctorFix.RepairMySql));

        Assert.True(fine.IsOk);
        Assert.False(fine.HasFix);
        Assert.Equal("✓", fine.Mark);
        Assert.True(broken.IsProblem);
        Assert.True(broken.HasFix);

        // The tests run without a language file, so the label is only checked for being there.
        Assert.NotEqual("", broken.FixLabel);
        Assert.Equal("", fine.FixLabel);
    }

    [Fact]
    public void Security_WithBindAddress_AddsTheLineOnceUnderMysqld()
    {
        string ini = "[client]\r\nport=3306\r\n[mysqld]\r\nport=3306\r\n# bind-address=\"127.0.0.1\"\r\n[mysqldump]\r\nquick\r\n";

        string once = SecurityFixes.WithBindAddress(ini);
        string twice = SecurityFixes.WithBindAddress(once);

        Assert.Contains("[mysqld]\r\nbind-address=127.0.0.1\r\nport=3306", once, StringComparison.Ordinal);
        Assert.Equal(once, twice);
        Assert.Contains("# bind-address=\"127.0.0.1\"", once, StringComparison.Ordinal);
    }

    [Fact]
    public void Security_WithBindAddress_ReplacesAnOpenSettingAndLeavesOtherSectionsAlone()
    {
        string ini = "[mysqld]\nbind-address = 0.0.0.0\n[other]\nbind-address=1.2.3.4\n";

        string limited = SecurityFixes.WithBindAddress(ini);

        Assert.Equal("[mysqld]\nbind-address=127.0.0.1\n[other]\nbind-address=1.2.3.4\n", limited);
        Assert.Equal("port=1\n", SecurityFixes.WithBindAddress("port=1\n"));
    }

    [Fact]
    public void Security_WithPhpMyAdminPassword_SetsRootsPasswordAndNotTheControlUsers()
    {
        string config = "$cfg['Servers'][$i]['user'] = 'root';\n$cfg['Servers'][$i]['password'] = '';\n"
            + "$cfg['Servers'][$i]['controlpass'] = '';\n";

        string updated = SecurityFixes.WithPhpMyAdminPassword(config, "Abc-123");

        Assert.Contains("['password'] = 'Abc-123';", updated, StringComparison.Ordinal);
        Assert.Contains("['controlpass'] = '';", updated, StringComparison.Ordinal);
    }

    [Fact]
    public void Doctor_IsOpenToNetwork_CountsOnlyTheServersPortsOnOutsideAddresses()
    {
        Listener[] open = [new("0.0.0.0", 3306, 10, false), new("127.0.0.1", 8025, 11, false)];
        Listener[] local = [new("127.0.0.1", 3306, 10, false), new("::1", 3306, 10, true), new("::", 80, 12, true)];

        Assert.True(DoctorChecks.IsOpenToNetwork(open, [3306]));
        Assert.False(DoctorChecks.IsOpenToNetwork(open, [8025]));
        Assert.False(DoctorChecks.IsOpenToNetwork(local, [3306]));
        Assert.True(DoctorChecks.IsOpenToNetwork(local, [80, 443]));
    }

    [Fact]
    public void Extras_ParseNodeIndex_TakesTheNewestLtsWithAWindowsZip()
    {
        const string index = """
            [
              {"version":"v25.2.1","files":["win-x64-zip","linux-x64"],"lts":false},
              {"version":"v24.11.1","files":["linux-x64"],"lts":"Krypton"},
              {"version":"v24.11.0","files":["win-x64-zip","win-x64-msi"],"lts":"Krypton"},
              {"version":"v22.21.1","files":["win-x64-zip"],"lts":"Jod"}
            ]
            """;

        (string Version, string ZipUrl)? node = ExtraTools.ParseNodeIndex(index);

        Assert.Equal("24.11.0", node?.Version);
        Assert.Equal("https://nodejs.org/dist/v24.11.0/node-v24.11.0-win-x64.zip", node?.ZipUrl);
        Assert.Null(ExtraTools.ParseNodeIndex("[]"));
        Assert.Null(ExtraTools.ParseNodeIndex("{}"));
    }

    [Fact]
    public void Extras_InstalledVersion_ReadsTheNoteAndKnowsWhatIsMissing()
    {
        string root = Path.Combine(_folder, "xampp");
        string composer = ExtraTools.FolderOf(root, ExtraKind.Composer);
        Directory.CreateDirectory(composer);

        Assert.Null(ExtraTools.InstalledVersion(root, ExtraKind.Composer));
        Assert.Empty(ExtraTools.PathFolders(Path.Combine(_folder, "elsewhere")));

        File.WriteAllText(Path.Combine(composer, "composer.phar"), "phar");
        Assert.Equal("?", ExtraTools.InstalledVersion(root, ExtraKind.Composer));

        File.WriteAllText(Path.Combine(composer, ExtraTools.VersionFile), "2.8.12\r\n");
        Assert.Equal("2.8.12", ExtraTools.InstalledVersion(root, ExtraKind.Composer));
        Assert.Equal(new[] { composer }, ExtraTools.PathFolders(root));
        Assert.Contains(@"..\..\php\php.exe", ExtraTools.LauncherFor("composer.phar"), StringComparison.Ordinal);
    }

    [Fact]
    public void MySql_ExplainShutdownFailure_PointsAtThePasswordOnlyWhenTheLoginWasRefused()
    {
        const string denied = "mysqladmin.exe: connect to server at '127.0.0.1' failed\r\n"
            + "error: 'Access denied for user 'root'@'localhost' (using password: NO)'\r\n";
        const string silent = "mysqladmin.exe: connect to server at '127.0.0.1' failed\r\n"
            + "error: 'Can't connect to MySQL server on '127.0.0.1' (10061)'\r\n";

        (string deniedReason, string deniedAdvice) = MySqlDriver.ExplainShutdownFailure(denied);
        (string silentReason, string silentAdvice) = MySqlDriver.ExplainShutdownFailure(silent);

        Assert.Contains("Access denied", deniedReason, StringComparison.Ordinal);
        Assert.Contains("Service and Ports", deniedAdvice, StringComparison.Ordinal);
        Assert.Contains("10061", silentReason, StringComparison.Ordinal);
        Assert.DoesNotContain("password", silentAdvice, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Force stop", silentAdvice, StringComparison.Ordinal);
        Assert.Equal("unknown error", MySqlDriver.ExplainShutdownFailure("").Reason);
    }

    private Site ShopSite() => new() { Host = "shop.test", Folder = _folder };

    private static CmsPlan JoomlaPlan() => new()
    {
        System = CmsSystem.For(CmsKind.Joomla),
        Host = "blog.test",
        Title = "",
        Folder = Path.Combine(Path.GetTempPath(), "XamppControlTests", "joomla-" + Guid.NewGuid().ToString("N")),
        Release = new CmsRelease("5.4.2", CmsChannel.Latest, "https://example.invalid/joomla.zip", "8.1"),
        Language = WordPressLanguage.English,
        Database = "blog_db",
        DatabaseUser = "blog_user",
        TablePrefix = "",
        AdminUser = "",
        AdminEmail = "",
        AdminPassword = "",
    };

    private void Write(string relativeFile, string text)
    {
        string file = Path.Combine(_folder, relativeFile);
        Directory.CreateDirectory(Path.GetDirectoryName(file) ?? _folder);
        File.WriteAllText(file, text);
    }
}
