using System.Text.Json;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.ViewModels;

namespace XamppControl.Updates;

/// <summary>A command-line tool the panel can add to XAMPP.</summary>
public enum ExtraKind
{
    /// <summary>Composer, PHP's package manager.</summary>
    Composer,

    /// <summary>WP-CLI, WordPress from the command line.</summary>
    WpCli,

    /// <summary>Node.js with npm, the current LTS release.</summary>
    Node,

    /// <summary>cloudflared, which gives a local site a temporary public address.</summary>
    Cloudflared,

    /// <summary>The Imagick extension for the PHP Apache loads, with the ImageMagick libraries it needs.</summary>
    Imagick,

    /// <summary>The APCu extension, an in-memory cache.</summary>
    Apcu,

    /// <summary>The Redis extension, PHP's client for a Redis server.</summary>
    Redis,
}

/// <summary>
/// Installs the extras into <c>tools\</c> under the XAMPP folder, each in its own folder, and puts them on the
/// path of the terminals the panel opens. Nothing is installed into Windows and the system PATH is not changed,
/// so removing an extra is deleting its folder.
/// </summary>
public static class ExtraTools
{
    /// <summary>The file in an extra's folder that records the installed version.</summary>
    public const string VersionFile = "version.txt";

    private const string LogTag = "extras";
    private const string ComposerUrl = "https://getcomposer.org/download/latest-stable/composer.phar";
    private const string WpCliUrl = "https://raw.githubusercontent.com/wp-cli/builds/gh-pages/phar/wp-cli.phar";
    private const string NodeIndexUrl = "https://nodejs.org/dist/index.json";
    private const string ComposerVersionsUrl = "https://getcomposer.org/versions";
    private const string WpCliLatestUrl = "https://api.github.com/repos/wp-cli/wp-cli/releases/latest";
    private const string NodeWindowsZip = "win-x64-zip";
    private const string CloudflaredExe = "cloudflared.exe";
    private const string CloudflaredUrl =
        "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe";
    private const string CloudflaredLatestUrl = "https://api.github.com/repos/cloudflare/cloudflared/releases/latest";

    /// <summary>Every extra, in the order they are listed.</summary>
    public static IReadOnlyList<ExtraKind> All { get; } =
    [
        ExtraKind.Composer, ExtraKind.WpCli, ExtraKind.Node, ExtraKind.Cloudflared,
        ExtraKind.Imagick, ExtraKind.Apcu, ExtraKind.Redis,
    ];

    /// <summary>
    /// The PECL package of an extra that is a PHP extension. Those are installed into PHP's own folders and
    /// switched on in php.ini, where the tools get a folder under tools and a place on the terminals' PATH.
    /// </summary>
    /// <param name="kind">The extra.</param>
    /// <returns>"imagick", "apcu" or "redis"; null for a tool.</returns>
    public static string? PackageOf(ExtraKind kind) => kind switch
    {
        ExtraKind.Imagick => "imagick",
        ExtraKind.Apcu => "apcu",
        ExtraKind.Redis => "redis",
        _ => null,
    };

    /// <summary>True for an extra that is a PHP extension.</summary>
    /// <param name="kind">The extra.</param>
    /// <returns>True when <see cref="PackageOf"/> names a package.</returns>
    public static bool IsExtension(ExtraKind kind) => PackageOf(kind) is not null;

    /// <summary>The name an extra is known by.</summary>
    /// <param name="kind">The extra.</param>
    /// <returns>"Composer", "WP-CLI" or "Node.js".</returns>
    public static string NameOf(ExtraKind kind) => kind switch
    {
        ExtraKind.Composer => "Composer",
        ExtraKind.WpCli => "WP-CLI",
        ExtraKind.Cloudflared => "Cloudflare Tunnel",
        ExtraKind.Imagick => "Imagick",
        ExtraKind.Apcu => "APCu",
        ExtraKind.Redis => "Redis",
        _ => "Node.js",
    };

    /// <summary>The command an extra is run with in a terminal.</summary>
    /// <param name="kind">The extra.</param>
    /// <returns>"composer", "wp", or "node, npm".</returns>
    public static string CommandOf(ExtraKind kind) => kind switch
    {
        ExtraKind.Composer => "composer",
        ExtraKind.WpCli => "wp",
        ExtraKind.Cloudflared => "cloudflared tunnel --url http://localhost",
        ExtraKind.Imagick or ExtraKind.Apcu or ExtraKind.Redis => "",
        _ => "node, npm",
    };

