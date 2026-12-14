using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Platform;
using XamppControl.Core;

namespace XamppControl.Php;

/// <summary>
/// PHP info in the panel's own style. PHP writes its usual phpinfo() page; the panel keeps every value in it and
/// replaces only the look: PHP's style sheet makes way for Assets\phpinfo.css, and Assets\phpinfo.js rearranges
/// the page into a top bar, a list of sections and one card per section, with a search. The result is a file in
/// the temp folder that opens in the browser, so it works with Apache and nginx stopped.
/// </summary>
public static partial class PhpInfoPage
{
    private static readonly Uri _cssUri = new("avares://XamppControl/Assets/phpinfo.css");
    private static readonly Uri _scriptUri = new("avares://XamppControl/Assets/phpinfo.js");
    private static readonly Uri _iconUri = new("avares://XamppControl/Assets/app.png");

    /// <summary>PHP's own page, untouched, beside the panel's; the page links to it.</summary>
    private const string OriginalName = "original.html";

    /// <summary>
    /// What PHP runs: the info page into one file, every loaded extension with its version into another.
    /// Written for PHP 5 as well, since the default PHP can be an old one.
    /// </summary>
    private const string Script = """
        <?php
        ob_start();
        phpinfo();
        file_put_contents(__DIR__ . '/original.html', ob_get_clean());
        $modules = array();
        foreach (get_loaded_extensions() as $name) {
            $modules[$name] = (string) phpversion($name);
        }
        file_put_contents(__DIR__ . '/modules.json', json_encode($modules));
        """;

    /// <summary>Asks the default PHP for its phpinfo() page and writes the restyled page to the temp folder.</summary>
    /// <param name="root">The XAMPP folder.</param>
    /// <param name="isDark">True opens the page in the dark theme, as the panel is; the page has a button to switch.</param>
    /// <returns>Full path of the page.</returns>
    /// <exception cref="InvalidOperationException">PHP is missing or did not write a phpinfo() page.</exception>
    public static async Task<string> CreateAsync(string root, bool isDark)
    {
        string phpDir = Path.Combine(root, "php");
        string exe = Path.Combine(phpDir, "php-cgi.exe");
        if (!File.Exists(exe))
        {
            throw new InvalidOperationException(Loc.T("PhpInfo.NoPhp", exe));
        }

        string work = Path.Combine(Path.GetTempPath(), "XamppControl", "phpinfo");
        Directory.CreateDirectory(work);
        string script = Path.Combine(work, "phpinfo.php");
        string original = Path.Combine(work, OriginalName);
        string modulesFile = Path.Combine(work, "modules.json");
        File.Delete(original);
        File.Delete(modulesFile);
        await File.WriteAllTextAsync(script, Script);

        // php-cgi writes the page as HTML, where php.exe writes plain text. PHP saves the page itself: read from
        // its output, the console's code page would garble the UTF-8 marks extensions such as Xdebug write.
        Shell.RunResult result = await Shell.RunAsync(
            exe, $"-q -d cgi.force_redirect=0 -f \"{script}\"", phpDir, TimeSpan.FromSeconds(30));
        string phpinfo = File.Exists(original) ? await File.ReadAllTextAsync(original, Encoding.UTF8) : "";
        if (result.TimedOut || !phpinfo.Contains("<html", StringComparison.OrdinalIgnoreCase))
        {
            string reason = (result.Error + " " + result.Output).Trim();
            throw new InvalidOperationException(
                Loc.T("PhpInfo.NoPage", reason.Length > 300 ? reason[..300] : reason));
        }

        // PHP's page names no character set; with one, the browser shows the original as it was meant.
        await File.WriteAllTextAsync(original, WithCharset(phpinfo), Encoding.UTF8);

        string page = Build(
            phpinfo,
            ReadAsset(_cssUri),
            ReadAsset(_scriptUri),
            isDark,
            "data:image/png;base64," + Convert.ToBase64String(ReadAssetBytes(_iconUri)),
            Texts(),
            File.Exists(modulesFile) ? await File.ReadAllTextAsync(modulesFile, Encoding.UTF8) : "",
            OriginalName);
        string file = Path.Combine(work, "phpinfo.html");
        await File.WriteAllTextAsync(file, page);
        return file;
    }

