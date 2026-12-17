using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using XamppControl.Cms;
using XamppControl.Core;
using XamppControl.Databases;
using XamppControl.Modules;
using XamppControl.Php;
using XamppControl.Sites;
using XamppControl.Updates;
using XamppControl.ViewModels;

namespace XamppControl.Doctor;

/// <summary>How a check came out.</summary>
public enum DoctorState
{
    /// <summary>Nothing to do.</summary>
    Ok,

    /// <summary>Works and is as XAMPP ships it, but could be safer; a suggestion, not a fault.</summary>
    Advice,

    /// <summary>Works, but something is worth a look.</summary>
    Warning,

    /// <summary>Something is broken or will fail.</summary>
    Problem,
}

/// <summary>What the panel can do about a finding.</summary>
public enum DoctorFix
{
    /// <summary>Nothing; the detail says what the user can do.</summary>
    None,

    /// <summary>Repair MySQL's data (<see cref="MySqlRepair"/>).</summary>
    RepairMySql,

    /// <summary>Start the module, which brings up the port conflict question with its ways out.</summary>
    SolvePorts,

    /// <summary>Write the sites' names to the hosts file.</summary>
    WriteHosts,

    /// <summary>Make Windows trust the local certificate authority.</summary>
    TrustAuthority,

    /// <summary>Open Microsoft's download of the Visual C++ runtime.</summary>
    DownloadRuntime,

    /// <summary>Give MySQL's root a password (<see cref="SecurityFixes.SetRootPasswordAsync"/>).</summary>
    SetRootPassword,

    /// <summary>Make MySQL answer this PC only (<see cref="SecurityFixes.LimitMySqlToThisPcAsync"/>).</summary>
    LimitMySql,

    /// <summary>Switch off the php.ini setting that stops apps from changing their sessions (<see cref="PhpSessionGuard"/>).</summary>
    PhpSessions,
}

/// <summary>One line of the Doctor's report.</summary>
/// <param name="Title">What was checked, e.g. "Apache configuration".</param>
/// <param name="State">How it came out.</param>
/// <param name="Detail">What was found, and what to do when the panel has no fix.</param>
/// <param name="Fix">What the panel can do about it.</param>
/// <param name="Subject">What the fix acts on: the module's name for <see cref="DoctorFix.SolvePorts"/>.</param>
public sealed record DoctorFinding(
    string Title,
    DoctorState State,
    string Detail,
    DoctorFix Fix = DoctorFix.None,
    string Subject = "");

/// <summary>
/// The Doctor: every check the panel knows, run in one go. It only looks; a fix runs when the user asks for it.
/// </summary>
public static partial class DoctorChecks
{
    /// <summary>Where the Visual C++ runtime Apache, PHP and MariaDB need is downloaded from.</summary>
    public const string RuntimeDownloadUrl = "https://aka.ms/vs/17/release/vc_redist.x64.exe";

    private const string MockDamage =
        "[ERROR] mysqld.exe: Aria recovery failed. Please run aria_chk -r on all Aria tables";

    private const int LogTailLines = 40;
    private const int SystemPid = 4;

    private static readonly string[] _portModules = ["Apache", NginxDriver.Name, "MySQL"];

