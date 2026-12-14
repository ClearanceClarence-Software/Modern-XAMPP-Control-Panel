using XamppControl.Core;
using XamppControl.Updates;

namespace XamppControl.Php;

/// <summary>
/// A site's own PHP version. A site with none runs on the PHP Apache loads (php\), as every site did before. A
/// site with one is answered by that version's php-cgi.exe, which <see cref="PhpHelpers"/> keeps running on a
/// local port while Apache runs; the site's virtual host sends its .php requests there.
/// </summary>
public static class SitePhp
{
    private const int FirstPort = 9000;

    /// <summary>The branch of a version: "8.3" for "8.3.29".</summary>
    /// <param name="version">A PHP version.</param>
    /// <returns>Major and minor with a dot; the text itself when it has no dot.</returns>
    public static string Branch(string version)
    {
        string[] parts = version.Trim().Split('.');
        return parts.Length < 2 ? version.Trim() : $"{parts[0]}.{parts[1]}";
    }

    /// <summary>The local port a branch's helper listens on: 9074 for 7.4, 9083 for 8.3.</summary>
    /// <param name="version">A PHP version.</param>
    /// <returns>The port; 9000 when the version has no readable numbers.</returns>
    public static int Port(string version)
    {
        string[] parts = Branch(version).Split('.');
        bool isReadable = parts.Length == 2
            && int.TryParse(parts[0], out int major)
            && int.TryParse(parts[1], out int minor)
            && major is >= 0 and < 100
            && minor is >= 0 and < 10;
        return isReadable ? FirstPort + (int.Parse(parts[0]) * 10) + int.Parse(parts[1]) : FirstPort;
    }

    /// <summary>The branches the sites ask for, each once, newest first.</summary>
    /// <param name="sites">The sites.</param>
    /// <returns>One version per branch as a site names it; empty when every site runs on the default.</returns>
    public static List<string> InUse(IEnumerable<Site> sites) =>
        sites
            .Select(site => site.Php.Trim())
            .Where(version => version.Length > 0)
            .GroupBy(Branch)
            .Select(branch => branch.First())
            .OrderByDescending(VersionUtil.Parse)
            .ToList();

    /// <summary>Picks the installed build for a version a site asks for.</summary>
    /// <param name="installed">The installed PHP builds, from the version store.</param>
    /// <param name="wanted">The version the site names.</param>
    /// <returns>
    /// The build of exactly that version, or else the newest one of its branch, so a site set to 8.3.29 follows
    /// to 8.3.30 when that replaces it; null when no build of the branch is installed.
    /// </returns>
    public static InstalledVersion? Pick(IReadOnlyList<InstalledVersion> installed, string wanted)
    {
        string version = wanted.Trim();
        if (version.Length == 0)
        {
            return null;
        }

        return installed.FirstOrDefault(build => build.Version == version)
            ?? installed
                .Where(build => Branch(build.Version) == Branch(version))
                .OrderByDescending(build => VersionUtil.Parse(build.Version))
                .FirstOrDefault();
    }

    /// <summary>The installed build for a version a site asks for.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="wanted">The version the site names.</param>
    /// <returns>The build as <see cref="Pick"/> chooses it; null when there is none.</returns>
    public static InstalledVersion? Resolve(string root, string wanted) =>
        wanted.Trim().Length == 0 ? null : Pick(VersionStore.List(root, Component.Php), wanted);

    /// <summary>The version of the PHP in root\php, which every site without a version of its own runs on.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <returns>The version; "8.0" when php.exe cannot be read, which only decides the helper's port.</returns>
    public static string DefaultVersion(string root) =>
        XamppPaths.FileVersion(Path.Combine(root, "php", "php.exe")) ?? "8.0";

    /// <summary>The text for Apache's row: the branches the sites use besides the default.</summary>
    /// <param name="sites">The sites.</param>
    /// <returns>"8.3, 7.4"; empty when every site runs on the default.</returns>
    public static string Summary(IEnumerable<Site> sites) => string.Join(", ", InUse(sites).Select(Branch));
}