    /// <summary>Turns PHP's phpinfo() page into the panel's: its style sheet is replaced and the script added.</summary>
    /// <param name="phpinfo">The page as PHP wrote it.</param>
    /// <param name="css">The panel's style sheet for the page.</param>
    /// <param name="script">The script that rearranges the page.</param>
    /// <param name="isDark">True starts in the dark theme.</param>
    /// <param name="icon">The panel's icon as a data address; empty shows a plain square.</param>
    /// <param name="texts">The page's own texts by the keys the script asks for.</param>
    /// <param name="modules">Loaded extensions with their versions as a JSON object; anything else counts as none.</param>
    /// <param name="original">Address of PHP's own page for the Original link; empty leaves the link out.</param>
    /// <returns>The whole page, self-contained apart from that link.</returns>
    internal static string Build(
        string phpinfo,
        string css,
        string script,
        bool isDark,
        string icon,
        IReadOnlyDictionary<string, string> texts,
        string modules = "",
        string original = "")
    {
        string head = "<meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
            + "<style>" + css + "</style>";

        // A function as the replacement keeps $ and \ in the style sheet from being read as group references.
        string page = PhpStyle().Replace(phpinfo, _ => head, 1);
        if (!page.Contains(head, StringComparison.Ordinal))
        {
            page = page.Replace("</head>", head + "</head>", StringComparison.OrdinalIgnoreCase);
        }

        string theme = isDark ? "dark" : "light";
        page = HtmlTag().Replace(page, match => $"<html data-theme=\"{theme}\"{match.Groups["rest"].Value}>", 1);

        // The serializer escapes <, > and &, so no text can close the script element.
        string data = $"<script>window.PANEL_TEXT = {JsonSerializer.Serialize(texts)};"
            + $"window.PANEL_ICON = {JsonSerializer.Serialize(icon)};"
            + $"window.PANEL_MODULES = {JsonSerializer.Serialize(ParseModules(modules))};"
            + $"window.PANEL_RAW = {JsonSerializer.Serialize(original)};</script>";
        string scripts = data + "<script>" + script + "</script>";
        int end = page.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        return end < 0 ? page + scripts : page[..end] + scripts + page[end..];
    }

    /// <summary>The page's own texts in the panel's language.</summary>
    private static Dictionary<string, string> Texts() => new()
    {
        ["title"] = Loc.T("PhpInfo.Title"),
        ["search"] = Loc.T("PhpInfo.Search"),
        ["theme"] = Loc.T("PhpInfo.Theme"),
        ["general"] = Loc.T("PhpInfo.General"),
        ["summary"] = Loc.T("PhpInfo.Summary"),
        ["system"] = Loc.T("PhpInfo.System"),
        ["threads"] = Loc.T("PhpInfo.ThreadSafety"),
        ["build"] = Loc.T("PhpInfo.Build"),
        ["ini"] = "php.ini",
        ["none"] = Loc.T("PhpInfo.None"),
        ["footer"] = Loc.T("PhpInfo.Footer"),
        ["collapse"] = Loc.T("PhpInfo.Collapse"),
        ["expand"] = Loc.T("PhpInfo.Expand"),
        ["raw"] = Loc.T("PhpInfo.Original"),
        ["memory"] = Loc.T("PhpInfo.Memory"),
        ["uploads"] = Loc.T("PhpInfo.Uploads"),
        ["on"] = Loc.T("PhpInfo.On"),
        ["off"] = Loc.T("PhpInfo.Off"),
        ["notLoaded"] = Loc.T("PhpInfo.NotLoaded"),
        ["errors"] = Loc.T("PhpInfo.Errors"),
        ["shown"] = Loc.T("PhpInfo.Shown"),
        ["hidden"] = Loc.T("PhpInfo.Hidden"),
        ["differs"] = Loc.T("PhpInfo.Differs"),
        ["extensions"] = Loc.T("PhpInfo.Extensions"),
    };

    /// <summary>Reads PHP's list of extensions; a list that is not what was asked for counts as empty.</summary>
    private static Dictionary<string, string> ParseModules(string json)
    {
        var modules = new Dictionary<string, string>();
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty module in document.RootElement.EnumerateObject())
                {
                    modules[module.Name] = module.Value.ValueKind == JsonValueKind.String
                        ? module.Value.GetString() ?? ""
                        : "";
                }
            }
        }
        catch (JsonException)
        {
        }

        return modules;
    }

    /// <summary>Adds the character set to PHP's page, which names none.</summary>
    private static string WithCharset(string phpinfo)
    {
        Match head = HeadTag().Match(phpinfo);
        return head.Success
            ? phpinfo.Insert(head.Index + head.Length, "<meta charset=\"utf-8\">")
            : phpinfo;
    }

    private static string ReadAsset(Uri uri)
    {
        using var reader = new StreamReader(AssetLoader.Open(uri));
        return reader.ReadToEnd();
    }

    private static byte[] ReadAssetBytes(Uri uri)
    {
        using Stream stream = AssetLoader.Open(uri);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [GeneratedRegex(@"<style[^>]*>.*?</style>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex PhpStyle();

    [GeneratedRegex(@"<head[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex HeadTag();

    [GeneratedRegex(@"<html(?<rest>[^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlTag();
}
