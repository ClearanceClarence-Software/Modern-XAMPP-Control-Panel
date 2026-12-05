using System.Text.RegularExpressions;
using XamppControl.Core;

namespace XamppControl.Cms;

/// <summary>What kind of build a version is; decides its label and where it sorts in the list.</summary>
public enum CmsChannel
{
    /// <summary>The newest stable release.</summary>
    Latest,

    /// <summary>A release candidate of the next version.</summary>
    ReleaseCandidate,

    /// <summary>A beta of the next version.</summary>
    Beta,

    /// <summary>Tonight's build of the development trunk.</summary>
    Nightly,

    /// <summary>The newest release of an older branch.</summary>
    Previous,
}

/// <summary>A build of a content management system that can be installed.</summary>
/// <param name="Version">The version as the system writes it: "7.1.5", "7.2-RC1", "5.3.0-rc1", or "nightly".</param>
/// <param name="Channel">What kind of build it is.</param>
/// <param name="ZipUrl">Where the zip is downloaded from.</param>
/// <param name="MinimumPhp">The oldest PHP it runs on, e.g. "7.4"; null when the feed didn't say.</param>
public sealed record CmsRelease(string Version, CmsChannel Channel, string ZipUrl, string? MinimumPhp)
{
    /// <summary>The version for the list: "7.1.5", "7.2 RC1", "7.2 Beta 3", or "Nightly build".</summary>
    public string Label => Channel == CmsChannel.Nightly
        ? Loc.T("NewSite.NightlyBuild")
        : CmsVersions.Pretty(Version);

    /// <summary>
    /// The label beside the version: "latest", "release candidate", "beta", "trunk"; empty for older ones.
    /// </summary>
    public string ChannelText => Channel switch
    {
        CmsChannel.Latest => Loc.T("NewSite.ChannelLatest"),
        CmsChannel.ReleaseCandidate => Loc.T("NewSite.ChannelRc"),
        CmsChannel.Beta => Loc.T("NewSite.ChannelBeta"),
        CmsChannel.Nightly => Loc.T("NewSite.ChannelNightly"),
        _ => "",
    };

    /// <summary>True when there is a label to show beside the version.</summary>
    public bool HasChannelText => Channel != CmsChannel.Previous;

    /// <summary>True for the newest stable release; its label is green.</summary>
    public bool IsLatest => Channel == CmsChannel.Latest;

    /// <summary>
    /// True for builds that aren't finished: release candidates, betas and nightlies; their label is amber.
    /// </summary>
    public bool IsPrerelease =>
        Channel is CmsChannel.ReleaseCandidate or CmsChannel.Beta or CmsChannel.Nightly;

    /// <summary>
    /// Where the zip's SHA-1 is published. Only wordpress.org publishes one next to its release zips; null for its
    /// nightly build and for the other systems.
    /// </summary>
    public string? ChecksumUrl =>
        ZipUrl.StartsWith(WordPressFeed.ReleaseZipPrefix, StringComparison.OrdinalIgnoreCase) ? ZipUrl + ".sha1" : null;

    public override string ToString() => Label;
}

/// <summary>Reads the version names the systems give their builds.</summary>
public static partial class CmsVersions
{
    /// <summary>A version as people write it.</summary>
    /// <param name="version">A version as WordPress writes it: "7.2-RC1", "7.2-beta3".</param>
    /// <returns>"7.2 RC1", "7.2 Beta 3"; a stable version unchanged.</returns>
    public static string Pretty(string version)
    {
        Match match = Prerelease().Match(version);
        if (!match.Success)
        {
            return version;
        }

        string kind = match.Groups["kind"].Value.Equals("RC", StringComparison.OrdinalIgnoreCase) ? "RC" : "Beta ";
        return $"{match.Groups["version"].Value} {kind}{match.Groups["number"].Value}";
    }

    [GeneratedRegex(@"^(?<version>\d+\.\d+(\.\d+)?)-(?<kind>RC|beta)(?<number>\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex Prerelease();
}
