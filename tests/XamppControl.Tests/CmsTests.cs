using XamppControl.Cms;
using XamppControl.Core;
using XamppControl.ViewModels;

namespace XamppControl.Tests;

public sealed class CmsTests
{
    private const string ConfigSample =
        "<?php\r\n" +
        "define( 'DB_NAME', 'database_name_here' );\r\n" +
        "define( 'DB_USER', 'username_here' );\r\n" +
        "define( 'DB_PASSWORD', 'password_here' );\r\n" +
        "define( 'DB_HOST', 'localhost' );\r\n" +
        "define( 'DB_CHARSET', 'utf8' );\r\n" +
        "define( 'DB_COLLATE', '' );\r\n" +
        "define( 'AUTH_KEY',         'put your unique phrase here' );\r\n" +
        "define( 'NONCE_SALT',       'put your unique phrase here' );\r\n" +
        "$table_prefix = 'wp_';\r\n" +
        "define( 'WP_DEBUG', false );\r\n" +
        "/* That's all, stop editing! Happy publishing. */\r\n" +
        "require_once ABSPATH . 'wp-settings.php';\r\n";

    [Fact]
    public void ParseOffers_TakesTheFirstStableOfferAsLatestAndLabelsTheRest()
    {
        const string json = """
            {"offers":[
              {"response":"upgrade","version":"7.1.5","php_version":"7.4","download":"https://downloads.wordpress.org/release/wordpress-7.1.5.zip"},
              {"response":"upgrade","version":"7.1.5","php_version":"7.4"},
              {"response":"development","version":"7.2-RC1","php_version":"7.4"},
              {"response":"development","version":"7.2-beta3"},
              {"response":"autoupdate","version":"7.0.9"},
              {"response":"autoupdate"}
            ],"translations":[]}
            """;

        List<CmsRelease> releases = WordPressFeed.ParseOffers(json);

        Assert.Equal(new[] { "7.1.5", "7.2-RC1", "7.2-beta3", "7.0.9" }, releases.Select(release => release.Version));
        Assert.Equal(CmsChannel.Latest, releases[0].Channel);
        Assert.Equal("7.4", releases[0].MinimumPhp);
        Assert.Equal("https://wordpress.org/wordpress-7.1.5.zip", releases[0].ZipUrl);
        Assert.Equal("https://wordpress.org/wordpress-7.1.5.zip.sha1", releases[0].ChecksumUrl);
        Assert.Equal(CmsChannel.ReleaseCandidate, releases[1].Channel);
        Assert.Equal(CmsChannel.Beta, releases[2].Channel);
        Assert.Equal(CmsChannel.Previous, releases[3].Channel);
        Assert.True(releases[1].IsPrerelease);
        Assert.False(releases[3].IsPrerelease);
    }

    [Fact]
    public void ParseOffers_GivesNothingForAnAnswerWithoutOffers() =>
        Assert.Empty(WordPressFeed.ParseOffers("""{"translations":[]}"""));

    [Fact]
    public void ParseStableCheck_PicksTheNewestOfEachOlderBranch()
    {
        const string json = """
            {"6.8":"insecure","6.8.5":"outdated","6.9.11":"insecure","6.9.12":"outdated","7.0":"insecure",
             "7.0.9":"outdated","7.1":"insecure","7.1.4":"insecure","7.1.5":"latest","6.7.9":"outdated",
             "6.6.8":"outdated","6.5.9":"outdated","6.4.9":"outdated"}
            """;

        List<CmsRelease> previous = WordPressFeed.ParseStableCheck(json, "7.1.5");

        Assert.Equal(new[] { "7.0.9", "6.9.12", "6.8.5", "6.7.9", "6.6.8" }, previous.Select(release => release.Version));
        Assert.All(previous, release => Assert.Equal(CmsChannel.Previous, release.Channel));
    }

