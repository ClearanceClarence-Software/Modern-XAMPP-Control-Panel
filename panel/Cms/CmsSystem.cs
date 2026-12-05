using System.Text.RegularExpressions;
using XamppControl.Core;

namespace XamppControl.Cms;

/// <summary>The content management systems the panel can set up.</summary>
public enum CmsKind
{
    /// <summary>WordPress: installed completely by the panel.</summary>
    WordPress,

    /// <summary>Joomla: prepared by the panel, finished in Joomla's own installer.</summary>
    Joomla,

    /// <summary>Drupal: prepared by the panel, finished in Drupal's own installer.</summary>
    Drupal,
}

/// <summary>What the panel knows about one content management system.</summary>
/// <param name="Kind">Which system it is.</param>
/// <param name="Name">Its name as it writes it itself.</param>
/// <param name="IsInstalledByPanel">
/// True when the panel runs the system's install itself, so the site is ready to log in to. False when the panel
/// prepares the files, the database and the address, and the user finishes in the system's own installer.
/// </param>
/// <param name="AdminPath">The path of the admin pages below the site's address, e.g. "wp-admin/".</param>
/// <param name="AdminLabel">The text of the button that opens the admin pages.</param>
/// <param name="InstallerPath">The path of the system's own installer; empty when the panel installs it.</param>
/// <param name="MarkerFile">A file every download of the system holds; a zip without it is not that system.</param>
public sealed record CmsSystem(
    CmsKind Kind,
    string Name,
    bool IsInstalledByPanel,
    string AdminPath,
    string AdminLabel,
    string InstallerPath,
    string MarkerFile)
{
    /// <summary>Every system, in the order the window offers them.</summary>
    public static IReadOnlyList<CmsSystem> All { get; } =
    [
        new(CmsKind.WordPress, "WordPress", true, "wp-admin/", "wp-admin", "", "wp-config-sample.php"),
        new(
            CmsKind.Joomla,
            "Joomla",
            false,
            "administrator/",
            "Admin",
            "installation/index.php",
            @"installation\index.php"),
        new(CmsKind.Drupal, "Drupal", false, "user/login", "Log in", "core/install.php", @"core\install.php"),
    ];

    /// <summary>WordPress, the system the window starts on.</summary>
    public static CmsSystem WordPress => All[0];

    /// <summary>Finds a system by its kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The system.</returns>
    public static CmsSystem For(CmsKind kind) => All.First(system => system.Kind == kind);

    /// <summary>
    /// What to know before the system's installer runs on XAMPP, as a sentence; empty when there is nothing.
    /// </summary>
    public string Hint => Kind switch
    {
        CmsKind.Drupal => Loc.T("NewSite.HintDrupal"),
        CmsKind.Joomla => Loc.T("NewSite.HintJoomla"),
        _ => "",
    };

    public override string ToString() => Name;
}

/// <summary>A system found in a site's folder.</summary>
/// <param name="System">Which system it is.</param>
/// <param name="Version">Its version; empty when the folder doesn't say.</param>
public sealed record InstalledCms(CmsSystem System, string Version)
{
    /// <summary>"WordPress 7.1.5", or the name alone without a version.</summary>
    public string Label => Version.Length > 0 ? $"{System.Name} {Version}" : System.Name;
}

/// <summary>Looks into a site's folder for a system the panel knows.</summary>
public static partial class CmsDetector
{
    /// <summary>Finds the system in a folder.</summary>
    /// <param name="folder">A site's folder.</param>
    /// <returns>The system and its version; null when the folder holds none of them or can't be read.</returns>
    public static InstalledCms? Detect(string folder)
    {
        if (MockMachine.IsActive)
        {
            return MockMachine.CmsIn(folder);
        }

        try
        {
            if (ReadVersion(folder, @"wp-includes\version.php", WordPressVersion()) is { } wordPressVersion)
            {
                return new InstalledCms(CmsSystem.For(CmsKind.WordPress), wordPressVersion);
            }
            if (ReadVersion(folder, @"administrator\manifests\files\joomla.xml", JoomlaVersion()) is { } joomla)
            {
                return new InstalledCms(CmsSystem.For(CmsKind.Joomla), joomla);
            }
            if (ReadVersion(folder, @"core\lib\Drupal.php", DrupalVersion()) is { } drupal)
            {
                return new InstalledCms(CmsSystem.For(CmsKind.Drupal), drupal);
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // A folder that can't be read is simply not shown as a system.
            return null;
        }
    }

    /// <summary>Reads a version out of the text of a system's version file.</summary>
    /// <param name="kind">Which system the file belongs to.</param>
    /// <param name="text">The file's text.</param>
    /// <returns>The version; null when the text doesn't hold one.</returns>
    internal static string? VersionIn(CmsKind kind, string text)
    {
        Regex pattern = kind switch
        {
            CmsKind.WordPress => WordPressVersion(),
            CmsKind.Joomla => JoomlaVersion(),
            _ => DrupalVersion(),
        };
        Match match = pattern.Match(text);
        return match.Success ? match.Groups["version"].Value : null;
    }

    private static string? ReadVersion(string folder, string relativeFile, Regex pattern)
    {
        string file = Path.Combine(folder, relativeFile);
        if (!File.Exists(file))
        {
            return null;
        }

        // The file is the system's; when its version line can't be read the system is still there.
        Match match = pattern.Match(File.ReadAllText(file));
        return match.Success ? match.Groups["version"].Value : "";
    }

    [GeneratedRegex(@"\$wp_version\s*=\s*'(?<version>[^']+)'")]
    private static partial Regex WordPressVersion();

    [GeneratedRegex(@"<version>(?<version>[^<]+)</version>")]
    private static partial Regex JoomlaVersion();

    [GeneratedRegex(@"const\s+VERSION\s*=\s*'(?<version>[^']+)'")]
    private static partial Regex DrupalVersion();
}
