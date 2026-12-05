using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using XamppControl.Core;
using XamppControl.Updates;

namespace XamppControl.Cms;

/// <summary>Asks each system's own release feed which versions exist.</summary>
public static class CmsFeed
{
    private const string JoomlaReleasesUrl = "https://api.github.com/repos/joomla/joomla-cms/releases?per_page=40";
    private const string DrupalReleasesUrl = "https://updates.drupal.org/release-history/drupal/current";

    // How many older branches a list offers below the latest release.
    private const int PreviousBranches = 4;

    /// <summary>The versions of a system to choose from, in the order the list shows them.</summary>
    /// <param name="system">The system.</param>
    /// <returns>
    /// The latest release first, then a release candidate or beta of the next one when one is out, then the newest
    /// release of a few older branches. WordPress also offers its nightly build.
    /// </returns>
    /// <exception cref="HttpRequestException">The feed can't be reached.</exception>
    /// <exception cref="InvalidOperationException">The feed names no release.</exception>
    public static async Task<List<CmsRelease>> GetReleasesAsync(CmsSystem system)
    {
        if (MockMachine.IsActive)
        {
            return MockMachine.CmsReleases(system.Kind);
        }

        List<CmsRelease> releases = system.Kind switch
        {
            CmsKind.WordPress => await WordPressFeed.GetReleasesAsync(),
            CmsKind.Joomla => Arrange(ParseJoomla(await ReleaseFeeds.GetStringAsync(JoomlaReleasesUrl))),
            _ => Arrange(ParseDrupal(await ReleaseFeeds.GetStringAsync(DrupalReleasesUrl))),
        };
        return releases.Count > 0
            ? releases
            : throw new InvalidOperationException(Loc.T("NewSite.NoReleaseInFeed"));
    }

    /// <summary>Reads Joomla's releases from GitHub.</summary>
    /// <param name="json">The body of the GitHub releases API for joomla/joomla-cms.</param>
    /// <returns>
    /// One release per entry that has a "Full_Package.zip" to download, newest first; drafts and entries without
    /// that file are skipped. Each is stable or a prerelease as its version says; none is marked latest yet.
    /// </returns>
    internal static List<CmsRelease> ParseJoomla(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        var releases = new List<CmsRelease>();
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return releases;
        }

        foreach (JsonElement entry in document.RootElement.EnumerateArray())
        {
            string? version = ReadString(entry, "tag_name")?.TrimStart('v');
            bool isDraft = entry.TryGetProperty("draft", out JsonElement draft)
                && draft.ValueKind == JsonValueKind.True;
            if (version is null || isDraft)
            {
                continue;
            }
            if (!entry.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            string? zipUrl = assets.EnumerateArray()
                .Select(asset => ReadString(asset, "browser_download_url"))
                .FirstOrDefault(url => url is not null
                    && url.EndsWith("Full_Package.zip", StringComparison.OrdinalIgnoreCase));
            if (zipUrl is not null)
            {
                releases.Add(new CmsRelease(version, ChannelOf(version), zipUrl, JoomlaMinimumPhp(version)));
            }
        }
        return releases;
    }

    /// <summary>Reads Drupal's releases from its update feed.</summary>
    /// <param name="xml">The body of updates.drupal.org/release-history/drupal/current.</param>
    /// <returns>
    /// One release per published entry with a zip, in the feed's order; development snapshots are skipped. Each is
    /// stable or a prerelease as its version says; none is marked latest yet.
    /// </returns>
    internal static List<CmsRelease> ParseDrupal(string xml)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(xml);
        }
        catch (XmlException)
        {
            // Not the feed (an error page, a proxy's answer): the same as a feed without releases.
            return [];
        }

        var releases = new List<CmsRelease>();
        foreach (XElement release in document.Descendants("release"))
        {
            string? version = release.Element("version")?.Value.Trim();
            string? status = release.Element("status")?.Value.Trim();
            string? zipUrl = release.Descendants("file")
                .Where(file => file.Element("archive_type")?.Value.Trim() == "zip")
                .Select(file => file.Element("url")?.Value.Trim())
                .FirstOrDefault(url => !string.IsNullOrEmpty(url));
            if (version is null || zipUrl is null || status != "published" || ChannelOf(version) == CmsChannel.Nightly)
            {
                continue;
            }
            releases.Add(new CmsRelease(version, ChannelOf(version), zipUrl, DrupalMinimumPhp(version)));
        }
        return releases;
    }

    /// <summary>Turns every release of a system into the short list the window shows.</summary>
    /// <param name="all">Every release the feed named, each marked stable (as "previous") or prerelease.</param>
    /// <returns>
    /// The highest stable release as the latest; the highest release candidate or beta above it, when there is one;
    /// then the highest release of each of the <see cref="PreviousBranches"/> branches below it.
    /// </returns>
    internal static List<CmsRelease> Arrange(List<CmsRelease> all)
    {
        List<CmsRelease> stable = all
            .Where(release => release.Channel == CmsChannel.Previous)
            .OrderByDescending(release => VersionUtil.Parse(release.Version))
            .ToList();
        if (stable.Count == 0)
        {
            return [];
        }

        CmsRelease latest = stable[0] with { Channel = CmsChannel.Latest };
        CmsRelease? upcoming = all
            .Where(release => release.IsPrerelease)
            .Where(release => VersionUtil.Parse(release.Version) > VersionUtil.Parse(latest.Version))
            .OrderByDescending(release => VersionUtil.Parse(release.Version))
            .ThenBy(release => release.Channel)
            .FirstOrDefault();
        IEnumerable<CmsRelease> previous = stable
            .Where(release => VersionUtil.MajorMinor(release.Version) != VersionUtil.MajorMinor(latest.Version))
            .GroupBy(release => VersionUtil.MajorMinor(release.Version))
            .Select(branch => branch.First())
            .Take(PreviousBranches);

        var arranged = new List<CmsRelease> { latest };
        if (upcoming is not null)
        {
            arranged.Add(upcoming);
        }
        arranged.AddRange(previous);
        return arranged;
    }

    /// <summary>What kind of build a version string names, for any of the systems.</summary>
    /// <param name="version">A version: "5.2.3", "5.3.0-rc1", "11.2.0-beta1", "11.x-dev", "7.2-RC1".</param>
    /// <returns>
    /// Release candidate for "rc", beta for "beta" or "alpha", nightly for "dev" or anything else that isn't plain
    /// numbers; otherwise <see cref="CmsChannel.Previous"/>, which the caller turns into Latest for the newest one.
    /// </returns>
    internal static CmsChannel ChannelOf(string version)
    {
        if (version.Contains("rc", StringComparison.OrdinalIgnoreCase))
        {
            return CmsChannel.ReleaseCandidate;
        }
        if (version.Contains("beta", StringComparison.OrdinalIgnoreCase)
            || version.Contains("alpha", StringComparison.OrdinalIgnoreCase))
        {
            return CmsChannel.Beta;
        }
        return version.All(character => char.IsAsciiDigit(character) || character == '.')
            ? CmsChannel.Previous
            : CmsChannel.Nightly;
    }

    // The feeds don't say which PHP a version needs; these are the systems' published requirements per major.
    private static string? JoomlaMinimumPhp(string version) => VersionUtil.Parse(version).Major switch
    {
        4 => "7.2.5",
        5 => "8.1",
        6 => "8.3",
        _ => null,
    };

    private static string? DrupalMinimumPhp(string version) => VersionUtil.Parse(version).Major switch
    {
        10 => "8.1",
        11 => "8.3",
        _ => null,
    };

    private static string? ReadString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out JsonElement property)
        && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
}