    [Fact]
    public void ParseTranslations_PutsEnglishFirstAndSortsTheRestByName()
    {
        const string json = """
            {"translations":[
              {"language":"sv_SE","native_name":"Svenska","package":"https://downloads.wordpress.org/translation/core/7.1.5/sv_SE.zip"},
              {"language":"nb_NO","english_name":"Norwegian (Bokmål)","native_name":"Norsk bokmål","package":"https://downloads.wordpress.org/translation/core/7.1.5/nb_NO.zip"},
              {"language":"xx_XX","native_name":"No package"}
            ]}
            """;

        List<WordPressLanguage> languages = WordPressFeed.ParseTranslations(json);

        Assert.Equal(new[] { "en_US", "nb_NO", "sv_SE" }, languages.Select(language => language.Locale));
        Assert.Null(languages[0].PackageUrl);
        Assert.Equal("Norsk bokmål", languages[1].Name);
    }

    [Theory]
    [InlineData("7.1.5", CmsChannel.Previous, "7.1.5")]
    [InlineData("7.2", CmsChannel.Previous, "7.2")]
    [InlineData("7.2-RC1", CmsChannel.ReleaseCandidate, "7.2 RC1")]
    [InlineData("7.2-beta3", CmsChannel.Beta, "7.2 Beta 3")]
    [InlineData("7.1.6-RC2", CmsChannel.ReleaseCandidate, "7.1.6 RC2")]
    [InlineData("7.3-alpha-61234", CmsChannel.Nightly, "7.3-alpha-61234")]
    public void Classify_AndPretty_ReadWordPressVersionNames(string version, CmsChannel channel, string pretty)
    {
        Assert.Equal(channel, WordPressFeed.Classify(version));
        Assert.Equal(pretty, CmsVersions.Pretty(version));
    }

