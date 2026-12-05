using System.Text.Json;
using System.Text.RegularExpressions;
using XamppControl.Core;
using XamppControl.Updates;

namespace XamppControl.Cms;

/// <summary>A language WordPress can be installed in.</summary>
/// <param name="Locale">WordPress's code for it, e.g. "nb_NO"; "en_US" is built in.</param>
/// <param name="Name">The language's own name, e.g. "Norsk bokmål".</param>
/// <param name="PackageUrl">Where its language pack is downloaded from; null for English, which needs none.</param>
public sealed record WordPressLanguage(string Locale, string Name, string? PackageUrl)
{
    /// <summary>English (United States): what WordPress is written in.</summary>
    public static WordPressLanguage English { get; } = new("en_US", "English (United States)", null);

    public override string ToString() => Name;
}

/// <summary>Asks wordpress.org which versions and languages exist.</summary>
public static partial class WordPressFeed
{
    /// <summary>What the address of every release zip on wordpress.org starts with; the version follows.</summary>
    public const string ReleaseZipPrefix = "https://wordpress.org/wordpress-";

    private const string VersionCheckUrl = "https://api.wordpress.org/core/version-check/1.7/";
    private const string StableCheckUrl = "https://api.wordpress.org/core/stable-check/1.0/";
    private const string TranslationsUrl = "https://api.wordpress.org/translations/core/1.0/";
    private const string NightlyUrl = "https://wordpress.org/nightly-builds/wordpress-latest.zip";

    // How many older branches the list offers below the latest release.
    private const int PreviousBranches = 5;

    /// <summary>The versions to choose from, in the order the list shows them.</summary>
    /// <returns>
    /// The latest release first, then release candidates and betas when one is out, the nightly build, and the newest
    /// release of a few older branches.
    /// </returns>
    /// <exception cref="HttpRequestException">wordpress.org can't be reached.</exception>
    /// <exception cref="InvalidOperationException">The answer names no release.</exception>
    public static async Task<List<CmsRelease>> GetReleasesAsync()
    {
        if (MockMachine.IsActive)
        {
            return MockMachine.WordPressReleases();
        }

        List<CmsRelease> offers = ParseOffers(await ReleaseFeeds.GetStringAsync(VersionCheckUrl));
        CmsRelease latest = offers.FirstOrDefault(offer => offer.Channel == CmsChannel.Latest)
            ?? throw new InvalidOperationException(Loc.T("NewSite.NoReleaseInFeed"));

        // The next version's betas and release candidates come from the same check on the "beta" channel. Between
        // release cycles there are none, and a failed request only means the list is shorter.
        List<CmsRelease> upcoming = await TryAsync(async () =>
            ParseOffers(await ReleaseFeeds.GetStringAsync(VersionCheckUrl + "?channel=beta"))
                .Where(offer => offer.IsPrerelease)
                .Where(offer => VersionUtil.Parse(offer.Version) > VersionUtil.Parse(latest.Version))
                .ToList());
        List<CmsRelease> previous = await TryAsync(async () =>
            ParseStableCheck(await ReleaseFeeds.GetStringAsync(StableCheckUrl), latest.Version));

        return
        [
            latest,
            .. upcoming,
            new CmsRelease("nightly", CmsChannel.Nightly, NightlyUrl, latest.MinimumPhp),
            .. previous,
        ];
    }

    /// <summary>The languages to choose from.</summary>
    /// <returns>English first, then every language wordpress.org has a pack for, by name.</returns>
    /// <exception cref="HttpRequestException">wordpress.org can't be reached.</exception>
    public static async Task<List<WordPressLanguage>> GetLanguagesAsync()
    {
        if (MockMachine.IsActive)
        {
            return MockMachine.WordPressLanguages();
        }

        return ParseTranslations(await ReleaseFeeds.GetStringAsync(TranslationsUrl));
    }

    /// <summary>Reads the offers of a core version check.</summary>
    /// <param name="json">The body of api.wordpress.org/core/version-check/1.7/.</param>
    /// <returns>
    /// One release per different version, in the feed's order. The first stable one is the latest; any other stable
    /// one counts as an older branch. Offers without a version are skipped.
    /// </returns>
    internal static List<CmsRelease> ParseOffers(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        var releases = new List<CmsRelease>();
        if (!document.RootElement.TryGetProperty("offers", out JsonElement offers)
            || offers.ValueKind != JsonValueKind.Array)
        {
            return releases;
        }

        bool hasLatest = false;
        foreach (JsonElement offer in offers.EnumerateArray())
        {
            string? version = ReadString(offer, "version") ?? ReadString(offer, "current");
            if (version is null || releases.Any(release => release.Version == version))
            {
                continue;
            }

            CmsChannel channel = Classify(version);
            if (channel == CmsChannel.Previous && !hasLatest)
            {
                channel = CmsChannel.Latest;
                hasLatest = true;
            }
            releases.Add(new CmsRelease(version, channel, ZipUrlFor(version), ReadString(offer, "php_version")));
        }
        return releases;
    }