    /// <summary>Runs every check.</summary>
    /// <param name="main">The panel: its XAMPP folder, modules, settings and sites.</param>
    /// <returns>The findings in a fixed order, the same on every run, so the report doesn't jump around.</returns>
    public static async Task<List<DoctorFinding>> RunAsync(MainViewModel main)
    {
        if (MockMachine.IsActive)
        {
            await Task.Delay(MockMachine.ActionDelay);
            return MockFindings();
        }

        var findings = new List<DoctorFinding>();
        if (!main.HasXampp)
        {
            findings.Add(new DoctorFinding(
                Loc.T("Doctor.XamppFolder"),
                DoctorState.Problem,
                Loc.T("Doctor.XamppFolderMissing", main.Root)));
            return findings;
        }

        findings.Add(new DoctorFinding(Loc.T("Doctor.XamppFolder"), DoctorState.Ok, main.Root));
        findings.Add(CheckRuntime());
        findings.AddRange(await Task.Run(() => CheckPorts(main)));
        findings.Add(await CheckApacheConfigAsync(main));
        findings.Add(await Task.Run(() => CheckMySqlData(main)));
        if (await Task.Run(() => CheckPhpSessions(main)) is { } sessions)
        {
            findings.Add(sessions);
        }
        if (main.Settings.Sites.Count > 0)
        {
            findings.Add(await Task.Run(() => CheckHosts(main.Settings.Sites)));
            findings.Add(await Task.Run(() => CheckAuthority(main.Settings.Sites)));
            findings.AddRange(await Task.Run(() => CheckSites(main)));
        }
        findings.AddRange(await CheckSecurityAsync(main));
        return findings;
    }