    [Fact]
    public void BuildConfig_FillsInTheLoginKeysPrefixAndDebug()
    {
        CmsPlan plan = Plan() with { TablePrefix = "shop_", IsDebug = true };

        string config = CmsInstaller.BuildConfig(ConfigSample, plan, "shop", "pa'ss", "localhost:3307");

        Assert.Contains("define( 'DB_NAME', 'shop_db' );", config, StringComparison.Ordinal);
        Assert.Contains("define( 'DB_USER', 'shop' );", config, StringComparison.Ordinal);
        Assert.Contains(@"define( 'DB_PASSWORD', 'pa\'ss' );", config, StringComparison.Ordinal);
        Assert.Contains("define( 'DB_HOST', 'localhost:3307' );", config, StringComparison.Ordinal);
        Assert.Contains("define( 'DB_CHARSET', 'utf8mb4' );", config, StringComparison.Ordinal);
        Assert.Contains("define( 'DB_COLLATE', '' );", config, StringComparison.Ordinal);
        Assert.Contains("$table_prefix = 'shop_';", config, StringComparison.Ordinal);
        Assert.Contains(
            "define( 'WP_DEBUG', true );\r\ndefine( 'WP_DEBUG_LOG', true );",
            config,
            StringComparison.Ordinal);
        Assert.DoesNotContain("put your unique phrase here", config, StringComparison.Ordinal);
        Assert.Contains("require_once ABSPATH . 'wp-settings.php';", config, StringComparison.Ordinal);
        Assert.EndsWith("\r\n", config, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildConfig_MakesDifferentKeysAndLeavesDebugOffWhenNotAsked()
    {
        string config = CmsInstaller.BuildConfig(ConfigSample, Plan(), "root", "", "localhost");

        string[] keys = config.Split("\r\n").Where(line => line.Contains("AUTH_KEY", StringComparison.Ordinal)
            || line.Contains("NONCE_SALT", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, keys.Length);
        Assert.NotEqual(
            keys[0].Replace("AUTH_KEY", "", StringComparison.Ordinal),
            keys[1].Replace("NONCE_SALT", "", StringComparison.Ordinal));
        Assert.Contains("define( 'WP_DEBUG', false );", config, StringComparison.Ordinal);
        Assert.DoesNotContain("WP_DEBUG_LOG", config, StringComparison.Ordinal);
        Assert.Contains("define( 'DB_PASSWORD', '' );", config, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("plain", "'plain'")]
    [InlineData("it's", @"'it\'s'")]
    [InlineData(@"C:\x", @"'C:\\x'")]
    public void PhpString_EscapesQuotesAndBackslashes(string text, string expected) =>
        Assert.Equal(expected, CmsInstaller.PhpString(text));

    [Fact]
    public void CreateUserSql_GrantsOnTheOneDatabaseForEveryLocalHost()
    {
        string sql = CmsInstaller.CreateUserSql("shop", "secret", "shop_db");

        Assert.Contains("CREATE USER 'shop'@'localhost' IDENTIFIED BY 'secret'", sql, StringComparison.Ordinal);
        Assert.Contains("GRANT ALL PRIVILEGES ON `shop_db`.* TO 'shop'@'127.0.0.1'", sql, StringComparison.Ordinal);
        Assert.Contains("'shop'@'::1'", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("*.*", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("\"", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void NewPassword_IsLongAndSafeOnACommandLine()
    {
        string password = CmsInstaller.NewPassword();

        Assert.Equal(20, password.Length);
        Assert.All(password, character => Assert.True(char.IsAsciiLetterOrDigit(character) || character is '-' or '_'));
        Assert.NotEqual(password, CmsInstaller.NewPassword());
    }

    [Fact]
    public void ReadInstallerAnswer_ReadsTheVersionAfterAnyNotices()
    {
        var result = new Shell.RunResult(0, "Notice: something\r\n\r\n{\"version\":\"7.1.5\"}\r\n", "", false);

        Assert.Equal("7.1.5", CmsInstaller.ReadInstallerAnswer(result));
    }

    [Fact]
    public void ReadInstallerAnswer_ThrowsWhatTheScriptReported()
    {
        var result = new Shell.RunResult(1, "<p>Error establishing a database connection</p>\n{\"error\":\"Bad login\"}\n", "", false);

        var thrown = Assert.Throws<InvalidOperationException>(() => CmsInstaller.ReadInstallerAnswer(result));
        Assert.Equal("Bad login", thrown.Message);
    }

    [Fact]
    public void ReadInstallerAnswer_ThrowsPhpsLastLineWhenTheScriptNeverAnswered()
    {
        const string errorOutput = "PHP Warning: x\nPHP Fatal error: Uncaught Error in install.php";
        var result = new Shell.RunResult(255, "", errorOutput, false);

        var thrown = Assert.Throws<InvalidOperationException>(() => CmsInstaller.ReadInstallerAnswer(result));
        Assert.Equal("PHP Fatal error: Uncaught Error in install.php", thrown.Message);
    }

    [Theory]
    [InlineData(443, "https://shop.test/")]
    [InlineData(4433, "https://shop.test:4433/")]
    public void SiteUrl_LeavesOutTheDefaultPort(int port, string expected) =>
        Assert.Equal(expected, CmsInstaller.SiteUrl("shop.test", port));

    [Theory]
    [InlineData(3306, "localhost")]
    [InlineData(3307, "localhost:3307")]
    public void DatabaseHost_LeavesOutTheDefaultPort(int port, string expected) =>
        Assert.Equal(expected, CmsInstaller.DatabaseHost(port));

    [Fact]
    public void FindProblem_AcceptsAGoodPlanAndNamesWhatIsWrong()
    {
        var sites = new List<Site> { new() { Host = "blog.test", Folder = @"C:\xampp\htdocs\blog" } };

        Assert.Null(CmsInstaller.FindProblem(Plan(), sites));
        Assert.NotNull(CmsInstaller.FindProblem(Plan() with { Host = "blog.test" }, sites));
        Assert.NotNull(CmsInstaller.FindProblem(Plan() with { Database = "shop-db" }, sites));
        Assert.NotNull(CmsInstaller.FindProblem(Plan() with { DatabaseUser = "bad user" }, sites));
        Assert.NotNull(CmsInstaller.FindProblem(Plan() with { TablePrefix = "wp-" }, sites));
        Assert.NotNull(CmsInstaller.FindProblem(Plan() with { AdminPassword = "" }, sites));
        Assert.NotNull(CmsInstaller.FindProblem(Plan() with { AdminEmail = "nobody" }, sites));
        Assert.Null(CmsInstaller.FindProblem(Plan() with { DatabaseUser = null }, sites));
    }

    [Fact]
    public void Remover_Setting_ReadsTheDatabaseLoginFromWpConfig()
    {
        string config = CmsInstaller.BuildConfig(ConfigSample, Plan(), "shop", "secret", "localhost");

        Assert.Equal("shop_db", CmsRemover.Setting(config, "DB_NAME"));
        Assert.Equal("shop", CmsRemover.Setting(config, "DB_USER"));
        Assert.Null(CmsRemover.Setting(config, "DB_SOCKET"));
        Assert.Equal("blog", CmsRemover.Setting("define(\"DB_NAME\", \"blog\");", "DB_NAME"));
    }

    [Fact]
    public void Remover_IsUserOnlyFor_AcceptsAUserMadeForTheOneDatabase()
    {
        const string grants =
            "GRANT USAGE ON *.* TO `shop`@`localhost` IDENTIFIED BY PASSWORD '*ABC'\n" +
            "GRANT ALL PRIVILEGES ON `shop_db`.* TO `shop`@`localhost`\n";

        Assert.True(CmsRemover.IsUserOnlyFor(grants, "shop_db"));

        // phpMyAdmin writes the "_" of a database name escaped; it is the same database.
        string escaped = grants.Replace("shop_db", @"shop\\_db", StringComparison.Ordinal);
        Assert.True(CmsRemover.IsUserOnlyFor(escaped, "shop_db"));
    }

    [Theory]
    [InlineData("GRANT ALL PRIVILEGES ON *.* TO `admin`@`localhost` WITH GRANT OPTION")]
    [InlineData("GRANT USAGE ON *.* TO `shop`@`localhost`\nGRANT SELECT ON `other`.* TO `shop`@`localhost`")]
    [InlineData("")]
    [InlineData("something unexpected")]
    public void Remover_IsUserOnlyFor_LeavesEveryOtherUserAlone(string grants) =>
        Assert.False(CmsRemover.IsUserOnlyFor(grants, "shop_db"));

    [Theory]
    [InlineData(@"C:\xampp\htdocs\shop", true)]
    [InlineData(@"D:\work\sites\shop", true)]
    [InlineData(@"C:\xampp\htdocs", false)]
    [InlineData(@"C:\xampp", false)]
    [InlineData(@"C:\", false)]
    [InlineData(@"C:\Users", false)]
    [InlineData(@"htdocs\shop", false)]
    public void Remover_CanDeleteFolder_RefusesDrivesAndTheXamppFolder(string folder, bool expected) =>
        Assert.Equal(expected, CmsRemover.CanDeleteFolder(folder, @"C:\xampp"));

    [Fact]
    public void ParseJoomla_TakesTheFullPackageOfEachReleaseAndSkipsDrafts()
    {
        const string json = """
            [
              {"tag_name":"6.1.0-rc1","draft":false,"prerelease":true,"assets":[
                {"browser_download_url":"https://github.com/joomla/joomla-cms/releases/download/6.1.0-rc1/Joomla_6.1.0-rc1-Release_Candidate-Full_Package.zip"}]},
              {"tag_name":"6.0.2","draft":false,"assets":[
                {"browser_download_url":"https://github.com/joomla/joomla-cms/releases/download/6.0.2/Joomla_6.0.2-Stable-Update_Package.zip"},
                {"browser_download_url":"https://github.com/joomla/joomla-cms/releases/download/6.0.2/Joomla_6.0.2-Stable-Full_Package.tar.gz"},
                {"browser_download_url":"https://github.com/joomla/joomla-cms/releases/download/6.0.2/Joomla_6.0.2-Stable-Full_Package.zip"}]},
              {"tag_name":"6.0.3","draft":true,"assets":[
                {"browser_download_url":"https://example.invalid/Joomla_6.0.3-Stable-Full_Package.zip"}]},
              {"tag_name":"5.4.2","draft":false,"assets":[
                {"browser_download_url":"https://github.com/joomla/joomla-cms/releases/download/5.4.2/Joomla_5.4.2-Stable-Full_Package.zip"}]},
              {"tag_name":"5.4.1","draft":false,"assets":[]}
            ]
            """;

        List<CmsRelease> releases = CmsFeed.ParseJoomla(json);

        Assert.Equal(new[] { "6.1.0-rc1", "6.0.2", "5.4.2" }, releases.Select(release => release.Version));
        Assert.EndsWith("Joomla_6.0.2-Stable-Full_Package.zip", releases[1].ZipUrl, StringComparison.Ordinal);
        Assert.Equal("8.3", releases[1].MinimumPhp);
        Assert.Equal("8.1", releases[2].MinimumPhp);
        Assert.Null(releases[1].ChecksumUrl);
    }

    [Fact]
    public void ParseDrupal_TakesPublishedZipsAndSkipsSnapshots()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <project><title>Drupal core</title><releases>
              <release><name>drupal 11.x-dev</name><version>11.x-dev</version><status>published</status>
                <files><file><url>https://ftp.drupal.org/files/projects/drupal-11.x-dev.zip</url><archive_type>zip</archive_type></file></files></release>
              <release><version>11.3.1</version><status>published</status>
                <files>
                  <file><url>https://ftp.drupal.org/files/projects/drupal-11.3.1.tar.gz</url><archive_type>tar.gz</archive_type></file>
                  <file><url>https://ftp.drupal.org/files/projects/drupal-11.3.1.zip</url><archive_type>zip</archive_type></file>
                </files></release>
              <release><version>11.4.0-rc1</version><status>published</status>
                <files><file><url>https://ftp.drupal.org/files/projects/drupal-11.4.0-rc1.zip</url><archive_type>zip</archive_type></file></files></release>
              <release><version>10.6.2</version><status>unpublished</status>
                <files><file><url>https://ftp.drupal.org/files/projects/drupal-10.6.2.zip</url><archive_type>zip</archive_type></file></files></release>
            </releases></project>
            """;

        List<CmsRelease> releases = CmsFeed.ParseDrupal(xml);

        Assert.Equal(new[] { "11.3.1", "11.4.0-rc1" }, releases.Select(release => release.Version));
        Assert.Equal("https://ftp.drupal.org/files/projects/drupal-11.3.1.zip", releases[0].ZipUrl);
        Assert.Equal(CmsChannel.ReleaseCandidate, releases[1].Channel);
        Assert.Empty(CmsFeed.ParseDrupal("<html>not the feed"));
    }

    [Fact]
    public void Arrange_PutsTheLatestFirstThenTheNextVersionThenOlderBranches()
    {
        List<CmsRelease> all =
        [
            Release("6.1.0-rc1", CmsChannel.ReleaseCandidate),
            Release("6.1.0-beta2", CmsChannel.Beta),
            Release("6.0.2", CmsChannel.Previous),
            Release("6.0.1", CmsChannel.Previous),
            Release("5.4.2", CmsChannel.Previous),
            Release("5.4.1", CmsChannel.Previous),
            Release("5.3.4", CmsChannel.Previous),
            Release("5.4.3-rc1", CmsChannel.ReleaseCandidate),
        ];

        List<CmsRelease> arranged = CmsFeed.Arrange(all);

        Assert.Equal(new[] { "6.0.2", "6.1.0-rc1", "5.4.2", "5.3.4" }, arranged.Select(release => release.Version));
        Assert.Equal(CmsChannel.Latest, arranged[0].Channel);
        Assert.Empty(CmsFeed.Arrange([Release("6.1.0-rc1", CmsChannel.ReleaseCandidate)]));
    }

    [Theory]
    [InlineData("5.2.3", CmsChannel.Previous)]
    [InlineData("6.1.0-rc1", CmsChannel.ReleaseCandidate)]
    [InlineData("11.2.0-beta1", CmsChannel.Beta)]
    [InlineData("11.2.0-alpha1", CmsChannel.Beta)]
    [InlineData("11.x-dev", CmsChannel.Nightly)]
    public void ChannelOf_ReadsTheVersionNamesOfEverySystem(string version, CmsChannel channel) =>
        Assert.Equal(channel, CmsFeed.ChannelOf(version));

    [Theory]
    [InlineData(CmsKind.WordPress, "<?php\n$wp_version = '7.1.5';\n$wp_db_version = 60000;", "7.1.5")]
    [InlineData(CmsKind.Joomla, "<extension type=\"file\"><name>files_joomla</name><version>5.4.2</version></extension>", "5.4.2")]
    [InlineData(CmsKind.Drupal, "class Drupal {\n  const VERSION = '11.3.1';\n}", "11.3.1")]
    public void Detector_VersionIn_ReadsEachSystemsVersionFile(CmsKind kind, string text, string expected) =>
        Assert.Equal(expected, CmsDetector.VersionIn(kind, text));

    [Fact]
    public void Remover_DatabaseLogin_ReadsJoomlasAndDrupalsConfig()
    {
        const string joomla = "<?php\nclass JConfig {\n\tpublic $dbtype = 'mysqli';\n\tpublic $user = 'blog';\n\tpublic $db = 'blog_db';\n}";
        const string drupal =
            " *   'database' => 'databasename',\n *   'username' => 'sqlusername',\n" +
            "$databases['default']['default'] = array (\n  'database' => 'docs_db',\n  'username' => 'docs',\n);";

        Assert.Equal(("blog_db", "blog"), CmsRemover.DatabaseLogin(CmsKind.Joomla, _ => joomla));
        Assert.Equal(("docs_db", "docs"), CmsRemover.DatabaseLogin(CmsKind.Drupal, _ => drupal));
    }

    [Fact]
    public void Remover_DatabaseLogin_FallsBackToThePanelsNotesBeforeTheInstallerRan()
    {
        const string notes = "Local Joomla site\r\n\r\nSite        https://blog.test/\r\n\r\nDatabase    blog_db\r\nDB user     blog\r\n";

        (string? database, string? user) = CmsRemover.DatabaseLogin(
            CmsKind.Joomla,
            file => file == CmsInstaller.LoginFileName ? notes : "");

        Assert.Equal("blog_db", database);
        Assert.Equal("blog", user);
        Assert.Equal((null, null), CmsRemover.DatabaseLogin(null, _ => ""));
    }

    [Fact]
    public void FindProblem_AsksNoLoginForASystemThatHasItsOwnInstaller()
    {
        CmsPlan joomla = Plan() with { System = CmsSystem.For(CmsKind.Joomla), AdminPassword = "", AdminEmail = "" };

        Assert.Null(CmsInstaller.FindProblem(joomla, []));
        Assert.NotNull(CmsInstaller.FindProblem(joomla with { Database = "bad name" }, []));
    }

    [Theory]
    [InlineData("shop", "shop.test", "Shop", "shop", "admin@shop.test")]
    [InlineData("  My Shop  ", "my-shop.test", "My shop", "my_shop", "admin@my-shop.test")]
    [InlineData("shop.test", "shop.test", "Shop", "shop", "admin@shop.test")]
    [InlineData("api.acme.localhost", "api.acme.localhost", "Api", "api", "admin@api.acme.localhost")]
    [InlineData("Blog & Søk!", "blog-s-k.test", "Blog s k", "blog_s_k", "admin@blog-s-k.test")]
    [InlineData("2026", "2026.test", "2026", "2026", "admin@2026.test")]
    public void SiteNames_FillTheFormFromTheName(string name, string host, string title, string database, string email)
    {
        Assert.Equal(host, SiteNames.HostFor(name));
        Assert.Equal(title, SiteNames.TitleFor(name));
        Assert.Equal(database, SiteNames.DatabaseFor(name));
        Assert.Equal(email, SiteNames.EmailFor(name));

        string folderName = database.Replace('_', '-');
        Assert.Equal(Path.Combine(@"C:\xampp", "htdocs", folderName), SiteNames.FolderFor(@"C:\xampp", name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("...")]
    public void SiteNames_GiveNothingForANameWithoutLettersOrDigits(string name)
    {
        Assert.Equal("", SiteNames.HostFor(name));
        Assert.Equal("", SiteNames.TitleFor(name));
        Assert.Equal("", SiteNames.DatabaseFor(name));
        Assert.Equal("", SiteNames.EmailFor(name));
        Assert.Equal("", SiteNames.FolderFor(@"C:\xampp", name));
    }

    [Fact]
    public void SiteNames_MakeNamesTheInstallerAccepts()
    {
        foreach (string name in new[] { "shop", "My Shop", "a--b", "Ünïcode site", "x.y.z" })
        {
            CmsPlan plan = Plan() with
            {
                Host = SiteNames.HostFor(name),
                Database = SiteNames.DatabaseFor(name),
                DatabaseUser = SiteNames.DatabaseFor(name),
                AdminEmail = SiteNames.EmailFor(name),
            };

            Assert.Null(CmsInstaller.FindProblem(plan, []));
        }
    }

    [Fact]
    public void CmsSystem_KnowsThreeSystemsAndOnlyInstallsWordPressItself()
    {
        Assert.Equal(new[] { CmsKind.WordPress, CmsKind.Joomla, CmsKind.Drupal }, CmsSystem.All.Select(system => system.Kind));
        Assert.Same(CmsSystem.WordPress, CmsSystem.For(CmsKind.WordPress));
        Assert.True(CmsSystem.WordPress.IsInstalledByPanel);
        Assert.All(
            CmsSystem.All.Where(system => !system.IsInstalledByPanel),
            system =>
            {
                Assert.NotEmpty(system.InstallerPath);
                Assert.NotEmpty(system.MarkerFile);
                Assert.NotEmpty(system.AdminLabel);
            });
        Assert.Equal("Joomla", CmsSystem.For(CmsKind.Joomla).ToString());
    }

    [Fact]
    public void InstalledCms_LabelLeavesOutAMissingVersion()
    {
        Assert.Equal("Drupal 11.3.1", new InstalledCms(CmsSystem.For(CmsKind.Drupal), "11.3.1").Label);
        Assert.Equal("Drupal", new InstalledCms(CmsSystem.For(CmsKind.Drupal), "").Label);
    }

    [Fact]
    public void CmsRelease_FlagsAndChecksumFollowTheChannelAndTheHost()
    {
        CmsRelease latest = new("7.1.5", CmsChannel.Latest, WordPressFeed.ZipUrlFor("7.1.5"), "7.4");
        CmsRelease candidate = latest with { Version = "7.2-RC1", Channel = CmsChannel.ReleaseCandidate };
        CmsRelease older = latest with { Version = "7.0.9", Channel = CmsChannel.Previous };
        const string nightlyUrl = "https://wordpress.org/nightly-builds/wordpress-latest.zip";
        CmsRelease nightly = new("nightly", CmsChannel.Nightly, nightlyUrl, null);
        CmsRelease joomla = Release("6.0.2", CmsChannel.Latest);

        Assert.True(latest.IsLatest);
        Assert.False(latest.IsPrerelease);
        Assert.True(candidate.IsPrerelease);
        Assert.True(nightly.IsPrerelease);
        Assert.True(latest.HasChannelText);
        Assert.False(older.HasChannelText);
        Assert.Equal("7.2 RC1", candidate.Label);
        Assert.Equal("7.0.9", older.ToString());
        Assert.EndsWith(".zip.sha1", latest.ChecksumUrl, StringComparison.Ordinal);
        Assert.Null(nightly.ChecksumUrl);
        Assert.Null(joomla.ChecksumUrl);
    }

    [Fact]
    public void CmsStepRow_TellsTheWindowWhenItsStateOrDetailChanges()
    {
        var row = new CmsStepRow(CmsStep.Download, "Download WordPress 7.1.5", "");
        var changed = new List<string?>();
        row.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        Assert.True(row.IsWaiting);
        Assert.False(row.HasDetail);

        row.State = StepState.Running;
        Assert.True(row.IsRunning);
        Assert.False(row.IsWaiting);

        row.State = StepState.Done;
        row.Detail = "31.4 MB";
        Assert.True(row.IsDone);
        Assert.True(row.HasDetail);

        row.State = StepState.Failed;
        Assert.True(row.IsFailed);
        Assert.False(row.IsDone);
        Assert.Contains(nameof(CmsStepRow.IsRunning), changed);
        Assert.Contains(nameof(CmsStepRow.IsDone), changed);
        Assert.Contains(nameof(CmsStepRow.IsFailed), changed);
        Assert.Contains(nameof(CmsStepRow.HasDetail), changed);
    }

    [Fact]
    public void Feeds_GiveNothingForAnswersInAnotherShape()
    {
        Assert.Empty(CmsFeed.ParseJoomla("""{"message":"API rate limit exceeded"}"""));
        Assert.Empty(CmsFeed.ParseJoomla("[]"));
        Assert.Empty(CmsFeed.ParseDrupal("<project><title>Drupal core</title></project>"));
        Assert.Empty(WordPressFeed.ParseStableCheck("[]", "7.1.5"));
        Assert.Single(WordPressFeed.ParseTranslations("{}"));
    }

    [Fact]
    public void BuildConfig_KeepsUnixLineBreaksWhenTheSampleHasThem()
    {
        string sample = ConfigSample.Replace("\r\n", "\n", StringComparison.Ordinal);

        string config = CmsInstaller.BuildConfig(sample, Plan() with { IsDebug = true }, "shop", "secret", "localhost");

        Assert.DoesNotContain("\r", config, StringComparison.Ordinal);
        Assert.Contains(
            "define( 'WP_DEBUG', true );\ndefine( 'WP_DEBUG_LOG', true );",
            config,
            StringComparison.Ordinal);
    }

    private static CmsRelease Release(string version, CmsChannel channel) =>
        new(version, channel, $"https://example.invalid/{version}.zip", null);

    private static CmsPlan Plan() => new()
    {
        System = CmsSystem.WordPress,
        Host = "shop.test",
        Title = "Shop",
        Folder = Path.Combine(Path.GetTempPath(), "XamppControlTests", "wordpress-" + Guid.NewGuid().ToString("N")),
        Release = new CmsRelease("7.1.5", CmsChannel.Latest, WordPressFeed.ZipUrlFor("7.1.5"), "7.4"),
        Language = WordPressLanguage.English,
        Database = "shop_db",
        DatabaseUser = "shop",
        TablePrefix = "wp_",
        AdminUser = "admin",
        AdminEmail = "admin@shop.test",
        AdminPassword = "secret",
    };

    [Theory]
    [InlineData("shop_db", true)]
    [InlineData("mysql", false)]
    [InlineData("MySQL", false)]
    [InlineData("information_schema", false)]
    [InlineData("phpmyadmin", false)]
    [InlineData("shop`; DROP", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Remover_IsDroppable_RefusesSystemDatabasesAndUnsafeNames(string? database, bool expected) =>
        Assert.Equal(expected, CmsRemover.IsDroppable(database));
}
