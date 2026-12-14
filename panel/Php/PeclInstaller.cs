using System.Text.RegularExpressions;
using XamppControl.Core;
using XamppControl.Updates;

namespace XamppControl.Php;

/// <summary>
/// Installs a PHP extension for the PHP Apache loads, from PECL's builds for Windows: Imagick, APCu, Redis. The
/// extension goes into php\ext and php.ini gets the line that loads it. Libraries that come in the zip beside
/// the extension (ImageMagick's, for Imagick) go next to php.exe and into apache\bin, where Windows looks for
/// them.
/// </summary>
public static partial class PeclInstaller
{
    private const string Releases = "https://downloads.php.net/~windows/pecl/releases/";
    private const int VersionsToTry = 5;

    /// <summary>The extension's file in php\ext.</summary>
    /// <param name="package">The PECL package, such as "imagick".</param>
    /// <returns>The file name, such as "php_imagick.dll".</returns>
    public static string DllName(string package) => $"php_{package}.dll";

    /// <summary>The extensions a package needs loaded before it: Redis's PECL build uses igbinary.</summary>
    /// <param name="package">The PECL package.</param>
    /// <returns>The packages to install first; they are skipped when PECL has no build of them for the PHP.</returns>
    public static IReadOnlyList<string> Needs(string package) => package == "redis" ? ["igbinary"] : [];

    /// <summary>The address of the build of one version of a package for a PHP build.</summary>
    /// <param name="package">The PECL package, such as "imagick".</param>
    /// <param name="version">The package's version, such as "3.8.1".</param>
    /// <param name="php">The PHP it has to fit: branch, compiler and thread safety.</param>
    /// <returns>The zip's address on PECL's Windows downloads.</returns>
    public static string ZipUrl(string package, string version, PhpBuildInfo php) =>
        $"{Releases}{package}/{version}/php_{package}-{version}-{php.Branch}-" +
        $"{(php.IsThreadSafe ? "ts" : "nts")}-{php.Compiler}-x64.zip";

    /// <summary>Reads the stable versions from the listing of a package's builds folder.</summary>
    /// <param name="listing">The folder page's HTML.</param>
    /// <returns>The versions with three plain numbers, newest first; release candidates are left out.</returns>
    internal static List<string> ParseVersions(string listing) =>
        VersionFolder().Matches(listing)
            .Select(match => match.Groups["v"].Value)
            .Distinct()
            .OrderByDescending(VersionUtil.Parse)
            .ToList();

    /// <summary>The newest version of a package that has a build for the default PHP.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="package">The PECL package.</param>
    /// <returns>The version; null when PHP cannot be read or PECL has no build for it.</returns>
    public static async Task<string?> LatestForAsync(string root, string package)
    {
        PhpBuildInfo? php = await XdebugInstaller.ReadPhpBuildAsync(Path.Combine(root, "php"));
        return php is null ? null : await FindBuildAsync(package, php);
    }

    /// <summary>Downloads the newest build of a package for the default PHP and switches it on.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="package">The PECL package, such as "imagick".</param>
    /// <param name="name">The extension's name for messages, such as "Imagick".</param>
    /// <param name="status">Receives the line for the status text.</param>
    /// <param name="progress">Receives the download's progress; null while the size is unknown.</param>
    /// <returns>The installed version.</returns>
    /// <exception cref="InvalidOperationException">
    /// PHP could not be read, PECL has no build for it, or PHP does not load the extension afterwards.
    /// </exception>
    public static async Task<string> InstallAsync(
        string root,
        string package,
        string name,
        Action<string> status,
        Action<double?> progress)
    {
        string phpDir = Path.Combine(root, "php");
        PhpBuildInfo php = await XdebugInstaller.ReadPhpBuildAsync(phpDir)
            ?? throw new InvalidOperationException(Loc.T("Extras.ExtensionNoPhp"));

        // What the extension needs loaded before it comes first, so its line is above the extension's in php.ini.
        foreach (string needed in Needs(package))
        {
            if (await FindBuildAsync(needed, php) is { } neededVersion)
            {
                await FetchAsync(root, needed, neededVersion, php, name, status, progress);
                Enable(phpDir, needed);
            }
        }

        string version = await FindBuildAsync(package, php)
            ?? throw new InvalidOperationException(Loc.T("Extras.ExtensionNoBuild", name, php.Branch));
        await FetchAsync(root, package, version, php, name, status, progress);
        Enable(phpDir, package);

        Shell.RunResult modules = await Shell.RunAsync(
            Path.Combine(phpDir, "php.exe"), "-m", phpDir, TimeSpan.FromSeconds(20));
        if (!IsLoaded(modules.Output, package))
        {
            throw new InvalidOperationException(Loc.T("Extras.ExtensionNotLoading", name));
        }
        return version;
    }

