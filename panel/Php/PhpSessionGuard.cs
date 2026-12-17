using XamppControl.Updates;

namespace XamppControl.Php;

/// <summary>
/// Looks after one php.ini setting that stops apps on PHP 8.5 and newer: with
/// <c>session.upload_progress.enabled</c> on, PHP refuses every change to the session settings while a page runs
/// ("Session ini settings cannot be changed at runtime…"). phpMyAdmin sets its cookie that way and fails with an
/// error page; so do other apps. XAMPP's own php.ini has the setting on, and it is carried over to a new PHP.
/// </summary>
public static class PhpSessionGuard
{
    /// <summary>The setting; it only tracks the progress of uploads in the session, which few apps use.</summary>
    public const string Directive = "session.upload_progress.enabled";

    private static readonly Version _firstStrictPhp = new(8, 5);

    /// <summary>Whether a PHP version refuses session changes while the setting is on.</summary>
    /// <param name="phpVersion">The version, such as "8.5.13"; null or unreadable counts as old.</param>
    /// <returns>True for PHP 8.5 and newer.</returns>
    public static bool Applies(string? phpVersion) => VersionUtil.Parse(phpVersion) >= _firstStrictPhp;

    /// <summary>Whether a php.ini value switches a setting on.</summary>
    /// <param name="value">The value as php.ini has it; null when no line sets it.</param>
    /// <returns>True for On, 1, True and Yes in any case; PHP's own default for this setting is off.</returns>
    internal static bool IsOn(string? value) => value?.Trim().ToLowerInvariant() is "on" or "1" or "true" or "yes";

    /// <summary>Whether a PHP build has the setting on and is new enough for that to stop apps.</summary>
    /// <param name="phpDir">The build's folder, with its php.ini.</param>
    /// <param name="phpVersion">The build's version.</param>
    /// <returns>True when apps on this build cannot change their session settings.</returns>
    public static bool Blocks(string phpDir, string? phpVersion)
    {
        if (!Applies(phpVersion))
        {
            return false;
        }

        try
        {
            string ini = Path.Combine(phpDir, "php.ini");
            return File.Exists(ini) && IsOn(PhpIni.Load(ini).GetValue(Directive));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A php.ini that can't be read is not reported here; PHP settings says so when it is opened.
            return false;
        }
    }

    /// <summary>Switches the setting off in a build's php.ini.</summary>
    /// <param name="phpDir">The build's folder.</param>
    /// <returns>True when php.ini was changed; false when the setting was not on or there is no php.ini.</returns>
    /// <exception cref="IOException">php.ini cannot be read or written.</exception>
    public static bool TurnOff(string phpDir)
    {
        string path = Path.Combine(phpDir, "php.ini");
        if (!File.Exists(path))
        {
            return false;
        }

        PhpIni ini = PhpIni.Load(path);
        if (!IsOn(ini.GetValue(Directive)))
        {
            return false;
        }

        ini.SetValue(Directive, "Off");
        ini.Save();
        return true;
    }
}
