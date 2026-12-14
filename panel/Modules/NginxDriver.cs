using System.Diagnostics;
using XamppControl.Core;
using XamppControl.Php;
using XamppControl.Sites;

namespace XamppControl.Modules;

/// <summary>
/// nginx, a second web server beside Apache. XAMPP does not ship it; the Versions tool installs the official
/// Windows build into root\nginx, and the row only exists once it is there. It listens on Apache's ports, so
/// one of the two runs at a time. Its configuration is written from the Sites tool's sites on every start, and
/// all PHP goes through php-cgi.exe helpers, which start and stop with it.
/// </summary>
/// <param name="root">The XAMPP installation folder.</param>
/// <param name="settings">The panel's live settings.</param>
public sealed class NginxDriver(string root, AppSettings settings) : ModuleDriver(root, settings)
{
    /// <summary>The row's name, also the key other code finds the module by.</summary>
    public const string Name = "nginx";

    /// <summary>The folder under the XAMPP folder.</summary>
    public const string FolderName = "nginx";

    /// <summary>The program's file name.</summary>
    public const string ExeName = "nginx.exe";

    /// <inheritdoc />
    public override string DisplayName => Name;

    /// <inheritdoc />
    public override string Folder => FolderName;

    /// <inheritdoc />
    protected override string[] ProcessNames => ["nginx"];

    /// <inheritdoc />
    public override bool IsInstalled => File.Exists(ExePath);

    /// <inheritdoc />
    public override bool CanBeInstalled => true;

    /// <inheritdoc />
    public override string? VersionLabel => Updates.NginxUpdater.InstalledVersion(Root) switch
    {
        null => null,
        "?" => Loc.T("Module.Installed"),
        { } version => version,
    };

    /// <summary>The PHP versions that answer for nginx: the default one and the ones sites name.</summary>
    public override string RunningExtras
    {
        get
        {
            string defaultBranch = SitePhp.Branch(SitePhp.DefaultVersion(Root));
            IEnumerable<string> others = SitePhp.InUse(Settings.Sites).Select(SitePhp.Branch);
            return string.Join(", ", new[] { defaultBranch }.Concat(others).Distinct());
        }
    }

    /// <inheritdoc />
    public override IReadOnlyList<int> ConfiguredPorts => [Services.ApachePort, Services.ApacheSslPort];

    /// <inheritdoc />
    public override bool HasAdmin => true;

    /// <inheritdoc />
    public override bool SupportsForceStop => true;

    /// <inheritdoc />
    public override IEnumerable<(string Label, string Relative)> ConfigFiles =>
    [
        (Loc.T("Module.NginxOwnSettings", @"nginx\conf\custom"), @"nginx\conf\custom"),
        (Loc.T("Module.NginxWrittenFile", "nginx.conf"), @"nginx\conf\nginx.conf"),
        ("PHP (php.ini)", @"php\php.ini"),
    ];

    /// <inheritdoc />
    public override IEnumerable<(string Label, string Relative)> LogFiles =>
    [
        ("nginx (error.log)", @"nginx\logs\error.log"),
        ("nginx (access.log)", @"nginx\logs\access.log"),
        ("PHP (php_error_log)", @"php\logs\php_error_log"),
        (Loc.T("Module.BrowseFolder", @"nginx\logs"), @"nginx\logs"),
    ];

    private string ExePath => Path.Combine(FolderPath, ExeName);

    /// <inheritdoc />
    public override void OpenAdmin(IModuleHost host) =>
        Shell.OpenUrl(LocalUrl(Services.ApachePort), host.Settings.Browser);

    /// <summary>Writes the configuration from the current sites, tests it, starts nginx and its PHP helpers.</summary>
    /// <param name="host">Receives the log lines.</param>
    /// <returns>A task that completes when nginx runs or the reason it does not is logged.</returns>
    public override async Task StartAsync(IModuleHost host)
    {
        if (!IsInstalled)
        {
            host.Write(Tag, "nginx isn't installed. Install it from the Versions window.", LogLevel.Error);
            return;
        }

        try
        {
            WriteConfig();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            host.Write(Tag, "nginx.conf couldn't be written: " + ex.Message, LogLevel.Error);
            return;
        }

        host.Debug(Tag, "Checking the nginx configuration (nginx -t)");
        Shell.RunResult test = await Shell.RunAsync(ExePath, "-t", FolderPath, TimeSpan.FromSeconds(20));
        if (!test.TimedOut && test.ExitCode != 0)
        {
            host.Write(Tag, "nginx configuration error, so nginx was not started:", LogLevel.Error);
            foreach (string line in ProblemLines(test.Error + "\n" + test.Output))
            {
                host.Write(Tag, "  › " + line, LogLevel.Error);
            }
            return;
        }

        host.Write(Tag, "Attempting to start nginx app...");
        host.Debug(Tag, $"Executing \"{ExePath}\"");
        using Process? process = Shell.StartHidden(ExePath, "", FolderPath);
        if (process is null)
        {
            host.Write(Tag, "Could not launch nginx.exe", LogLevel.Error);
            return;
        }

        // nginx.exe stays as the master process; one that exits at once could not bind its ports or read its files.
        if (await Shell.ExitsWithinAsync(process, TimeSpan.FromSeconds(3)))
        {
            host.Write(Tag,
                $"nginx shut down unexpectedly (exit code {process.ExitCode}). Last lines of error.log:",
                LogLevel.Error);
            host.TailLog(Tag, Path.Combine(FolderPath, "logs", "error.log"), 6);
            return;
        }

        PhpHelpers.Start(host, includeDefault: true);
    }

    /// <summary>Stops nginx and the PHP helpers.</summary>
    /// <param name="host">Receives the log lines.</param>
    /// <returns>True when no nginx process is left.</returns>
    public override async Task<bool> StopAsync(IModuleHost host)
    {
        IReadOnlyList<int> pids = await PidsAsync();
        host.Write(Tag, $"Attempting to stop nginx{PidText(pids)}");
        PhpHelpers.Stop(Root);
        return await KillAllAsync(host);
    }

    /// <summary>The lines of nginx -t that say what is wrong.</summary>
    /// <param name="output">What nginx -t printed.</param>
    /// <returns>The non-empty lines; one line saying the test failed when there are none.</returns>
    internal static List<string> ProblemLines(string output)
    {
        List<string> lines = output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Length > 0)
            .ToList();
        return lines.Count > 0 ? lines : ["nginx -t failed."];
    }

    /// <summary>Writes nginx.conf from the sites and makes the folders nginx expects.</summary>
    private void WriteConfig()
    {
        string apacheFolder = Path.Combine(Root, "apache");
        string certificate = LocalCertificates.ServerCertificatePath(apacheFolder);
        string key = LocalCertificates.ServerKeyPath(apacheFolder);
        bool hasCertificate = File.Exists(certificate) && File.Exists(key);

        string config = NginxConfig.Build(
            Root,
            Settings.Sites,
            Services.ApachePort,
            Services.ApacheSslPort,
            SitePhp.Port(SitePhp.DefaultVersion(Root)),
            hasCertificate ? (certificate, key) : null);

        string confFolder = Path.Combine(FolderPath, "conf");
        Directory.CreateDirectory(Path.Combine(confFolder, NginxConfig.CustomFolder));
        Directory.CreateDirectory(Path.Combine(FolderPath, "logs"));
        Directory.CreateDirectory(Path.Combine(FolderPath, "temp"));
        File.WriteAllText(NginxConfig.ConfigPath(Root), config);
    }
}