    /// <summary>The site names the hosts file doesn't point at this PC.</summary>
    /// <param name="hostsText">The hosts file's text.</param>
    /// <param name="hostNames">The names the sites need.</param>
    /// <returns>The names without a line of their own; comment lines don't count.</returns>
    internal static List<string> MissingHosts(string hostsText, IEnumerable<string> hostNames)
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in hostsText.Split('\n'))
        {
            string entry = line.Split('#')[0];
            string[] parts = entry.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string name in parts.Skip(1))
            {
                known.Add(name);
            }
        }
        return hostNames.Where(name => !known.Contains(name)).ToList();
    }

    /// <summary>The oldest PHP a WordPress copy runs on, as it states itself.</summary>
    /// <param name="versionFile">The text of <c>wp-includes\version.php</c>.</param>
    /// <returns>The version, e.g. "7.4"; null when the file doesn't say.</returns>
    internal static string? RequiredPhp(string versionFile)
    {
        Match match = RequiredPhpLine().Match(versionFile);
        return match.Success ? match.Groups["version"].Value : null;
    }

    /// <summary>The installed PHP builds whose php.ini stops apps from changing their session settings.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <returns>The builds, the active one and those parked for single sites.</returns>
    internal static List<InstalledVersion> PhpWithBlockedSessions(string root) =>
        VersionStore.List(root, Component.Php)
            .Where(php => PhpSessionGuard.Blocks(php.Path, php.Version))
            .ToList();

    /// <summary>
    /// Whether apps can change their session settings: on PHP 8.5 and newer they cannot while php.ini has
    /// session.upload_progress.enabled on, and phpMyAdmin then fails with an error page.
    /// </summary>
    /// <param name="main">The panel.</param>
    /// <returns>The finding; null when no installed PHP is new enough for the question to come up.</returns>
    private static DoctorFinding? CheckPhpSessions(MainViewModel main)
    {
        List<InstalledVersion> installed = VersionStore.List(main.Root, Component.Php);
        if (!installed.Any(php => PhpSessionGuard.Applies(php.Version)))
        {
            return null;
        }

        string title = Loc.T("Doctor.PhpSessions");
        List<InstalledVersion> blocked = PhpWithBlockedSessions(main.Root);
        return blocked.Count == 0
            ? new DoctorFinding(title, DoctorState.Ok, Loc.T("Doctor.PhpSessionsFine"))
            : new DoctorFinding(
                title,
                DoctorState.Problem,
                Loc.T("Doctor.PhpSessionsBlocked", string.Join(", ", blocked.Select(php => "PHP " + php.Version))),
                DoctorFix.PhpSessions);
    }

    /// <summary>Whether the Visual C++ runtime the servers are built against is installed.</summary>
    /// <returns>The finding.</returns>
    private static DoctorFinding CheckRuntime()
    {
        string title = Loc.T("Doctor.Runtime");
        bool isInstalled = File.Exists(Path.Combine(Environment.SystemDirectory, "vcruntime140.dll"));
        return isInstalled
            ? new DoctorFinding(title, DoctorState.Ok, Loc.T("Doctor.RuntimeInstalled"))
            : new DoctorFinding(title, DoctorState.Problem, Loc.T("Doctor.RuntimeMissing"), DoctorFix.DownloadRuntime);
    }

    /// <summary>For Apache and MySQL: whether another program holds a port they are set to use.</summary>
    /// <param name="main">Supplies the modules and their ports.</param>
    /// <returns>One finding per installed module.</returns>
    private static List<DoctorFinding> CheckPorts(MainViewModel main)
    {
        List<Listener> listeners = PortTable.ListAll();
        var findings = new List<DoctorFinding>();
        foreach (string name in _portModules)
        {
            if (main.FindModule(name) is not { IsInstalled: true } module)
            {
                continue;
            }

            string title = Loc.T("Doctor.PortsOf", name);
            string ports = string.Join(", ", module.Driver.ConfiguredPorts);
            if (module.IsRunning)
            {
                findings.Add(new DoctorFinding(title, DoctorState.Ok, Loc.T("Doctor.PortsInUseByModule", name, ports)));
                continue;
            }

            // Apache and nginx share their ports and take turns: the one that is stopped has nothing to fix
            // while the other one holds them.
            string? otherServer = name switch
            {
                "Apache" => NginxDriver.Name,
                NginxDriver.Name => "Apache",
                _ => null,
            };
            if (otherServer is not null && main.FindModule(otherServer) is { IsRunning: true })
            {
                findings.Add(new DoctorFinding(
                    title, DoctorState.Ok, Loc.T("Doctor.PortsWithOtherServer", otherServer, ports, name)));
                continue;
            }

            List<string> taken = module.Driver.ConfiguredPorts
                .Select(port => (Port: port, Pid: PortTable.OwnerOf(port, listeners)))
                .Where(holder => holder.Pid is not null)
                .Select(holder => Loc.T("Doctor.PortHeldBy", holder.Port, ProcessName(holder.Pid ?? 0)))
                .ToList();
            findings.Add(taken.Count == 0
                ? new DoctorFinding(title, DoctorState.Ok, Loc.T("Doctor.PortsFree", ports))
                : new DoctorFinding(
                    title,
                    DoctorState.Problem,
                    string.Join(" ", taken),
                    DoctorFix.SolvePorts,
                    name));
        }
        return findings;
    }

    /// <summary>The name of the program that holds a port.</summary>
    /// <param name="pid">Its process id.</param>
    /// <returns>The process name; "PID n" when it is gone already.</returns>
    private static string ProcessName(int pid)
    {
        if (pid == SystemPid)
        {
            return Loc.T("Doctor.WindowsItself");
        }

        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // The program ended between the port list and the lookup; its number still tells which one it was.
            return $"PID {pid}";
        }
    }

    /// <summary>Whether httpd -t accepts Apache's configuration.</summary>
    /// <param name="main">Supplies the XAMPP folder.</param>
    /// <returns>The finding, with httpd's own words when it objects.</returns>
    private static async Task<DoctorFinding> CheckApacheConfigAsync(MainViewModel main)
    {
        string title = Loc.T("Doctor.ApacheConfig");
        Shell.RunResult result = await ApacheDriver.TestConfigAsync(main.Root);
        if (result.TimedOut)
        {
            return new DoctorFinding(title, DoctorState.Warning, Loc.T("Doctor.ApacheConfigTimedOut"));
        }
        return result.ExitCode == 0
            ? new DoctorFinding(title, DoctorState.Ok, Loc.T("Doctor.ApacheConfigFine"))
            : new DoctorFinding(title, DoctorState.Problem, string.Join(" ", ApacheDriver.ConfigTestProblems(result)));
    }

    /// <summary>Whether a stopped MySQL's error log says its data is damaged.</summary>
    /// <param name="main">Supplies the MySQL module and the XAMPP folder.</param>
    /// <returns>The finding.</returns>
    private static DoctorFinding CheckMySqlData(MainViewModel main)
    {
        string title = Loc.T("Doctor.MySqlData");
        if (main.FindModule("MySQL") is not { IsInstalled: true } mySql)
        {
            return new DoctorFinding(title, DoctorState.Warning, Loc.T("NewSite.MySqlMissing"));
        }
        if (mySql.IsRunning)
        {
            return new DoctorFinding(title, DoctorState.Ok, Loc.T("Doctor.MySqlRuns"));
        }

        string log = Path.Combine(main.Root, "mysql", "data", "mysql_error.log");
        return MySqlRepair.FindDamage(Shell.Tail(log, LogTailLines)) is { } damage
            ? new DoctorFinding(title, DoctorState.Problem, Loc.T("Doctor.MySqlDamaged", damage), DoctorFix.RepairMySql)
            : new DoctorFinding(title, DoctorState.Ok, Loc.T("Doctor.MySqlStoppedFine"));
    }

    /// <summary>Whether every site's name is in the hosts file.</summary>
    /// <param name="sites">The sites.</param>
    /// <returns>The finding.</returns>
    private static DoctorFinding CheckHosts(List<Site> sites)
    {
        string title = Loc.T("Doctor.Hosts");
        try
        {
            string text = File.Exists(HostsFile.HostsPath) ? File.ReadAllText(HostsFile.HostsPath) : "";
            List<string> missing = MissingHosts(text, sites.Select(site => site.Host));
            return missing.Count == 0
                ? new DoctorFinding(title, DoctorState.Ok, Loc.Plural("Doctor.HostsFine", sites.Count))
                : new DoctorFinding(
                    title,
                    DoctorState.Problem,
                    Loc.T("Doctor.HostsMissing", string.Join(", ", missing)),
                    DoctorFix.WriteHosts);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new DoctorFinding(title, DoctorState.Warning, Loc.T("Doctor.HostsUnreadable", ex.Message));
        }
    }

    /// <summary>Whether Windows trusts the authority behind the sites' certificates.</summary>
    /// <param name="sites">The sites.</param>
    /// <returns>The finding.</returns>
    private static DoctorFinding CheckAuthority(List<Site> sites)
    {
        string title = Loc.T("Doctor.Certificate");
        if (!sites.Any(site => site.UseHttps))
        {
            return new DoctorFinding(title, DoctorState.Ok, Loc.T("Doctor.NoHttpsSites"));
        }
        if (!File.Exists(LocalCertificates.AuthorityPfxPath))
        {
            return new DoctorFinding(title, DoctorState.Warning, Loc.T("Sites.AuthorityIsCreatedFirstTime"));
        }

        try
        {
            using X509Certificate2 authority = LocalCertificates.LoadOrCreateAuthority();
            return LocalCertificates.IsTrusted(authority)
                ? new DoctorFinding(title, DoctorState.Ok, Loc.T("Sites.WindowsTrustsTheAuthority"))
                : new DoctorFinding(
                    title,
                    DoctorState.Warning,
                    Loc.T("Sites.WindowsDoesntTrustTheAuthority"),
                    DoctorFix.TrustAuthority);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return new DoctorFinding(title, DoctorState.Warning, ex.Message);
        }
    }

    /// <summary>The sites whose folder is gone, or whose WordPress needs a newer PHP than the active one.</summary>
    /// <param name="main">Supplies the sites and the XAMPP folder.</param>
    /// <returns>One finding per site with a problem, or a single one saying all are fine.</returns>
    private static List<DoctorFinding> CheckSites(MainViewModel main)
    {
        string activePhp = XamppPaths.FileVersion(Path.Combine(main.Root, "php", "php.exe")) ?? "";
        List<InstalledVersion> installedPhp = main.Settings.Sites.Any(site => site.Php.Trim().Length > 0)
            ? VersionStore.List(main.Root, Component.Php)
            : [];
        var findings = new List<DoctorFinding>();
        foreach (Site site in main.Settings.Sites)
        {
            string title = Loc.T("Doctor.Site", site.Host);
            if (!Directory.Exists(site.Folder))
            {
                string missing = Loc.T("Doctor.SiteFolderMissing", site.Folder);
                findings.Add(new DoctorFinding(title, DoctorState.Problem, missing));
                continue;
            }

            string versionFile = Path.Combine(site.Folder, "wp-includes", "version.php");
            string? required = File.Exists(versionFile) ? RequiredPhp(ReadFile(versionFile)) : null;
            // A site on a PHP version of its own is judged by that one.
            string sitePhp = Php.SitePhp.Pick(installedPhp, site.Php)?.Version ?? activePhp;
            bool isPhpTooOld = required is not null
                && sitePhp.Length > 0
                && VersionUtil.Parse(sitePhp) < VersionUtil.Parse(required);
            if (isPhpTooOld)
            {
                findings.Add(new DoctorFinding(
                    title,
                    DoctorState.Problem,
                    Loc.T("Doctor.SitePhpTooOld", required ?? "", sitePhp)));
            }
        }

        if (findings.Count == 0)
        {
            findings.Add(new DoctorFinding(
                Loc.T("Doctor.Sites"),
                DoctorState.Ok,
                Loc.Plural("Doctor.SitesFine", main.Settings.Sites.Count)));
        }
        return findings;
    }

    /// <summary>
    /// The security suggestions, for the servers that run: a root without a password, and a server that answers
    /// other computers on the network.
    /// </summary>
    /// <param name="main">The panel.</param>
    /// <returns>One finding per subject; none for a server that is stopped.</returns>
    private static async Task<List<DoctorFinding>> CheckSecurityAsync(MainViewModel main)
    {
        var findings = new List<DoctorFinding>();
        List<Listener> listeners = await Task.Run(PortTable.ListAll);
        bool isMySqlRunning = main.FindModule("MySQL") is { IsRunning: true };
        if (isMySqlRunning)
        {
            findings.Add(await CheckRootPasswordAsync(main));
            findings.Add(IsOpenToNetwork(listeners, [main.Settings.Services.MySqlPort])
                ? new DoctorFinding(
                    Loc.T("Doctor.NetworkOf", "MySQL"),
                    DoctorState.Advice,
                    Loc.T("Doctor.MySqlOpen"),
                    DoctorFix.LimitMySql)
                : new DoctorFinding(Loc.T("Doctor.NetworkOf", "MySQL"), DoctorState.Ok, Loc.T("Doctor.LocalOnly")));
        }

        if (main.FindModule("Apache") is { IsRunning: true } apache)
        {
            findings.Add(IsOpenToNetwork(listeners, apache.Driver.ConfiguredPorts)
                ? new DoctorFinding(Loc.T("Doctor.NetworkOf", "Apache"), DoctorState.Advice, Loc.T("Doctor.ApacheOpen"))
                : new DoctorFinding(Loc.T("Doctor.NetworkOf", "Apache"), DoctorState.Ok, Loc.T("Doctor.LocalOnly")));
        }
        if (main.FindModule(NginxDriver.Name) is { IsRunning: true } nginx)
        {
            findings.Add(IsOpenToNetwork(listeners, nginx.Driver.ConfiguredPorts)
                ? new DoctorFinding(
                    Loc.T("Doctor.NetworkOf", NginxDriver.Name), DoctorState.Advice, Loc.T("Doctor.NginxOpen"))
                : new DoctorFinding(
                    Loc.T("Doctor.NetworkOf", NginxDriver.Name), DoctorState.Ok, Loc.T("Doctor.LocalOnly")));
        }
        return findings;
    }

    /// <summary>Whether MySQL's root has a password, tried by logging in the way the panel does.</summary>
    /// <param name="main">Supplies the saved root password; MySQL runs.</param>
    /// <returns>The finding.</returns>
    private static async Task<DoctorFinding> CheckRootPasswordAsync(MainViewModel main)
    {
        string title = Loc.T("Doctor.RootPassword");
        bool hasSavedPassword = main.Settings.MySqlRootPassword is { Length: > 0 };
        try
        {
            await DatabaseTools.QueryAsync(main.Root, main.Settings, "SELECT 1");
        }
        catch (InvalidOperationException)
        {
            // Root refuses the password the panel has (or has none of): it is set, but the panel doesn't know it.
            return new DoctorFinding(title, DoctorState.Warning, Loc.T("Doctor.RootPasswordUnknown"));
        }

        return hasSavedPassword
            ? new DoctorFinding(title, DoctorState.Ok, Loc.T("Doctor.RootPasswordIsSet"))
            : new DoctorFinding(
                title,
                DoctorState.Advice,
                Loc.T("Doctor.RootPasswordEmpty"),
                DoctorFix.SetRootPassword);
    }

    /// <summary>Whether a server listens on an address other computers can reach.</summary>
    /// <param name="listeners">The listening sockets of this PC.</param>
    /// <param name="ports">The server's ports.</param>
    /// <returns>True when one of the ports is open on an address that is not this PC's own loopback.</returns>
    internal static bool IsOpenToNetwork(IEnumerable<Listener> listeners, IReadOnlyList<int> ports) =>
        listeners.Any(listener => ports.Contains(listener.Port)
            && !listener.Address.StartsWith("127.", StringComparison.Ordinal)
            && listener.Address != "::1");

    /// <summary>Reads a file of a site; empty when it can't be read.</summary>
    /// <param name="file">The file's full path.</param>
    /// <returns>Its text.</returns>
    private static string ReadFile(string file)
    {
        try
        {
            return File.ReadAllText(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A version file that can't be read only means that site's PHP need is not checked.
            return "";
        }
    }

    /// <summary>
    /// The report of the pretend PC: mostly fine, with one problem and one warning to show the fixes.
    /// </summary>
    /// <returns>The findings, in the order of a real run.</returns>
    private static List<DoctorFinding> MockFindings() =>
    [
        new(Loc.T("Doctor.XamppFolder"), DoctorState.Ok, MockMachine.PrettyRoot),
        new(Loc.T("Doctor.Runtime"), DoctorState.Ok, Loc.T("Doctor.RuntimeInstalled")),
        new(Loc.T("Doctor.PortsOf", "Apache"), DoctorState.Ok, Loc.T("Doctor.PortsInUseByModule", "Apache", "80, 443")),
        new(Loc.T("Doctor.PortsOf", "MySQL"), DoctorState.Ok, Loc.T("Doctor.PortsFree", "3306")),
        new(Loc.T("Doctor.ApacheConfig"), DoctorState.Ok, Loc.T("Doctor.ApacheConfigFine")),
        new(
            Loc.T("Doctor.MySqlData"),
            DoctorState.Problem,
            Loc.T("Doctor.MySqlDamaged", MockDamage),
            DoctorFix.RepairMySql),
        new(Loc.T("Doctor.Hosts"), DoctorState.Ok, Loc.Plural("Doctor.HostsFine", 4)),
        new(
            Loc.T("Doctor.Certificate"),
            DoctorState.Warning,
            Loc.T("Sites.WindowsDoesntTrustTheAuthority"),
            DoctorFix.TrustAuthority),
        new(Loc.T("Doctor.Sites"), DoctorState.Ok, Loc.Plural("Doctor.SitesFine", 4)),
        new(Loc.T("Doctor.NetworkOf", "Apache"), DoctorState.Advice, Loc.T("Doctor.ApacheOpen")),
    ];

    [GeneratedRegex(@"\$required_php_version\s*=\s*'(?<version>[\d.]+)'")]
    private static partial Regex RequiredPhpLine();
}
