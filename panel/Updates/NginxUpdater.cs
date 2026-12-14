using System.Text.RegularExpressions;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.ViewModels;

namespace XamppControl.Updates;

/// <summary>An nginx release for Windows.</summary>
/// <param name="Version">The version, such as "1.28.0".</param>
/// <param name="ZipUrl">The address of its zip on nginx.org.</param>
public sealed record NginxRelease(string Version, string ZipUrl);

/// <summary>
/// Installs and updates nginx from nginx.org's own Windows builds, into root\nginx. The stable branch is used
/// (an even second number), which gets fixes but no new features.
/// </summary>
public static partial class NginxUpdater
{
    /// <summary>nginx's own page, for the Project page button.</summary>
    public const string ProjectUrl = "https://nginx.org/";

    /// <summary>The note with the installed version; nginx.exe carries no version of its own.</summary>
    public const string VersionFile = "version.txt";

    private const string DownloadPage = "https://nginx.org/en/download.html";
    private const string DownloadBase = "https://nginx.org/download/";

    /// <summary>The installed nginx.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <returns>The version; "?" when nginx is there without a version note; null when it is not installed.</returns>
    public static string? InstalledVersion(string root)
    {
        string folder = Path.Combine(root, NginxDriver.FolderName);
        if (!File.Exists(Path.Combine(folder, NginxDriver.ExeName)))
        {
            return null;
        }

        try
        {
            string note = Path.Combine(folder, VersionFile);
            return File.Exists(note) && VersionUtil.FromText(File.ReadAllText(note)) is { } version ? version : "?";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable note only loses the version text, not the install.
            return "?";
        }
    }

    /// <summary>Asks nginx.org for the newest stable release.</summary>
    /// <returns>The release.</returns>
    /// <exception cref="InvalidOperationException">The download page lists no Windows zip.</exception>
    public static async Task<NginxRelease> GetLatestAsync()
    {
        if (MockMachine.IsActive)
        {
            await Task.Yield();
            return new NginxRelease("1.28.0", DownloadBase + "nginx-1.28.0.zip");
        }

        return ParseDownloadPage(await ReleaseFeeds.GetStringAsync(DownloadPage))
            ?? throw new InvalidOperationException(Loc.T("Updates.NginxNoWindowsZip"));
    }

    /// <summary>Picks the newest stable release from nginx.org's download page.</summary>
    /// <param name="page">The page's HTML.</param>
    /// <returns>
    /// The newest version with an even second number; the newest of all when the page has no such version;
    /// null when it names no Windows zip.
    /// </returns>
    internal static NginxRelease? ParseDownloadPage(string page)
    {
        List<string> versions = WindowsZip().Matches(page)
            .Select(match => match.Groups["v"].Value)
            .Distinct()
            .OrderByDescending(VersionUtil.Parse)
            .ToList();
        string? version = versions.FirstOrDefault(found => VersionUtil.Parse(found).Minor % 2 == 0)
            ?? versions.FirstOrDefault();
        return version is null ? null : new NginxRelease(version, $"{DownloadBase}nginx-{version}.zip");
    }

    /// <summary>Downloads a release into root\nginx; a running nginx is stopped for it and started again.</summary>
    /// <param name="ctx">The update dialog's context.</param>
    /// <param name="release">The release to install.</param>
    /// <returns>The outcome.</returns>
    public static async Task<UpdateResult> InstallAsync(UpdateContext ctx, NginxRelease release)
    {
        ModuleViewModel? module = ctx.Main.FindModule(NginxDriver.Name);
        bool wasRunning = module is { IsRunning: true };
        if (wasRunning && module is not null)
        {
            ctx.Status(Loc.T("Updates.StoppingNginx"));
            if (!await module.StopForMaintenanceAsync())
            {
                return UpdateResult.Fail(Loc.T("Updates.NginxDidntStop"));
            }
        }

        string folder = Path.Combine(ctx.Root, NginxDriver.FolderName);
        string work = Path.Combine(Path.GetTempPath(), "XamppControl", "nginx");
        string zipPath = Path.Combine(work, $"nginx-{release.Version}.zip");
        ctx.Status(Loc.T("Updates.DownloadingNginx", release.Version));
        await ReleaseFeeds.DownloadAsync(release.ZipUrl, zipPath, ctx.Progress);

        ctx.Status(Loc.T("Updates.Unpacking"));
        ctx.Progress(null);
        await Task.Run(() =>
        {
            // The zip wraps everything in nginx-<version>; its folders (conf, html, logs, temp) come along, and
            // the panel writes conf\nginx.conf itself on every start.
            string unpacked = FileTools.ExtractToStaging(zipPath, Path.Combine(work, "unpacked"));
            if (!File.Exists(Path.Combine(unpacked, NginxDriver.ExeName)))
            {
                throw new InvalidDataException(Loc.T("Updates.ZipHoldsNoNginx"));
            }
            FileTools.CopyDirectory(unpacked, folder);
            File.WriteAllText(Path.Combine(folder, VersionFile), release.Version + Environment.NewLine);
        });
        FileTools.TryDelete(work);
        ctx.Log($"nginx {release.Version} is installed in \"{folder}\".", LogLevel.Ok);

        await ctx.Main.ReloadModulesAsync();
        if (wasRunning && ctx.Main.FindModule(NginxDriver.Name) is { } updated)
        {
            ctx.Status(Loc.T("Updates.StartingNginx"));
            await updated.StartAfterMaintenanceAsync();
        }
        return new UpdateResult(true, Loc.T("Updates.NginxIsInstalled", release.Version));
    }

    [GeneratedRegex(@"nginx-(?<v>\d+\.\d+\.\d+)\.zip")]
    private static partial Regex WindowsZip();
}