    /// <summary>Picks the newest release of each older branch from the list of every stable version.</summary>
    /// <param name="json">
    /// The body of api.wordpress.org/core/stable-check/1.0/: version to "latest", "outdated" or "insecure".
    /// </param>
    /// <param name="latestVersion">The latest release; its own branch is left out.</param>
    /// <returns>
    /// The newest release of the <see cref="PreviousBranches"/> branches before it, newest branch first.
    /// </returns>
    internal static List<CmsRelease> ParseStableCheck(string json, string latestVersion)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        string latestBranch = VersionUtil.MajorMinor(latestVersion);
        return document.RootElement.EnumerateObject()
            .Select(entry => entry.Name)
            .Where(version => StableVersion().IsMatch(version) && VersionUtil.MajorMinor(version) != latestBranch)
            .Where(version => VersionUtil.Parse(version) < VersionUtil.Parse(latestVersion))
            .GroupBy(version => VersionUtil.MajorMinor(version))
            .Select(branch => branch.MaxBy(version => VersionUtil.Parse(version)) ?? branch.Key)
            .OrderByDescending(version => VersionUtil.Parse(version))
            .Take(PreviousBranches)
            .Select(version => new CmsRelease(version, CmsChannel.Previous, ZipUrlFor(version), null))
            .ToList();
    }

    /// <summary>Reads the list of core language packs.</summary>
    /// <param name="json">The body of api.wordpress.org/translations/core/1.0/.</param>
    /// <returns>
    /// English first, then the languages by their own name; entries without a code or a package are skipped.
    /// </returns>
    internal static List<WordPressLanguage> ParseTranslations(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        var languages = new List<WordPressLanguage>();
        if (document.RootElement.TryGetProperty("translations", out JsonElement translations)
            && translations.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement translation in translations.EnumerateArray())
            {
                string? locale = ReadString(translation, "language");
                string? package = ReadString(translation, "package");
                if (locale is null || package is null)
                {
                    continue;
                }

                string name = ReadString(translation, "native_name")
                    ?? ReadString(translation, "english_name")
                    ?? locale;
                languages.Add(new WordPressLanguage(locale, name, package));
            }
        }

        // The names are for reading, so they sort the way the user's language sorts them (å after z in Norwegian).
        return
        [
            WordPressLanguage.English,
            .. languages.OrderBy(language => language.Name, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    /// <summary>What kind of build a version string names.</summary>
    /// <param name="version">A version as WordPress writes it.</param>
    /// <returns>
    /// Release candidate for "-RC", beta for "-beta", nightly for "-alpha" or a build number after the version;
    /// otherwise <see cref="CmsChannel.Previous"/>, which the caller turns into Latest for the newest one.
    /// </returns>
    internal static CmsChannel Classify(string version)
    {
        if (version.Contains("-RC", StringComparison.OrdinalIgnoreCase))
        {
            return CmsChannel.ReleaseCandidate;
        }
        if (version.Contains("-beta", StringComparison.OrdinalIgnoreCase))
        {
            return CmsChannel.Beta;
        }
        return StableVersion().IsMatch(version) ? CmsChannel.Previous : CmsChannel.Nightly;
    }

    /// <summary>Where wordpress.org keeps the zip of a release.</summary>
    /// <param name="version">A stable, beta or release candidate version.</param>
    /// <returns>The download address; its SHA-1 is at the same address with ".sha1" added.</returns>
    internal static string ZipUrlFor(string version) => $"{ReleaseZipPrefix}{version}.zip";

    /// <summary>Runs a request whose answer only adds to the list.</summary>
    /// <param name="request">The request.</param>
    /// <returns>
    /// Its result; an empty list when wordpress.org can't be reached or answers something unreadable.
    /// </returns>
    private static async Task<List<CmsRelease>> TryAsync(Func<Task<List<CmsRelease>>> request)
    {
        try
        {
            return await request();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // The latest release is already known; without this answer the list is only shorter.
            return [];
        }
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out JsonElement property)
        && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    [GeneratedRegex(@"^\d+\.\d+(\.\d+)?$")]
    private static partial Regex StableVersion();
}