    /// <summary>Whether php -m lists an extension.</summary>
    /// <param name="modules">What php -m printed: one module per line.</param>
    /// <param name="package">The PECL package, which is the module's name.</param>
    /// <returns>True when a line is exactly the name, ignoring case.</returns>
    internal static bool IsLoaded(string modules, string package) =>
        modules.Split('\n').Any(line => line.Trim().Equals(package, StringComparison.OrdinalIgnoreCase));

    /// <summary>Downloads one build and puts its files in place.</summary>
    private static async Task FetchAsync(
        string root,
        string package,
        string version,
        PhpBuildInfo php,
        string name,
        Action<string> status,
        Action<double?> progress)
    {
        string work = Path.Combine(Path.GetTempPath(), "XamppControl", "pecl-" + package);
        string zip = Path.Combine(work, $"{package}-{version}.zip");
        status(Loc.T("Extras.Downloading", name));
        await ReleaseFeeds.DownloadAsync(ZipUrl(package, version, php), zip, progress);

        status(Loc.T("Extras.Unpacking", name));
        progress(null);
        await Task.Run(() => CopyFiles(FileTools.ExtractToStaging(zip, Path.Combine(work, "unpacked")), root, package));
        FileTools.TryDelete(work);
    }

    /// <summary>Switches an extension on in php.ini when it is not on already.</summary>
    private static void Enable(string phpDir, string package)
    {
        PhpIni ini = PhpIni.Load(Path.Combine(phpDir, "php.ini"));
        PhpExtension? extension = ini.ListExtensions(Path.Combine(phpDir, "ext"))
            .FirstOrDefault(found => found.Name == package);
        if (extension is not null && !extension.IsEnabled)
        {
            ini.SetExtensionEnabled(extension, true);
            ini.Save();
        }
    }

    /// <summary>Comments out the php.ini line that loads an extension; its file stays until it is removed.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="package">The PECL package.</param>
    /// <returns>True when php.ini was changed; false when it did not load the extension.</returns>
    public static bool SwitchOff(string root, string package)
    {
        string phpDir = Path.Combine(root, "php");
        string iniPath = Path.Combine(phpDir, "php.ini");
        if (!File.Exists(iniPath))
        {
            return false;
        }

        PhpIni ini = PhpIni.Load(iniPath);
        PhpExtension? extension = ini.ListExtensions(Path.Combine(phpDir, "ext"))
            .FirstOrDefault(found => found.Name == package);
        if (extension is null || !extension.IsEnabled)
        {
            return false;
        }

        ini.SetExtensionEnabled(extension, false);
        ini.Save();
        return true;
    }

    /// <summary>The newest of a package's first few versions that has a build for the PHP; null when none has.</summary>
    private static async Task<string?> FindBuildAsync(string package, PhpBuildInfo php)
    {
        List<string> versions = ParseVersions(await ReleaseFeeds.GetStringAsync($"{Releases}{package}/"));
        foreach (string version in versions.Take(VersionsToTry))
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, ZipUrl(package, version, php));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using HttpResponseMessage response = await ReleaseFeeds.Http.SendAsync(request, timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                return version;
            }
            if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
            {
                response.EnsureSuccessStatusCode();
            }
        }
        return null;
    }

    /// <summary>Puts the extension into php\ext, and any libraries beside it where PHP and Apache find them.</summary>
    /// <param name="unpacked">The folder with the zip's files.</param>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="package">The PECL package.</param>
    private static void CopyFiles(string unpacked, string root, string package)
    {
        string dllName = DllName(package);
        string extension = Path.Combine(unpacked, dllName);
        if (!File.Exists(extension))
        {
            throw new InvalidDataException(Loc.T("Extras.ExtensionBadZip", dllName));
        }

        string phpDir = Path.Combine(root, "php");
        string apacheBin = Path.Combine(root, "apache", "bin");
        File.Copy(extension, Path.Combine(phpDir, "ext", dllName), overwrite: true);
        foreach (string library in Directory.EnumerateFiles(unpacked, "*.dll"))
        {
            string name = Path.GetFileName(library);
            if (name.Equals(dllName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            File.Copy(library, Path.Combine(phpDir, name), overwrite: true);
            if (Directory.Exists(apacheBin))
            {
                File.Copy(library, Path.Combine(apacheBin, name), overwrite: true);
            }
        }
    }

    [GeneratedRegex(@"href=""(?<v>\d+\.\d+\.\d+)/""")]
    private static partial Regex VersionFolder();
}
