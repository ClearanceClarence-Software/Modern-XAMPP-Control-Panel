using XamppControl.Core;
using XamppControl.Modules;

namespace XamppControl.Updates;

/// <summary>A phpMyAdmin release.</summary>
/// <param name="Version">The version, such as "5.2.3".</param>
/// <param name="ZipUrl">The address of its all-languages zip on phpmyadmin.net.</param>
public sealed record PhpMyAdminRelease(string Version, string ZipUrl);

/// <summary>
/// Updates the phpMyAdmin XAMPP ships in root\phpMyAdmin from phpmyadmin.net's own zip. The one XAMPP came with
/// is often years older than a PHP installed since, and then fails to start. The settings (config.inc.php) are
/// carried over and the previous version is kept beside the new one.
/// </summary>
public static class PhpMyAdminUpdater
{
    /// <summary>phpMyAdmin's own site, for the Project page button.</summary>
    public const string ProjectUrl = "https://www.phpmyadmin.net/";

    /// <summary>The folder XAMPP keeps phpMyAdmin in, under the root.</summary>
    public const string FolderName = "phpMyAdmin";

    /// <summary>The settings file that is carried over to a new version.</summary>
    public const string ConfigName = "config.inc.php";

    // Three lines: the version, its date, and the address of a download.
    private const string VersionUrl = "https://www.phpmyadmin.net/home_page/version.txt";
    private const string FilesBase = "https://files.phpmyadmin.net/phpMyAdmin/";

    // phpMyAdmin has no version file; every release carries an empty one named RELEASE-DATE-<version>.
    private const string ReleaseMark = "RELEASE-DATE-";

    /// <summary>The installed phpMyAdmin.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <returns>The version; "?" when phpMyAdmin is there without its release mark; null when it is not there.</returns>
    public static string? InstalledVersion(string root)
    {
        if (MockMachine.IsActive)
        {
            return "5.2.1";
        }

        string folder = Path.Combine(root, FolderName);
        if (!File.Exists(Path.Combine(folder, "index.php")))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(folder, ReleaseMark + "*")
                .Select(file => VersionOf(Path.GetFileName(file)))
                .FirstOrDefault(version => version is not null) ?? "?";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable folder only loses the version text.
            return "?";
        }
    }

    /// <summary>Reads the version from a release mark's file name.</summary>
    /// <param name="fileName">Such as "RELEASE-DATE-5.2.1".</param>
    /// <returns>The version, "5.2.1"; null when the name is not a release mark.</returns>
    internal static string? VersionOf(string fileName) =>
        fileName.StartsWith(ReleaseMark, StringComparison.OrdinalIgnoreCase)
            ? VersionUtil.FromText(fileName[ReleaseMark.Length..])
            : null;

    /// <summary>Asks phpmyadmin.net for the newest stable release.</summary>
    /// <returns>The release.</returns>
    /// <exception cref="InvalidOperationException">The answer names no version.</exception>
    public static async Task<PhpMyAdminRelease> GetLatestAsync()
    {
        if (MockMachine.IsActive)
        {
            await Task.Yield();
            return ReleaseOf("5.2.3");
        }

        return ParseVersionText(await ReleaseFeeds.GetStringAsync(VersionUrl))
            ?? throw new InvalidOperationException(Loc.T("Updates.PhpMyAdminNoVersion"));
    }

    /// <summary>Reads phpmyadmin.net's version.txt.</summary>
    /// <param name="text">The file: the version on its first line.</param>
    /// <returns>The release with the address of its all-languages zip; null when the first line is no version.</returns>
    internal static PhpMyAdminRelease? ParseVersionText(string text)
    {
        string first = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? "";
        return VersionUtil.FromText(first) is { } version && version == first ? ReleaseOf(version) : null;
    }

    private static PhpMyAdminRelease ReleaseOf(string version) =>
        new(version, $"{FilesBase}{version}/phpMyAdmin-{version}-all-languages.zip");

    /// <summary>
    /// Downloads a release, checks it against the checksum phpmyadmin.net publishes, and puts it in
    /// root\phpMyAdmin with the settings of the one that was there. The previous version stays beside it.
    /// </summary>
    /// <param name="ctx">The update dialog's context.</param>
    /// <param name="release">The release to install.</param>
    /// <returns>The outcome.</returns>
    public static async Task<UpdateResult> InstallAsync(UpdateContext ctx, PhpMyAdminRelease release)
    {
        if (MockMachine.IsActive)
        {
            await Task.Delay(600);
            return new UpdateResult(true, Loc.T("Updates.PhpMyAdminIsInstalled", release.Version, "phpMyAdmin-5.2.1"));
        }

        string folder = Path.Combine(ctx.Root, FolderName);
        string? previous = InstalledVersion(ctx.Root);
        string work = Path.Combine(Path.GetTempPath(), "XamppControl", "phpmyadmin");
        string zipPath = Path.Combine(work, $"phpMyAdmin-{release.Version}.zip");

        ctx.Status(Loc.T("Updates.DownloadingPhpMyAdmin", release.Version));
        await ReleaseFeeds.DownloadAsync(release.ZipUrl, zipPath, ctx.Progress);

        // The zip is PHP that runs with the database's root account, so it is only used when it is the file
        // phpmyadmin.net released.
        string published = await ReleaseFeeds.GetStringAsync(release.ZipUrl + ".sha256");
        string? expected = published.Split(' ', '\t', '*', '\n', '\r')
            .FirstOrDefault(part => part.Length == 64)?.ToLowerInvariant();
        if (expected is null || await ReleaseFeeds.Sha256Async(zipPath) != expected)
        {
            FileTools.TryDelete(work);
            return UpdateResult.Fail(Loc.T("Updates.DownloadFailedChecksum"));
        }

        ctx.Status(Loc.T("Updates.Unpacking"));
        ctx.Progress(null);

        // Built beside the old folder, on the same drive, so the swap at the end is two renames.
        string incoming = folder + ".new";
        string kept = Path.Combine(ctx.Root, $"{FolderName}-{(previous is null or "?" ? "old" : previous)}");
        await Task.Run(() =>
        {
            string unpacked = FileTools.ExtractToStaging(zipPath, Path.Combine(work, "unpacked"));
            if (!File.Exists(Path.Combine(unpacked, "index.php")))
            {
                throw new InvalidDataException(Loc.T("Updates.ZipHoldsNoPhpMyAdmin"));
            }

            FileTools.TryDelete(incoming);
            FileTools.CopyDirectory(unpacked, incoming);

            // The settings: how phpMyAdmin signs in to MySQL. Without them it would ask for a password.
            string config = Path.Combine(folder, ConfigName);
            if (File.Exists(config))
            {
                File.Copy(config, Path.Combine(incoming, ConfigName), overwrite: true);
            }

            if (Directory.Exists(folder))
            {
                FileTools.TryDelete(kept);
                Directory.Move(folder, kept);
            }
            Directory.Move(incoming, folder);
        });
        FileTools.TryDelete(work);
        ctx.Log($"phpMyAdmin {release.Version} is installed in \"{folder}\"; the previous one is in \"{kept}\".", LogLevel.Ok);

        return new UpdateResult(true, Loc.T("Updates.PhpMyAdminIsInstalled", release.Version, Path.GetFileName(kept)));
    }
}
