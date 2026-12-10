using System.Diagnostics;
using XamppControl.Core;

namespace XamppControl.Modules;

/// <summary>
/// MySQL/MariaDB. Stops with mysqladmin/mariadb-admin shutdown so InnoDB flushes its redo log;
/// a hard kill is only offered as "Force stop" when the clean shutdown fails.
/// </summary>
/// <param name="root">The XAMPP installation folder.</param>
/// <param name="settings">The panel's live settings.</param>
public sealed class MySqlDriver(string root, AppSettings settings) : ModuleDriver(root, settings)
{
    public override string DisplayName => "MySQL";
    public override string Tag => "mysql";
    public override string Folder => "mysql";
    protected override string[] ProcessNames => ["mysqld", "mariadbd"];

    private string Bin => Path.Combine(FolderPath, "bin");
    private string Ini => Path.Combine(Bin, "my.ini");

    private string? ServerExe => XamppPaths.FirstExisting(
        Path.Combine(Bin, "mysqld.exe"),
        Path.Combine(Bin, "mariadbd.exe"));

    private string? AdminExe => XamppPaths.FirstExisting(
        Path.Combine(Bin, "mariadb-admin.exe"),
        Path.Combine(Bin, "mysqladmin.exe"));

    /// <summary>True when the server is MariaDB: by MariaDB-named binaries, else by the product name.</summary>
    private bool IsMariaDb
    {
        get
        {
            bool hasMariaDbBinaries = File.Exists(Path.Combine(Bin, "mariadb-admin.exe"))
                || File.Exists(Path.Combine(Bin, "mariadbd.exe"));
            if (hasMariaDbBinaries)
            {
                return true;
            }

            try
            {
                string? serverExe = ServerExe;
                if (serverExe is null)
                {
                    return false;
                }

                string productName = FileVersionInfo.GetVersionInfo(serverExe).ProductName ?? "";
                return productName.Contains("MariaDB", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                // Reading the version resource is best effort and anything may fail on a broken install;
                // the only consequence is that the version label says MySQL.
                return false;
            }
        }
    }

    public override string? VersionLabel
    {
        get
        {
            string? version = XamppPaths.FileVersion(ServerExe);
            if (version is null)
            {
                return null;
            }

            return IsMariaDb ? $"MariaDB {version}" : $"MySQL {version}";
        }
    }

    public override string? ServiceName => Services.MySqlServiceName;

    public override (string Exe, string Args)? ServiceInstallCommand =>
        ServerExe is null ? null : (ServerExe, $"--install \"{ServiceName}\" --defaults-file=\"{Ini}\"");

    public override (string Exe, string Args)? ServiceUninstallCommand =>
        ServerExe is null ? null : (ServerExe, $"--remove \"{ServiceName}\"");

    public override IReadOnlyList<int> ConfiguredPorts => [Services.MySqlPort];

    public override bool HasAdmin => true;

    public override void OpenAdmin(IModuleHost host) =>
        Shell.OpenUrl(LocalUrl(Services.ApachePort, "/phpmyadmin/"), host.Settings.Browser);

    public override bool SupportsForceStop => true;

    public override IEnumerable<(string Label, string Relative)> ConfigFiles =>
    [
        ("my.ini", @"mysql\bin\my.ini"),
        (Loc.T("Module.BrowseFolder", "mysql"), @"mysql"),
    ];

    public override IEnumerable<(string Label, string Relative)> LogFiles =>
    [
        ("mysql_error.log", @"mysql\data\mysql_error.log"),
        (Loc.T("Module.BrowseFolder", @"mysql\data"), @"mysql\data"),
    ];

    public override async Task StartAsync(IModuleHost host)
    {
        string? serverExe = ServerExe;
        if (serverExe is null)
        {
            host.Write(Tag, @"No mysqld.exe or mariadbd.exe in mysql\bin", LogLevel.Error);
            return;
        }

        host.Write(Tag, "Attempting to start MySQL app...");
        host.Debug(Tag, $"Executing \"{serverExe}\" --defaults-file=\"{Ini}\" --standalone");
        using Process? process = Shell.StartHidden(serverExe, $"--defaults-file=\"{Ini}\" --standalone", Root);
        if (process is null)
        {
            host.Write(Tag, "Could not launch " + Path.GetFileName(serverExe), LogLevel.Error);
            return;
        }

        // A bad config or a locked data folder makes the server exit early; a healthy server keeps running.
        if (await Shell.ExitsWithinAsync(process, TimeSpan.FromSeconds(4)))
        {
            host.Write(Tag,
                $"MySQL shut down unexpectedly (exit code {process.ExitCode}). Last lines of mysql_error.log:",
                LogLevel.Error);
            host.TailLog(Tag, InRoot(@"mysql\data\mysql_error.log"), 8);
            host.Write(Tag, "Doctor checks why and can repair damaged data: open Doctor in the panel.", LogLevel.Warn);
        }
    }

    public override async Task<bool> StopAsync(IModuleHost host)
    {
        string? adminExe = AdminExe;
        if (adminExe is null)
        {
            host.Write(Tag,
                @"No mariadb-admin.exe or mysqladmin.exe in mysql\bin, so a clean shutdown isn't possible.",
                LogLevel.Warn);
            return false;
        }

        IReadOnlyList<int> pids = await PidsAsync();
        host.Write(Tag, $"Attempting to stop MySQL{PidText(pids)} with a clean shutdown");

        Shell.RunResult result = await RunAdminShutdownAsync(host, adminExe);
        if (result.ExitCode != 0)
        {
            (string reason, string advice) = ExplainShutdownFailure(result.Error + "\n" + result.Output);
            host.Write(Tag, "Clean shutdown failed: " + reason, LogLevel.Error);
            host.Write(Tag, advice, LogLevel.Warn);
            return false;
        }

        if (await WaitUntilStoppedAsync(TimeSpan.FromSeconds(30)))
        {
            host.Write(Tag, "Server shut down cleanly.", LogLevel.Ok);
            return true;
        }

        host.Write(Tag, "Server is still running after 30 s.", LogLevel.Warn);
        return false;
    }

    public override async Task ForceStopAsync(IModuleHost host)
    {
        host.Write(Tag, "Force-stopping MySQL. InnoDB will run crash recovery on next start.", LogLevel.Warn);
        await KillAllAsync(host);
    }

    /// <summary>Asks the server to shut down as root over TCP on the configured port, with a 20-second limit.</summary>
    /// <param name="host">Supplies the root password and receives the debug line with the command.</param>
    /// <param name="adminExe">Full path of mariadb-admin.exe or mysqladmin.exe.</param>
    /// <returns>The admin tool's exit code and output; exit code -1 when it could not start or timed out.</returns>
    private async Task<Shell.RunResult> RunAdminShutdownAsync(IModuleHost host, string adminExe)
    {
        // The password goes in the environment rather than on the command line, where other processes could read it.
        var environment = new Dictionary<string, string>();
        if (host.Settings.MySqlRootPassword is { Length: > 0 } rootPassword)
        {
            environment["MYSQL_PWD"] = rootPassword;
        }

        string arguments = $"-u root -h 127.0.0.1 -P {Services.MySqlPort} --protocol=tcp shutdown";
        host.Debug(Tag, $"Executing \"{adminExe}\" {arguments}");
        return await Shell.RunAsync(adminExe, arguments, Root, TimeSpan.FromSeconds(20), environment);
    }

    /// <summary>The first non-blank line of a tool's output, trimmed.</summary>
    /// <param name="text">Captured standard output or error; may be empty.</param>
    /// <returns>The line, or null when the text has no non-blank line.</returns>
    /// <summary>Turns what mysqladmin printed when a shutdown failed into a reason and what to do about it.</summary>
    /// <param name="output">
    /// The tool's output. Its first line only says that connecting failed; the line that starts with "error:"
    /// says why.
    /// </param>
    /// <returns>
    /// The reason, with the "error:" line when there is one, and the advice: where to enter root's password
    /// when the server refused the login, or Force stop when the server doesn't answer at all.
    /// </returns>
    internal static (string Reason, string Advice) ExplainShutdownFailure(string output)
    {
        string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? cause = lines.FirstOrDefault(line => line.StartsWith("error:", StringComparison.OrdinalIgnoreCase));
        string reason = cause is not null && lines[0] != cause
            ? $"{lines[0]} ({cause})"
            : lines.FirstOrDefault() ?? "unknown error";

        if (output.Contains("Access denied", StringComparison.OrdinalIgnoreCase))
        {
            return (
                reason,
                "MySQL's root has a password the panel doesn't know. Enter it under Config > Service and Ports " +
                "(Root password), then stop again. Force stop also works; InnoDB then recovers on the next start.");
        }
        return (
            reason,
            "MySQL doesn't answer, so it can't be asked to shut down; it may be hung or still starting. Wait a " +
            "moment and stop again, or use Force stop (InnoDB will recover on the next start). If it then won't " +
            "start, open Doctor.");
    }
}
