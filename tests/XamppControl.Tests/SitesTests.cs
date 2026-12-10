using XamppControl.Core;
using XamppControl.Php;
using XamppControl.Sites;
using XamppControl.Updates;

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
}
