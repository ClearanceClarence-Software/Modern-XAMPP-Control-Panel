using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.Php;
using XamppControl.Sites;
using XamppControl.Updates;
using XamppControl.ViewModels;

namespace XamppControl.Tests;

public sealed class SitesTests
{
    [Fact]
    public void BuildBlock_PutsLocalhostFirstAndHttpsHostsInsideTheSslModuleCheck()
    {
        var sites = new List<Site>
        {
            new() { Host = "shop.test", Folder = @"C:\projects\shop\public", UseHttps = true },
            new() { Host = "plain.test", Folder = @"C:\projects\plain", UseHttps = false },
        };

        string block = VirtualHosts.BuildBlock(sites, "C:/xampp/htdocs", 80, 443, includeHttps: true);

        int localhostIndex = block.IndexOf("ServerName localhost", StringComparison.Ordinal);
        int shopIndex = block.IndexOf("ServerName shop.test", StringComparison.Ordinal);
        int sslIndex = block.IndexOf("<IfModule ssl_module>", StringComparison.Ordinal);
        Assert.True(localhostIndex >= 0 && localhostIndex < shopIndex);
        Assert.True(sslIndex > shopIndex);
        Assert.Contains("<VirtualHost *:443>", block, StringComparison.Ordinal);
        Assert.Contains("DocumentRoot \"C:/projects/shop/public\"", block, StringComparison.Ordinal);
        Assert.Contains("Require all granted", block, StringComparison.Ordinal);
        Assert.Equal(0, CountOf(block, "<VirtualHost *:443>\r\n    ServerName plain.test"));
        Assert.StartsWith("# BEGIN Modern XAMPP Control Panel sites", block, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteBlock_ReplacesOnlyThePanelsBlock()
    {
        string folder = Path.Combine(Path.GetTempPath(), "XamppControlTests");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".conf");
        try
        {
            File.WriteAllText(path,
                "# user's own\r\n<VirtualHost *:80>\r\n    ServerName mine.test\r\n</VirtualHost>\r\n");
            string first = BlockFor("a.test");
            string second = BlockFor("b.test");

            VirtualHosts.WriteBlock(path, first);
            VirtualHosts.WriteBlock(path, second);
            string text = File.ReadAllText(path);

            Assert.Contains("ServerName b.test", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ServerName a.test", text, StringComparison.Ordinal);
            Assert.Contains("ServerName mine.test", text, StringComparison.Ordinal);
            Assert.Equal(1, CountOf(text, "# BEGIN Modern XAMPP Control Panel sites"));

            VirtualHosts.WriteBlock(path, null);
            Assert.DoesNotContain("Modern XAMPP Control Panel", File.ReadAllText(path), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("Include conf/extra/httpd-vhosts.conf", false)]
    [InlineData("#Include conf/extra/httpd-vhosts.conf", true)]
    [InlineData("# Include \"C:/xampp/apache/conf/extra/httpd-vhosts.conf\"", true)]
    public void EnsureIncluded_UncommentsAnExistingIncludeInstead(string line, bool expectChange)
    {
        string folder = Path.Combine(Path.GetTempPath(), "XamppControlTests");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".conf");
        try
        {
            File.WriteAllText(path, "Listen 80\r\n" + line + "\r\n");

            bool changed = VirtualHosts.EnsureIncluded(path);
            string[] lines = File.ReadAllLines(path);

            Assert.Equal(expectChange, changed);
            Assert.Equal(1, lines.Count(line => line.Contains("httpd-vhosts.conf", StringComparison.Ordinal)));
            Assert.DoesNotContain(lines, line => line.TrimStart().StartsWith('#')
                && line.Contains("httpd-vhosts.conf", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void WithHosts_AddsReplacesAndRemovesTheBlock()
    {
        const string original = "# Copyright (c) 1993-2009 Microsoft Corp.\r\n127.0.0.1       localhost\r\n";

        string withTwo = HostsFile.WithHosts(original, ["a.test", "b.test"]);
        string withOne = HostsFile.WithHosts(withTwo, ["c.test"]);
        string withNone = HostsFile.WithHosts(withOne, []);

        Assert.Contains("127.0.0.1\ta.test", withTwo, StringComparison.Ordinal);
        Assert.Contains("::1\tb.test", withTwo, StringComparison.Ordinal);
        Assert.Contains("c.test", withOne, StringComparison.Ordinal);
        Assert.DoesNotContain("a.test", withOne, StringComparison.Ordinal);
        Assert.Equal(1, CountOf(withOne, "# BEGIN Modern XAMPP Control Panel sites"));
        Assert.Equal(original, withNone);
    }

    [Theory]
    [InlineData("myproject.test", true)]
    [InlineData("sub.myproject.test", true)]
    [InlineData("localhost", false)]
    [InlineData("my project.test", false)]
    [InlineData("noDot", false)]
    public void FindProblem_ChecksHostNames(string host, bool isValid)
    {
        var sites = new List<Site> { new() { Host = host, Folder = @"C:\projects\x", UseHttps = true } };
        Assert.Equal(isValid, SiteSetup.FindProblem(sites) is null);
    }

    [Fact]
    public void FindProblem_RequiresHttpsForPreloadedDomains()
    {
        var sites = new List<Site> { new() { Host = "myproject.dev", Folder = @"C:\projects\x", UseHttps = false } };
        Assert.NotNull(SiteSetup.FindProblem(sites));
    }

    private static string BlockFor(string host) =>
        VirtualHosts.BuildBlock([new Site { Host = host, Folder = @"C:\" + host }], "C:/htdocs", 80, 443, false);

    private static int CountOf(string text, string part)
    {
        int count = 0;
        for (int index = text.IndexOf(part, StringComparison.Ordinal); index >= 0;
             index = text.IndexOf(part, index + part.Length, StringComparison.Ordinal))
        {
            count++;
        }
        return count;
    }

    [Fact]
    public void BuildBlock_SendsASiteWithItsOwnPhpToThatVersionsHelper()
    {
        var sites = new List<Site>
        {
            new() { Host = "new.test", Folder = @"C:\sites\new", UseHttps = false },
            new() { Host = "old.test", Folder = @"C:\sites\old", UseHttps = false, Php = "7.4.33" },
        };

        string block = VirtualHosts.BuildBlock(sites, "C:/xampp/htdocs", 80, 443, includeHttps: false);

        Assert.Contains("LoadModule proxy_fcgi_module modules/mod_proxy_fcgi.so", block);
        Assert.Single(block.Split("SetHandler \"proxy:fcgi://127.0.0.1:9074\"")[1..]);
        int oldHost = block.IndexOf("ServerName old.test", StringComparison.Ordinal);
        Assert.True(block.IndexOf("proxy:fcgi", StringComparison.Ordinal) > oldHost);
    }

    [Fact]
    public void BuildBlock_LeavesTheProxyOutWhenEverySiteRunsOnTheDefaultPhp()
    {
        var sites = new List<Site> { new() { Host = "new.test", Folder = @"C:\sites\new", UseHttps = false } };

        string block = VirtualHosts.BuildBlock(sites, "C:/xampp/htdocs", 80, 443, includeHttps: false);

        Assert.DoesNotContain("proxy", block);
    }

    [Theory]
    [InlineData("7.4.33", "7.4", 9074)]
    [InlineData("8.3.29", "8.3", 9083)]
    [InlineData("8.5", "8.5", 9085)]
    public void SitePhp_NamesTheBranchAndItsPort(string version, string branch, int port)
    {
        Assert.Equal(branch, SitePhp.Branch(version));
        Assert.Equal(port, SitePhp.Port(version));
    }

    [Fact]
    public void SitePhp_InUse_ListsEachBranchOnceNewestFirst()
    {
        var sites = new List<Site>
        {
            new() { Host = "a.test", Php = "7.4.33" },
            new() { Host = "b.test" },
            new() { Host = "c.test", Php = "8.3.29" },
            new() { Host = "d.test", Php = "7.4.33" },
        };

        Assert.Equal(new[] { "8.3.29", "7.4.33" }, SitePhp.InUse(sites));
        Assert.Equal("8.3, 7.4", SitePhp.Summary(sites));
    }

    [Fact]
    public void SitePhp_Pick_TakesTheExactVersionOrElseTheNewestOfItsBranch()
    {
        var installed = new List<InstalledVersion>
        {
            new(Component.Php, "8.5.13", @"C:\xampp\php", IsActive: true),
            new(Component.Php, "8.3.30", @"C:\xampp\versions\php\8.3.30", IsActive: false),
            new(Component.Php, "8.3.29", @"C:\xampp\versions\php\8.3.29", IsActive: false),
        };

        Assert.Equal("8.3.29", SitePhp.Pick(installed, "8.3.29")?.Version);
        Assert.Equal("8.3.30", SitePhp.Pick(installed, "8.3.12")?.Version);
        Assert.Null(SitePhp.Pick(installed, "7.4.33"));
        Assert.Null(SitePhp.Pick(installed, ""));
    }

    [Fact]
    public void WithOldBranches_AddsTheOldOnesTheFeedNoLongerLists()
    {
        var current = new List<PhpBranch>
        {
            new("8.5", "8.5.13", "https://example.test/php-8.5.13.zip", null),
            new("8.0", "8.0.31", "https://example.test/php-8.0.31.zip", null),
        };

        List<PhpBranch> all = ReleaseFeeds.WithOldBranches(current);

        Assert.Equal("8.5", all[0].Branch);
        Assert.Single(all, branch => branch.Branch == "8.0");
        Assert.False(all.Single(branch => branch.Branch == "8.0").IsOld);
        PhpBranch oldest = all.Single(branch => branch.Branch == "5.6");
        Assert.True(oldest.IsOld);
        Assert.EndsWith("archives/php-5.6.40-Win32-VC11-x64.zip", oldest.ZipUrl);
    }

    [Fact]
    public void WithSiteDefaults_SetsTheExtensionFolderAndSwitchesOnWhatTheBuildHas()
    {
        string template = string.Join("\r\n",
            "; extension_dir = \"./\"",
            "; extension_dir = \"ext\"",
            ";extension=php_mysqli.dll",
            ";extension=php_snmp.dll",
            ";extension=curl",
            ";extension=intl",
            "");

        string ini = PhpUpdater.WithSiteDefaults(template, @"C:\xampp\versions\php\5.6.40\ext", name => name != "intl");

        Assert.Equal(
            string.Join("\r\n",
                "; extension_dir = \"./\"",
                "extension_dir = \"C:\\xampp\\versions\\php\\5.6.40\\ext\"",
                "extension=php_mysqli.dll",
                ";extension=php_snmp.dll",
                "extension=curl",
                ";extension=intl",
                ""),
            ini);
    }

    [Theory]
    [InlineData("5.6.40", true)]
    [InlineData("7.4.33", true)]
    [InlineData("8.3.29", false)]
    public void InstalledVersion_AnOldPhpCannotBecomeTheDefault(string version, bool isOld)
    {
        var build = new InstalledVersion(Component.Php, version, @"C:\xampp\versions\php\" + version, IsActive: false);

        Assert.Equal(isOld, build.IsOldPhp);
        Assert.Equal(!isOld, build.CanSwitch);
    }

    [Fact]
    public void Imagick_ParseVersions_KeepsStableVersionsNewestFirst()
    {
        string listing = "<a href=\"3.7.0/\">3.7.0/</a> <a href=\"3.8.1/\">3.8.1/</a> "
            + "<a href=\"3.8.0RC2/\">3.8.0RC2/</a> <a href=\"3.8.0/\">3.8.0/</a>";

        Assert.Equal(new[] { "3.8.1", "3.8.0", "3.7.0" }, PeclInstaller.ParseVersions(listing));
    }

    [Fact]
    public void Imagick_ZipUrl_NamesTheBuildForThePhp()
    {
        var php = new PhpBuildInfo("8.5.13", "8.5", "vs17");

        Assert.Equal(
            "https://downloads.php.net/~windows/pecl/releases/imagick/3.8.1/php_imagick-3.8.1-8.5-ts-vs17-x64.zip",
            PeclInstaller.ZipUrl("imagick", "3.8.1", php));
    }

    [Fact]
    public void PowerShellArguments_PutTheFoldersFirstOnThePathAndStartInTheFolder()
    {
        string arguments = Shell.PowerShellArguments(@"C:\sites\it's", [@"C:\xampp\php", @"C:\xampp\mysql\bin"]);

        Assert.Equal(
            "-NoExit -Command \"$env:PATH = 'C:\\xampp\\php;C:\\xampp\\mysql\\bin;' + $env:PATH; "
            + "Set-Location -LiteralPath 'C:\\sites\\it''s'\"",
            arguments);
    }

    [Fact]
    public void NginxConfig_ServesLocalhostAndEverySiteWithItsOwnPhp()
    {
        var sites = new List<Site>
        {
            new() { Host = "new.test", Folder = @"C:\sites\new", UseHttps = true },
            new() { Host = "old.test", Folder = @"C:\sites\old", UseHttps = false, Php = "7.4.33" },
        };

        string config = NginxConfig.Build(
            @"C:\xampp", sites, 80, 443, 9085, (@"C:\xampp\apache\conf\ssl.crt\server.crt", @"C:\xampp\apache\conf\ssl.key\server.key"));

        Assert.Contains("listen 80 default_server;", config);
        Assert.Contains("root \"C:/xampp/htdocs\";", config);
        Assert.Contains("alias \"C:/xampp/phpMyAdmin/\";", config);
        Assert.Contains("ssl_certificate \"C:/xampp/apache/conf/ssl.crt/server.crt\";", config);

        string newSite = config[config.IndexOf("server_name new.test;", StringComparison.Ordinal)..];
        newSite = newSite[..newSite.IndexOf("    server {", StringComparison.Ordinal)];
        Assert.Contains("root \"C:/sites/new\";", newSite);
        Assert.Contains("fastcgi_pass 127.0.0.1:9085;", newSite);

        string oldSite = config[config.IndexOf("server_name old.test;", StringComparison.Ordinal)..];
        Assert.Contains("fastcgi_pass 127.0.0.1:9074;", oldSite);
        Assert.DoesNotContain("listen 443 ssl;", oldSite);
        Assert.EndsWith("    include custom/*.conf;\r\n}\r\n", config);
    }

    [Fact]
    public void NginxConfig_WithoutACertificateServesHttpOnly()
    {
        string config = NginxConfig.Build(@"C:\xampp", [new Site { Host = "a.test", Folder = @"C:\a" }], 8080, 4433, 9085, null);

        Assert.Contains("listen 8080;", config);
        Assert.DoesNotContain("ssl", config);
    }

    [Fact]
    public void PhpMyAdmin_ParseVersionText_ReadsTheVersionAndBuildsTheZipAddress()
    {
        PhpMyAdminRelease? release = PhpMyAdminUpdater.ParseVersionText(
            "5.2.3\n2025-10-08\nhttps://files.phpmyadmin.net/phpMyAdmin/5.2.3/phpMyAdmin-5.2.3-all-languages.zip\n");

        Assert.NotNull(release);
        Assert.Equal("5.2.3", release.Version);
        Assert.Equal(
            "https://files.phpmyadmin.net/phpMyAdmin/5.2.3/phpMyAdmin-5.2.3-all-languages.zip", release.ZipUrl);
        Assert.Null(PhpMyAdminUpdater.ParseVersionText("<html>Not found</html>"));
        Assert.Null(PhpMyAdminUpdater.ParseVersionText(""));
    }

    [Theory]
    [InlineData("RELEASE-DATE-5.2.1", "5.2.1")]
    [InlineData("release-date-6.0.0", "6.0.0")]
    [InlineData("README", null)]
    public void PhpMyAdmin_VersionOf_ReadsTheReleaseMark(string fileName, string? expected)
    {
        Assert.Equal(expected, PhpMyAdminUpdater.VersionOf(fileName));
    }

    [Fact]
    public void Nginx_ParseDownloadPage_PicksTheNewestStableRelease()
    {
        string page = "<a href=\"/download/nginx-1.29.4.zip\">nginx/Windows-1.29.4</a> "
            + "<a href=\"/download/nginx-1.28.1.zip\">nginx/Windows-1.28.1</a> "
            + "<a href=\"/download/nginx-1.26.3.zip\">nginx/Windows-1.26.3</a>";

        NginxRelease? release = NginxUpdater.ParseDownloadPage(page);

        Assert.Equal("1.28.1", release?.Version);
        Assert.Equal("https://nginx.org/download/nginx-1.28.1.zip", release?.ZipUrl);
        Assert.Null(NginxUpdater.ParseDownloadPage("<html></html>"));
    }

    [Fact]
    public void ModuleCatalog_LeavesHiddenModulesOut()
    {
        var settings = new AppSettings { HiddenModules = ["mercury", "Tomcat"] };

        List<string> names = ModuleCatalog.Create(@"C:\no-xampp-here", settings).Select(driver => driver.DisplayName).ToList();

        Assert.DoesNotContain("Mercury", names);
        Assert.DoesNotContain("Tomcat", names);
        Assert.Contains("Apache", names);
        Assert.Contains("Mailpit", names);
    }

    [Fact]
    public void ExtraTools_ReadTheNewestVersionsFromTheSitesAnswers()
    {
        string composer = "{\"stable\":[{\"path\":\"/download/2.9.1/composer.phar\",\"version\":\"2.9.1\",\"min-php\":70205}],"
            + "\"preview\":[{\"version\":\"2.10.0-RC1\"}]}";

        Assert.Equal("2.9.1", ExtraTools.ParseComposerVersions(composer));
        Assert.Null(ExtraTools.ParseComposerVersions("{\"stable\":[]}"));
        Assert.Equal("2.12.0", ExtraTools.ParseGitHubTag("{\"tag_name\":\"v2.12.0\",\"name\":\"Version 2.12.0\"}"));
        Assert.Null(ExtraTools.ParseGitHubTag("{\"message\":\"Not Found\"}"));
    }

    [Fact]
    public void Pecl_NamesFilesAndNeedsPerPackage()
    {
        var php = new PhpBuildInfo("8.5.13", "8.5", "vs17");

        Assert.Equal("php_apcu.dll", PeclInstaller.DllName("apcu"));
        Assert.Equal(
            "https://downloads.php.net/~windows/pecl/releases/redis/6.3.0/php_redis-6.3.0-8.5-ts-vs17-x64.zip",
            PeclInstaller.ZipUrl("redis", "6.3.0", php));
        Assert.Equal(new[] { "igbinary" }, PeclInstaller.Needs("redis"));
        Assert.Empty(PeclInstaller.Needs("apcu"));
    }

    [Fact]
    public void Pecl_IsLoaded_FindsTheModuleAsAWholeLine()
    {
        string modules = "[PHP Modules]\r\napcu\r\nCore\r\nredis\r\n";

        Assert.True(PeclInstaller.IsLoaded(modules, "redis"));
        Assert.True(PeclInstaller.IsLoaded(modules, "APCu"));
        Assert.False(PeclInstaller.IsLoaded(modules, "imagick"));
        Assert.False(PeclInstaller.IsLoaded(modules, "red"));
    }

    [Fact]
    public void ExtraTools_SplitsToolsFromExtensions()
    {
        Assert.Equal("redis", ExtraTools.PackageOf(ExtraKind.Redis));
        Assert.True(ExtraTools.IsExtension(ExtraKind.Apcu));
        Assert.False(ExtraTools.IsExtension(ExtraKind.Cloudflared));
        Assert.Equal(4, ExtraTools.All.Count(kind => !ExtraTools.IsExtension(kind)));
        Assert.Equal(3, ExtraTools.All.Count(ExtraTools.IsExtension));
    }

    [Fact]
    public void PhpSettingRow_ListsTheUsualValuesAndTheCurrentOne()
    {
        var usual = new PhpSettingRow("display_errors", "Display errors", "", "On");
        var own = new PhpSettingRow("memory_limit", "Memory limit", "", "768M");
        var unset = new PhpSettingRow("max_input_vars", "Max input variables", "", "");

        Assert.Equal(new[] { "On", "Off" }, usual.Choices);
        Assert.Equal("768M", own.Choices[0]);
        Assert.Contains("512M", own.Choices);
        Assert.Equal(new[] { "1000", "3000", "5000", "10000" }, unset.Choices);
    }

    [Fact]
    public void PhpInfoPage_Build_SwapsTheStyleAndAddsTheScriptKeepingPhpsValues()
    {
        string phpinfo = "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head>\n<style type=\"text/css\">\nbody {color: #222;}\n</style>\n"
            + "<title>phpinfo()</title></head><body><div class=\"center\"><table><tr><td class=\"e\">memory_limit</td>"
            + "<td class=\"v\">512M</td></tr></table></div></body></html>";
        var texts = new Dictionary<string, string> { ["title"] = "PHP info </script>" };

        string page = PhpInfoPage.Build(
            phpinfo, "td { width: $1; }", "run();", isDark: true, "data:image/png;base64,AAAA", texts,
            "{\"xdebug\":\"3.4.0\",\"Core\":false}", "original.html");

        Assert.Contains("<html data-theme=\"dark\" xmlns=", page);
        Assert.DoesNotContain("color: #222", page);
        Assert.Contains("<style>td { width: $1; }</style>", page);
        Assert.Contains("<td class=\"v\">512M</td>", page);
        Assert.Contains("<script>run();</script></body></html>", page);
        Assert.Contains("window.PANEL_ICON = \"data:image/png;base64,AAAA\"", page);
        Assert.DoesNotContain("PHP info </script>", page);
        Assert.Contains("window.PANEL_MODULES = {\"xdebug\":\"3.4.0\",\"Core\":\"\"};", page);
        Assert.Contains("window.PANEL_RAW = \"original.html\";", page);
    }

    [Theory]
    [InlineData("stop", "stop")]
    [InlineData(" Leave ", "leave")]
    [InlineData("ask", "ask")]
    [InlineData("sometimes", "ask")]
    [InlineData(null, "ask")]
    public void QuitChoice_Normalize_KeepsTheThreeChoicesAndAsksForAnythingElse(string? value, string expected)
    {
        Assert.Equal(expected, QuitChoice.Normalize(value));
    }

    [Fact]
    public void PhpInfoPage_Build_TakesAListOfExtensionsThatIsNotOneAsEmpty()
    {
        var texts = new Dictionary<string, string>();

        string page = PhpInfoPage.Build("<html><head></head><body></body></html>", "", "", isDark: false, "", texts, "Warning: nope");

        Assert.Contains("window.PANEL_MODULES = {};", page);
        Assert.Contains("window.PANEL_RAW = \"\";", page);
    }
}
