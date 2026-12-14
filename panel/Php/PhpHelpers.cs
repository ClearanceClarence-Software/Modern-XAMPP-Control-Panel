using System.Diagnostics;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.Updates;

namespace XamppControl.Php;

/// <summary>
/// The php-cgi.exe processes that answer the sites with a PHP version of their own (see <see cref="SitePhp"/>):
/// one per branch in use, started after Apache and stopped with it. A helper that dies while Apache runs is
/// started again, unless it keeps dying right away.
/// </summary>
public static class PhpHelpers
{
    private const string Tag = "PHP";
    private const string HelperExe = "php-cgi.exe";
    private const string HelperProcessName = "php-cgi";
    private const int MaxQuickExits = 3;

    private static readonly TimeSpan _quickExit = TimeSpan.FromSeconds(5);
    private static readonly Lock _gate = new();
    private static readonly Dictionary<int, Helper> _helpers = [];

    /// <summary>A running helper and how often it died right after starting.</summary>
    private sealed class Helper(Process process, string folder, DateTime started, int quickExits)
    {
        public Process Process { get; } = process;

        public string Folder { get; } = folder;

        public DateTime Started { get; } = started;

        public int QuickExits { get; } = quickExits;
    }

    /// <summary>Starts a helper for every PHP branch the sites use; does nothing when none is needed.</summary>
    /// <param name="host">Supplies the XAMPP folder and the sites, and receives the log lines.</param>
    /// <param name="includeDefault">
    /// True also starts one for the default PHP (root\php). Apache loads that PHP itself and passes false; nginx
    /// runs all PHP through helpers and passes true.
    /// </param>
    public static void Start(IModuleHost host, bool includeDefault = false)
    {
        if (MockMachine.IsActive)
        {
            return;
        }

        Stop(host.Root);
        var started = new HashSet<int>();
        if (includeDefault)
        {
            string version = SitePhp.DefaultVersion(host.Root);
            int port = SitePhp.Port(version);
            started.Add(port);
            Launch(host, Path.Combine(host.Root, "php"), version, port, quickExits: 0);
        }

        List<string> wanted = SitePhp.InUse(host.Settings.Sites);
        if (wanted.Count == 0)
        {
            return;
        }

        List<InstalledVersion> installed = VersionStore.List(host.Root, Component.Php);
        foreach (string version in wanted)
        {
            InstalledVersion? build = SitePhp.Pick(installed, version);
            if (build is null)
            {
                host.Write(Tag,
                    $"PHP {version} is not installed, so the sites set to it cannot run PHP. Install it under "
                    + "Versions, or set those sites back to Default.",
                    LogLevel.Error);
                continue;
            }

            // A site that names the default PHP's branch shares the default's helper.
            int port = SitePhp.Port(build.Version);
            if (started.Add(port))
            {
                Launch(host, build.Path, build.Version, port, quickExits: 0);
            }
        }
    }

    /// <summary>Stops every helper, also ones left by an earlier run of the panel.</summary>
    /// <param name="root">The XAMPP folder; only php-cgi.exe processes from inside it are ended.</param>
    public static void Stop(string root)
    {
        List<Helper> tracked;
        lock (_gate)
        {
            tracked = [.. _helpers.Values];
            _helpers.Clear();
        }

        foreach (Helper helper in tracked)
        {
            EndQuietly(helper.Process);
            helper.Process.Dispose();
        }

        if (MockMachine.IsActive)
        {
            return;
        }

        string prefix = root.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        foreach (Process process in Process.GetProcessesByName(HelperProcessName))
        {
            using (process)
            {
                if (ExePath(process) is { } path && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    EndQuietly(process);
                }
            }
        }
    }

    private static void Launch(IModuleHost host, string folder, string version, int port, int quickExits)
    {
        string exe = Path.Combine(folder, HelperExe);
        if (!File.Exists(exe))
        {
            host.Write(Tag, $"PHP {version} has no {HelperExe} in {folder}, so its sites cannot run PHP.",
                LogLevel.Error);
            return;
        }

        // A parked build's php.ini may still name the default PHP's ext folder; its own is the one that fits.
        string extensions = Path.Combine(folder, "ext");
        var startInfo = new ProcessStartInfo(exe, $"-b 127.0.0.1:{port} -d extension_dir=\"{extensions}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = folder,
        };
        // Its own php.ini, never one found elsewhere; no limit on requests, or it would exit after 500.
        startInfo.Environment["PHPRC"] = folder;
        startInfo.Environment["PHP_FCGI_MAX_REQUESTS"] = "0";
        startInfo.Environment["PHP_FCGI_CHILDREN"] = "4";
        startInfo.Environment["PATH"] = folder + ";" + Environment.GetEnvironmentVariable("PATH");

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            host.Write(Tag, $"PHP {version} could not be started: {ex.Message}", LogLevel.Error);
            return;
        }
        if (process is null)
        {
            host.Write(Tag, $"PHP {version} could not be started.", LogLevel.Error);
            return;
        }

        var helper = new Helper(process, folder, DateTime.UtcNow, quickExits);
        lock (_gate)
        {
            _helpers[port] = helper;
        }

        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => OnExited(host, helper, version, port);
        host.Write(Tag, $"PHP {version} answers its sites on port {port} (PID: {process.Id})");
    }

    /// <summary>Starts a helper again when it died on its own; gives up when it keeps dying at once.</summary>
    private static void OnExited(IModuleHost host, Helper helper, string version, int port)
    {
        lock (_gate)
        {
            // Stop() removed it first: the exit was asked for.
            if (!_helpers.TryGetValue(port, out Helper? current) || !ReferenceEquals(current, helper))
            {
                return;
            }
            _helpers.Remove(port);
        }

        bool diedAtOnce = DateTime.UtcNow - helper.Started < _quickExit;
        int quickExits = diedAtOnce ? helper.QuickExits + 1 : 0;
        helper.Process.Dispose();
        if (quickExits >= MaxQuickExits)
        {
            host.Write(Tag,
                $"PHP {version} keeps stopping right after it starts, so its sites cannot run PHP. Check its "
                + $"php.ini in {helper.Folder}, and that port {port} is free. An old PHP also needs its own "
                + "Visual C++ runtime from Microsoft (PHP 5.6: 2012; 7.0 and 7.1: 2015; 7.2 to 7.4: 2017).",
                LogLevel.Error);
            return;
        }

        host.Write(Tag, $"PHP {version} stopped; starting it again.", LogLevel.Warn);
        Launch(host, helper.Folder, version, port, quickExits);
    }

    private static string? ExePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // A process of another user, or one that just ended: not one of ours to stop.
            return null;
        }
    }

    private static void EndQuietly(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Already gone, which is what was asked for.
        }
    }
}