    /// <summary>The folder an extra is installed in.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="kind">The extra.</param>
    /// <returns><c>tools\composer</c>, <c>tools\wp-cli</c> or <c>tools\node</c> under the XAMPP folder.</returns>
    public static string FolderOf(string root, ExtraKind kind) => Path.Combine(root, "tools", kind switch
    {
        ExtraKind.Composer => "composer",
        ExtraKind.WpCli => "wp-cli",
        ExtraKind.Cloudflared => "cloudflared",
        ExtraKind.Imagick => "imagick",
        ExtraKind.Apcu => "apcu",
        ExtraKind.Redis => "redis",
        _ => "node",
    });

    /// <summary>The installed version of an extra.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="kind">The extra.</param>
    /// <returns>
    /// The version; "?" when the extra is there without a version note; null when it isn't installed.
    /// </returns>
    public static string? InstalledVersion(string root, ExtraKind kind)
    {
        if (MockMachine.IsActive)
        {
            // The pretend PC has a bit of everything: one behind, some current, some to install.
            return kind switch
            {
                ExtraKind.Composer => "2.8.12",
                ExtraKind.Node => "24.11.1",
                ExtraKind.Imagick => "3.8.1",
                ExtraKind.Redis => "6.3.0",
                _ => null,
            };
        }

        // An extension lives in PHP's own folders; its folder under tools only holds the version note. It is
        // gone again after a switch to another PHP, which is right: that PHP needs its own build.
        string folder = FolderOf(root, kind);
        string mainFile = PackageOf(kind) is { } package
            ? Path.Combine(root, "php", "ext", Php.PeclInstaller.DllName(package))
            : Path.Combine(folder, MainFileOf(kind));
        if (!File.Exists(mainFile))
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

    /// <summary>The folders of the installed extras, for the path of a terminal.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <returns>The folders that exist, in the extras' order.</returns>
    public static List<string> PathFolders(string root) =>
        All.Where(kind => !IsExtension(kind))
            .Select(kind => FolderOf(root, kind))
            .Where(Directory.Exists)
            .ToList();

    /// <summary>Downloads the newest version of an extra and installs it, replacing an older one.</summary>
    /// <param name="main">The panel: its XAMPP folder and log.</param>
    /// <param name="kind">The extra.</param>
    /// <param name="status">Receives a line for each stage.</param>
    /// <param name="progress">Receives the download's progress: null for unknown, else 0..1.</param>
    /// <returns>The installed version; "?" when the tool didn't say.</returns>
    /// <exception cref="HttpRequestException">A download failed.</exception>
    /// <exception cref="IOException">A file of the old version is in use.</exception>
    /// <exception cref="InvalidOperationException">The Node.js release list has no Windows build.</exception>
    public static async Task<string> InstallAsync(
        MainViewModel main,
        ExtraKind kind,
        Action<string> status,
        Action<double?> progress)
    {
        string name = NameOf(kind);
        if (MockMachine.IsActive)
        {
            status(Loc.T("Extras.Downloading", name));
            await MockMachine.PlayDownloadAsync(progress);
            return "";
        }

        string folder = FolderOf(main.Root, kind);
        status(Loc.T("Extras.Downloading", name));
        string version = kind switch
        {
            ExtraKind.Node => await InstallNodeAsync(folder, status, progress),
            ExtraKind.Cloudflared => await InstallCloudflaredAsync(folder, progress),
            ExtraKind.Imagick or ExtraKind.Apcu or ExtraKind.Redis => await Php.PeclInstaller.InstallAsync(
                main.Root, PackageOf(kind) ?? "", name, status, progress),
            _ => await InstallPharAsync(main.Root, kind, folder, progress),
        };

        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, VersionFile), version + Environment.NewLine);
        main.Write(LogTag, $"{name} {version} is installed in \"{folder}\".", LogLevel.Ok);
        return version;
    }

    /// <summary>
    /// Removes a tool: its folder under tools is deleted. For an extension, see
    /// <see cref="Php.PeclInstaller.SwitchOff"/> and <see cref="RemoveExtensionFiles"/>, which the view model
    /// calls around a restart of the web server, because a running PHP keeps the extension's file open.
    /// </summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="kind">A tool.</param>
    /// <exception cref="IOException">A file in the folder is in use.</exception>
    public static void RemoveTool(string root, ExtraKind kind)
    {
        string folder = FolderOf(root, kind);
        if (!MockMachine.IsActive && Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Deletes an extension's file from php\ext and its version note, after php.ini stopped loading it. Libraries
    /// that came with it (ImageMagick's, for Imagick) stay; nothing loads them anymore.
    /// </summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="kind">An extension.</param>
    /// <exception cref="IOException">PHP still has the file open.</exception>
    public static void RemoveExtensionFiles(string root, ExtraKind kind)
    {
        if (MockMachine.IsActive || PackageOf(kind) is not { } package)
        {
            return;
        }

        string dll = Path.Combine(root, "php", "ext", Php.PeclInstaller.DllName(package));
        if (File.Exists(dll))
        {
            File.Delete(dll);
        }

        string folder = FolderOf(root, kind);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Asks the tool's own site for its newest version, to tell whether the installed one is current.</summary>
    /// <param name="root">The XAMPP folder; Imagick's answer depends on the PHP in it.</param>
    /// <param name="kind">The tool.</param>
    /// <returns>The newest version; null when the site does not say.</returns>
    public static async Task<string?> LatestVersionAsync(string root, ExtraKind kind)
    {
        if (MockMachine.IsActive)
        {
            // Composer has a newer one there; the other installed extras are current.
            await Task.Yield();
            return kind == ExtraKind.Composer ? "2.9.2" : InstalledVersion(root, kind);
        }

        return kind switch
        {
            ExtraKind.Composer => ParseComposerVersions(await ReleaseFeeds.GetStringAsync(ComposerVersionsUrl)),
            ExtraKind.WpCli => ParseGitHubTag(await ReleaseFeeds.GetStringAsync(WpCliLatestUrl)),
            ExtraKind.Cloudflared => ParseGitHubTag(await ReleaseFeeds.GetStringAsync(CloudflaredLatestUrl)),
            ExtraKind.Imagick or ExtraKind.Apcu or ExtraKind.Redis =>
                await Php.PeclInstaller.LatestForAsync(root, PackageOf(kind) ?? ""),
            _ => ParseNodeIndex(await ReleaseFeeds.GetStringAsync(NodeIndexUrl))?.Version,
        };
    }

    /// <summary>Reads the newest stable Composer from getcomposer.org's version list.</summary>
    /// <param name="json">The list: channels ("stable", "preview", …), each an array of releases, newest first.</param>
    /// <returns>The version; null when the list has no stable release.</returns>
    internal static string? ParseComposerVersions(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        bool hasStable = document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("stable", out JsonElement stable)
            && stable.ValueKind == JsonValueKind.Array
            && stable.GetArrayLength() > 0
            && stable[0].ValueKind == JsonValueKind.Object
            && stable[0].TryGetProperty("version", out JsonElement version)
            && version.ValueKind == JsonValueKind.String;
        return hasStable
            ? VersionUtil.FromText(document.RootElement.GetProperty("stable")[0].GetProperty("version").GetString())
            : null;
    }

    /// <summary>Reads the version from GitHub's "latest release" answer.</summary>
    /// <param name="json">The release, with its tag in "tag_name" ("v2.12.0").</param>
    /// <returns>The version without the v; null when the answer has no tag.</returns>
    internal static string? ParseGitHubTag(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("tag_name", out JsonElement tag)
            && tag.ValueKind == JsonValueKind.String
            ? VersionUtil.FromText(tag.GetString())
            : null;
    }

    /// <summary>Picks the newest LTS release with a Windows zip from Node's release list.</summary>
    /// <param name="json">The text of <c>https://nodejs.org/dist/index.json</c>: releases, newest first.</param>
    /// <returns>The version without its "v", and the zip's URL; null when no entry fits.</returns>
    internal static (string Version, string ZipUrl)? ParseNodeIndex(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (JsonElement release in document.RootElement.EnumerateArray())
        {
            // "lts" is the release line's code name for an LTS release and false for the others.
            bool isLts = release.TryGetProperty("lts", out JsonElement lts) && lts.ValueKind == JsonValueKind.String;
            bool hasZip = release.TryGetProperty("files", out JsonElement files)
                && files.ValueKind == JsonValueKind.Array
                && files.EnumerateArray().Any(file => file.GetString() == NodeWindowsZip);
            bool hasVersion = release.TryGetProperty("version", out JsonElement tag)
                && tag.ValueKind == JsonValueKind.String;
            if (isLts && hasZip && hasVersion && tag.GetString() is { Length: > 1 } version)
            {
                return (version.TrimStart('v'), $"https://nodejs.org/dist/{version}/node-{version}-win-x64.zip");
            }
        }
        return null;
    }

    /// <summary>The batch file that runs a .phar with XAMPP's own PHP, whichever version is active.</summary>
    /// <param name="pharName">The .phar's file name; it sits beside the batch file.</param>
    /// <returns>The batch file's text.</returns>
    internal static string LauncherFor(string pharName) =>
        "@echo off\r\n" +
        $"\"%~dp0..\\..\\php\\php.exe\" \"%~dp0{pharName}\" %*\r\n";

    private static string MainFileOf(ExtraKind kind) => kind switch
    {
        ExtraKind.Composer => "composer.phar",
        ExtraKind.WpCli => "wp-cli.phar",
        ExtraKind.Cloudflared => CloudflaredExe,
        ExtraKind.Imagick or ExtraKind.Apcu or ExtraKind.Redis => Php.PeclInstaller.DllName(PackageOf(kind) ?? ""),
        _ => "node.exe",
    };

    /// <summary>Installs Composer or WP-CLI: the .phar and a batch file that runs it.</summary>
    /// <param name="root">The XAMPP folder, whose PHP asks the tool for its version.</param>
    /// <param name="kind">Composer or WP-CLI.</param>
    /// <param name="folder">The extra's folder.</param>
    /// <param name="progress">Receives the download's progress.</param>
    /// <returns>The version the tool reports; "?" when it reports none.</returns>
    private static async Task<string> InstallPharAsync(
        string root,
        ExtraKind kind,
        string folder,
        Action<double?> progress)
    {
        string phar = Path.Combine(folder, MainFileOf(kind));
        string url = kind == ExtraKind.Composer ? ComposerUrl : WpCliUrl;
        await ReleaseFeeds.DownloadAsync(url, phar, progress);

        string launcher = kind == ExtraKind.Composer ? "composer.bat" : "wp.bat";
        await File.WriteAllTextAsync(Path.Combine(folder, launcher), LauncherFor(Path.GetFileName(phar)));

        string php = Path.Combine(root, "php", "php.exe");
        if (!File.Exists(php))
        {
            return "?";
        }

        Shell.RunResult result = await Shell.RunAsync(
            php,
            $"\"{phar}\" --version --no-ansi",
            folder,
            TimeSpan.FromSeconds(30));
        return VersionUtil.FromText(result.Output) ?? "?";
    }

    /// <summary>Downloads cloudflared, a single exe, and asks it for its version.</summary>
    /// <param name="folder">The extra's folder.</param>
    /// <param name="progress">Receives the download's progress.</param>
    /// <returns>The installed version; "?" when cloudflared does not say.</returns>
    private static async Task<string> InstallCloudflaredAsync(string folder, Action<double?> progress)
    {
        string exe = Path.Combine(folder, CloudflaredExe);
        await ReleaseFeeds.DownloadAsync(CloudflaredUrl, exe, progress);

        Shell.RunResult result = await Shell.RunAsync(exe, "--version", folder, TimeSpan.FromSeconds(15));
        return VersionUtil.FromText(result.Output + result.Error) ?? "?";
    }

    /// <summary>Installs Node.js: the newest LTS zip, unpacked in place of the old folder.</summary>
    /// <param name="folder">The extra's folder.</param>
    /// <param name="status">Receives a line for each stage.</param>
    /// <param name="progress">Receives the download's progress.</param>
    /// <returns>The installed version.</returns>
    private static async Task<string> InstallNodeAsync(string folder, Action<string> status, Action<double?> progress)
    {
        (string version, string zipUrl) = ParseNodeIndex(await ReleaseFeeds.GetStringAsync(NodeIndexUrl))
            ?? throw new InvalidOperationException(Loc.T("Extras.NoNodeRelease"));

        string work = Path.Combine(Path.GetTempPath(), "XamppControl", "node");
        string zip = Path.Combine(work, $"node-{version}.zip");
        await ReleaseFeeds.DownloadAsync(zipUrl, zip, progress);

        status(Loc.T("Extras.Unpacking", "Node.js"));
        await Task.Run(() =>
        {
            string unpacked = FileTools.ExtractToStaging(zip, Path.Combine(work, "unpacked"));
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(folder) ?? folder);
            FileTools.CopyDirectory(unpacked, folder);
        });
        FileTools.TryDelete(work);
        return version;
    }
}
