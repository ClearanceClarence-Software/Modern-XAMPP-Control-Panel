using System.Collections.ObjectModel;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.Php;
using XamppControl.Updates;

namespace XamppControl.ViewModels;

/// <summary>One php.ini directive in the PHP settings window.</summary>
/// <param name="key">The directive, such as memory_limit.</param>
/// <param name="label">The name shown in the window.</param>
/// <param name="hint">One line under the box: the unit, an example, or what a special value means.</param>
/// <param name="currentValue">The value php.ini sets now; empty when it doesn't set it.</param>
public sealed class PhpSettingRow(string key, string label, string hint, string currentValue) : ObservableObject
{
    private string _value = currentValue;

    /// <summary>
    /// The usual values for the directive, offered in the field's list; any other value can still be typed.
    /// The current value is added when it is not one of them, so the list always shows what is set.
    /// </summary>
    public IReadOnlyList<string> Choices { get; } = WithCurrent(PhpSettingChoices.For(key), currentValue);

    private static List<string> WithCurrent(IReadOnlyList<string> usual, string current)
    {
        List<string> choices = [.. usual];
        if (current.Trim().Length > 0 && !choices.Contains(current.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            choices.Insert(0, current.Trim());
        }
        return choices;
    }

    /// <summary>The directive, such as memory_limit.</summary>
    public string Key { get; } = key;

    /// <summary>The name shown in the window.</summary>
    public string Label { get; } = label;

    /// <summary>The line under the box.</summary>
    public string Hint { get; } = hint;

    /// <summary>The value read from php.ini, to tell whether the user changed it.</summary>
    public string OriginalValue { get; } = currentValue;

    /// <summary>The value in the box.</summary>
    public string Value
    {
        get => _value;

        // An emptied list field hands over null where a text box gave an empty text.
        set => SetField(ref _value, value ?? "");
    }

    /// <summary>True when the box holds a value other than the one read from php.ini.</summary>
    public bool IsChanged => Value.Trim() != OriginalValue && Value.Trim().Length > 0;
}

/// <summary>The values the PHP settings fields offer in their lists.</summary>
public static class PhpSettingChoices
{
    private static readonly string[] _sizes = ["64M", "128M", "256M", "512M", "1024M", "2048M"];

    /// <summary>The usual values for a directive.</summary>
    /// <param name="key">The directive, such as memory_limit.</param>
    /// <returns>The values in the order they are listed; empty for a directive without usual values.</returns>
    public static IReadOnlyList<string> For(string key) => key switch
    {
        "memory_limit" => ["128M", "256M", "512M", "1024M", "2048M", "-1"],
        "upload_max_filesize" or "post_max_size" => _sizes,
        "max_execution_time" => ["30", "60", "120", "300", "600", "0"],
        "max_input_time" => ["60", "120", "300", "600", "-1"],
        "max_input_vars" => ["1000", "3000", "5000", "10000"],
        "display_errors" => ["On", "Off"],
        "date.timezone" =>
        [
            "UTC", "Europe/Oslo", "Europe/Berlin", "Europe/London", "Europe/Paris", "Europe/Istanbul",
            "America/New_York", "America/Chicago", "America/Los_Angeles", "America/Sao_Paulo",
            "Asia/Kolkata", "Asia/Shanghai", "Asia/Tokyo", "Australia/Sydney",
        ],
        _ => [],
    };
}

/// <summary>One extension's check box in the PHP settings window.</summary>
/// <param name="extension">The extension as php.ini loads it now.</param>
public sealed class PhpExtensionRow(PhpExtension extension) : ObservableObject
{
    private bool _isEnabled = extension.IsEnabled;

    /// <summary>The extension as read from php.ini.</summary>
    public PhpExtension Extension { get; } = extension;

    /// <summary>The check box's text: the name, with "(Zend)" for Zend extensions.</summary>
    public string Label => Extension.IsZend ? $"{Extension.Name} (Zend)" : Extension.Name;

    /// <summary>The check box.</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetField(ref _isEnabled, value);
    }

    /// <summary>True when the check box differs from php.ini.</summary>
    public bool IsChanged => IsEnabled != Extension.IsEnabled;
}

/// <summary>The PHP settings window: common php.ini values and the extensions, saved with an Apache restart.</summary>
public sealed class PhpSettingsViewModel : ObservableObject
{
    private const string LogTag = "php";

    // The directive with the keys of its label and hint; the texts are looked up on each load, so they follow the
    // language in use.
    private static readonly (string Key, string LabelKey, string HintKey)[] _commonSettings =
    [
        ("memory_limit", "PhpSettings.MemoryLimit", "PhpSettings.MemoryLimitHint"),
        ("upload_max_filesize", "PhpSettings.LargestUpload", "PhpSettings.LargestUploadHint"),
        ("post_max_size", "PhpSettings.LargestFormPost", "PhpSettings.LargestFormPostHint"),
        ("max_execution_time", "PhpSettings.MaxExecutionTime", "PhpSettings.MaxExecutionTimeHint"),
        ("max_input_time", "PhpSettings.MaxInputTime", "PhpSettings.MaxInputTimeHint"),
        ("max_input_vars", "PhpSettings.MaxInputVariables", "PhpSettings.MaxInputVariablesHint"),
        ("display_errors", "PhpSettings.DisplayErrors", "PhpSettings.DisplayErrorsHint"),
        ("date.timezone", "PhpSettings.TimeZone", "PhpSettings.TimeZoneHint"),
    ];

    private readonly MainViewModel _main;
    private bool _isBusy;
    private string _status = "";
    private string _xdebugStatus = "";
    private string _xdebugAction = "";
    private string? _xdebugUpdate;
    private bool _isXdebugInstalled;
    private bool _isXdebugEnabled;

    /// <summary>Reads php.ini from the active PHP and fills the settings and extensions.</summary>
    /// <param name="main">The panel; supplies the XAMPP folder, the editor and the log, and restarts Apache.</param>
    public PhpSettingsViewModel(MainViewModel main)
    {
        _main = main;
        IniPath = Path.Combine(main.Root, "php", "php.ini");
        string? phpVersion = XamppPaths.FileVersion(Path.Combine(main.Root, "php", "php.exe"));
        Title = MockMachine.Pretty(phpVersion is null ? IniPath : $"PHP {phpVersion}   ·   {IniPath}");
        Load();
    }

    /// <summary>Full path of the active PHP's php.ini.</summary>
    public string IniPath { get; }

    /// <summary>The line above the settings: the PHP version and the php.ini path.</summary>
    public string Title { get; }

    /// <summary>The common directives, in a fixed order.</summary>
    public ObservableCollection<PhpSettingRow> Settings { get; } = [];

    /// <summary>Every extension DLL in php\ext, sorted by name.</summary>
    public ObservableCollection<PhpExtensionRow> Extensions { get; } = [];

    /// <summary>True when php.ini was read; the settings and Save are disabled otherwise.</summary>
    public bool HasIni => File.Exists(IniPath);

    /// <summary>True while saving and restarting Apache.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(CanSave));
            }
        }
    }

    /// <summary>The opposite of <see cref="IsBusy"/>, for IsEnabled bindings.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>True when php.ini exists and nothing is being saved; enables Save.</summary>
    public bool CanSave => IsIdle && HasIni;

    /// <summary>The status line: what was saved, or why nothing could be.</summary>
    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    /// <summary>The Xdebug line: the installed version and whether php.ini loads it.</summary>
    public string XdebugStatus
    {
        get => _xdebugStatus;
        private set => SetField(ref _xdebugStatus, value);
    }

    /// <summary>The Xdebug button's text: "Install Xdebug", "Turn on" or "Turn off".</summary>
    public string XdebugAction
    {
        get => _xdebugAction;
        private set => SetField(ref _xdebugAction, value);
    }

    /// <summary>"Update to 3.5.3" when PECL has a newer build than the installed one; null otherwise.</summary>
    public string? XdebugUpdate
    {
        get => _xdebugUpdate;
        private set
        {
            if (SetField(ref _xdebugUpdate, value))
            {
                OnPropertyChanged(nameof(HasXdebugUpdate));
                OnPropertyChanged(nameof(XdebugUpdateLabel));
            }
        }
    }

    /// <summary>The update button's text, such as "Update to 3.5.3"; empty when there is no update.</summary>
    public string XdebugUpdateLabel => XdebugUpdate is { } version ? Loc.T("PhpSettings.UpdateTo", version) : "";

    /// <summary>True when the update button should show.</summary>
    public bool HasXdebugUpdate => XdebugUpdate is not null;

    /// <summary>Reads php.ini into <see cref="Settings"/> and <see cref="Extensions"/>.</summary>
    private void Load()
    {
        Settings.Clear();
        Extensions.Clear();
        LoadXdebugState(null);
        if (!HasIni)
        {
            Status = Loc.T("PhpSettings.NoPhpIniIn", Path.GetDirectoryName(IniPath));
            return;
        }

        PhpIni ini;
        List<PhpExtension> extensions;
        try
        {
            ini = PhpIni.Load(IniPath);
            extensions = ini.ListExtensions(Path.Combine(_main.Root, "php", "ext"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable php.ini or ext folder: the window opens empty with the reason in the status line.
            Status = Loc.T("PhpSettings.PhpIniOrExtCantBeRead", ex.Message);
            return;
        }

        foreach ((string key, string labelKey, string hintKey) in _commonSettings)
        {
            Settings.Add(new PhpSettingRow(key, Loc.T(labelKey), Loc.T(hintKey), ini.GetValue(key) ?? ""));
        }

        foreach (PhpExtension extension in extensions)
        {
            Extensions.Add(new PhpExtensionRow(extension));
        }
        LoadXdebugState(ini);
    }

    /// <summary>Fills the Xdebug line and button from the ext folder and php.ini.</summary>
    /// <param name="ini">The loaded php.ini; null when it couldn't be read, which shows Xdebug as unavailable.</param>
    private void LoadXdebugState(PhpIni? ini)
    {
        string? installed = XdebugInstaller.InstalledVersion(PhpDir);
        _isXdebugInstalled = installed is not null;
        _isXdebugEnabled = ini is not null && _isXdebugInstalled && XdebugInstaller.IsEnabled(ini);
        if (!_isXdebugInstalled)
        {
            XdebugStatus = Loc.T("PhpSettings.XdebugNotInstalled");
            XdebugAction = Loc.T("PhpSettings.InstallXdebug");
        }
        else if (installed == "?")
        {
            // A DLL without a file version: the line names Xdebug alone.
            XdebugStatus = Loc.T(_isXdebugEnabled ? "PhpSettings.XdebugInstalledOn" : "PhpSettings.XdebugInstalledOff");
            XdebugAction = Loc.T(_isXdebugEnabled ? "PhpSettings.TurnOff" : "PhpSettings.TurnOn");
        }
        else
        {
            XdebugStatus = Loc.T(
                _isXdebugEnabled ? "PhpSettings.XdebugVersionInstalledOn" : "PhpSettings.XdebugVersionInstalledOff",
                installed);
            XdebugAction = Loc.T(_isXdebugEnabled ? "PhpSettings.TurnOff" : "PhpSettings.TurnOn");
        }
        if (XdebugUpdate is { } update && VersionUtil.Parse(update) <= VersionUtil.Parse(installed))
        {
            XdebugUpdate = null;
        }
    }

    /// <summary>Asks PECL for the newest Xdebug and shows the update button when it's newer than the installed one.</summary>
    /// <returns>A task that completes when the check is done; a failed check shows nothing.</returns>
    public async Task CheckXdebugUpdateAsync()
    {
        if (!_isXdebugInstalled)
        {
            return;
        }
        try
        {
            // Only a version with a build for this PHP counts, so the button never offers what can't be installed.
            PhpBuildInfo? php = await XdebugInstaller.ReadPhpBuildAsync(PhpDir);
            string? latest = php is null
                ? null
                : await XdebugInstaller.FindBuildAsync(await XdebugInstaller.ListVersionsAsync(), php);
            string? installed = XdebugInstaller.InstalledVersion(PhpDir);
            XdebugUpdate = latest is not null && VersionUtil.Parse(latest) > VersionUtil.Parse(installed) ? latest : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            // Offline or PECL changed its page: the button simply doesn't show.
            _main.Write(LogTag, "Xdebug update check failed: " + ex.Message, LogLevel.Debug);
        }
    }

    /// <summary>The Xdebug button: installs it when missing, otherwise turns it on or off; Apache restarts.</summary>
    /// <returns>A task that completes after the restart or when the error is shown.</returns>
    public Task XdebugActionAsync() =>
        _isXdebugInstalled ? SetXdebugEnabledAsync(!_isXdebugEnabled) : InstallXdebugAsync(null);

    /// <summary>Installs the version the update button names and turns it on.</summary>
    /// <returns>A task that completes after the restart or when the error is shown.</returns>
    public Task UpdateXdebugAsync() => XdebugUpdate is { } version ? InstallXdebugAsync(version) : Task.CompletedTask;

    private async Task InstallXdebugAsync(string? version)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            Status = Loc.T("PhpSettings.ReadingThePhpBuild");
            PhpBuildInfo php = await XdebugInstaller.ReadPhpBuildAsync(PhpDir)
                ?? throw new InvalidOperationException(Loc.T("PhpSettings.PhpExeDidntReportVersion"));

            Status = Loc.T("PhpSettings.LookingForNewestXdebugBuild");
            IEnumerable<string> candidates = version is null ? await XdebugInstaller.ListVersionsAsync() : [version];
            version = await XdebugInstaller.FindBuildAsync(candidates, php)
                ?? throw new InvalidOperationException(Loc.T(
                    "PhpSettings.PeclHasNoWindowsBuild",
                    php.Branch,
                    php.Compiler,
                    php.IsThreadSafe ? "TS" : "NTS"));

            string file = await XdebugInstaller.InstallAsync(PhpDir, php, version, fraction =>
                Status = fraction is { } done
                    ? Loc.T("PhpSettings.DownloadingXdebugProgress", version, php.Branch, done)
                    : Loc.T("PhpSettings.DownloadingXdebug", version, php.Branch));
            _main.Write(LogTag, $"Installed Xdebug {version} to \"{file}\".", LogLevel.Ok);

            await WriteXdebugAsync(true);
            Status = Loc.T("PhpSettings.XdebugInstalledAndOn", version);
        }
        catch (Exception ex)
        {
            // Downloads, zips and php.ini can all fail; the window reports it and stays usable.
            _main.Write(LogTag, "Installing Xdebug failed: " + ex.Message, LogLevel.Error);
            Status = Loc.T("PhpSettings.XdebugCouldntBeInstalled", ex.Message);
        }
        finally
        {
            Load();
            IsBusy = false;
        }
    }

    private async Task SetXdebugEnabledAsync(bool isEnabled)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await WriteXdebugAsync(isEnabled);
            Status = Loc.T(isEnabled ? "PhpSettings.XdebugIsOn" : "PhpSettings.XdebugIsOff");
        }
        catch (Exception ex)
        {
            // Writes php.ini and restarts Apache; report rather than crash.
            _main.Write(LogTag, "Changing Xdebug failed: " + ex.Message, LogLevel.Error);
            Status = Loc.T("PhpSettings.XdebugCouldntBeChanged", ex.Message);
        }
        finally
        {
            Load();
            IsBusy = false;
        }
    }

    /// <summary>Writes the Xdebug lines to a fresh read of php.ini and restarts Apache when it runs.</summary>
    /// <param name="isEnabled">True loads the DLL; false comments it out.</param>
    private async Task WriteXdebugAsync(bool isEnabled)
    {
        PhpIni ini = PhpIni.Load(IniPath);
        XdebugInstaller.SetEnabled(ini, isEnabled);
        ini.Save();
        _main.Write(LogTag, isEnabled ? "Xdebug enabled in php.ini." : "Xdebug disabled in php.ini.");
        Load();

        if (_main.FindModule("Apache") is { IsRunning: true } apache)
        {
            Status = Loc.T("Common.RestartingApache");
            await apache.RestartForConfigChangeAsync();
        }
        // With nginx, PHP runs in helper processes, which read php.ini when they start.
        if (_main.FindModule(NginxDriver.Name) is { IsRunning: true } nginx1)
        {
            await nginx1.RestartForConfigChangeAsync();
        }
    }

    private string PhpDir => Path.Combine(_main.Root, "php");

    /// <summary>Writes the changed values and extensions to php.ini and restarts Apache when it runs.</summary>
    /// <returns>A task that completes after the restart, or at once when nothing changed.</returns>
    public async Task SaveAsync()
    {
        List<PhpSettingRow> changedSettings = Settings.Where(setting => setting.IsChanged).ToList();
        List<PhpExtensionRow> changedExtensions = Extensions.Where(extension => extension.IsChanged).ToList();
        if (changedSettings.Count == 0 && changedExtensions.Count == 0)
        {
            Status = Loc.T("PhpSettings.NothingChanged");
            return;
        }

        IsBusy = true;
        try
        {
            WriteChanges(changedSettings, changedExtensions);
            Load();

            if (_main.FindModule("Apache") is { IsRunning: true } apache)
            {
                Status = Loc.T("Common.RestartingApache");
                await apache.RestartForConfigChangeAsync();
            }
            // With nginx, PHP runs in helper processes, which read php.ini when they start.
            if (_main.FindModule(NginxDriver.Name) is { IsRunning: true } nginx2)
            {
                await nginx2.RestartForConfigChangeAsync();
            }

            Status = Loc.T("PhpSettings.SavedPreviousKeptAsBak");
        }
        catch (Exception ex)
        {
            // Saving writes php.ini and restarts Apache, so anything may fail; the window reports it and stays
            // usable instead of crashing the panel.
            _main.Write(LogTag, "Saving php.ini failed: " + ex.Message, LogLevel.Error);
            Status = Loc.T("PhpSettings.PhpIniCouldntBeSaved", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Applies the changes to a fresh read of php.ini, saves it and logs each change.</summary>
    /// <param name="changedSettings">The directives whose box changed.</param>
    /// <param name="changedExtensions">The extensions whose check box changed.</param>
    /// <exception cref="IOException">php.ini cannot be read or written.</exception>
    private void WriteChanges(List<PhpSettingRow> changedSettings, List<PhpExtensionRow> changedExtensions)
    {
        // Read again, so an edit made in a text editor while the window was open isn't overwritten.
        PhpIni ini = PhpIni.Load(IniPath);
        foreach (PhpSettingRow setting in changedSettings)
        {
            ini.SetValue(setting.Key, setting.Value.Trim());
            _main.Write(LogTag, $"{setting.Key} = {setting.Value.Trim()} (was {DisplayValue(setting.OriginalValue)})");
        }
        foreach (PhpExtensionRow extension in changedExtensions)
        {
            ini.SetExtensionEnabled(extension.Extension, extension.IsEnabled);
            string change = extension.IsEnabled ? "enabled" : "disabled";
            _main.Write(LogTag, $"Extension {extension.Extension.Name} {change}");
        }
        ini.Save();
        _main.Write(LogTag, "php.ini saved.", LogLevel.Ok);
    }

    /// <summary>Opens php.ini in the configured editor.</summary>
    public void OpenIni() => Shell.OpenInEditor(IniPath, _main.Settings.Editor);

    /// <summary>
    /// Opens PHP info in the browser: PHP's own phpinfo() page for the default PHP, in the panel's style.
    /// </summary>
    /// <param name="isDark">True when the panel shows its dark theme; the page starts in the same one.</param>
    /// <returns>A task that completes when the browser was asked to open the page, or the reason it wasn't is shown.</returns>
    public async Task OpenPhpInfoAsync(bool isDark)
    {
        if (IsBusy)
        {
            return;
        }

        if (MockMachine.IsActive)
        {
            // The pretend PC has no PHP to ask.
            Status = Loc.T("PhpInfo.Opened");
            return;
        }

        IsBusy = true;
        try
        {
            Status = Loc.T("PhpInfo.Reading");
            string page = await PhpInfoPage.CreateAsync(_main.Root, isDark);
            Shell.OpenUrl(new Uri(page).AbsoluteUri, _main.Settings.Browser);
            Status = Loc.T("PhpInfo.Opened");
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            _main.Write(LogTag, "PHP info couldn't be made: " + ex.Message, LogLevel.Error);
            Status = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string DisplayValue(string value) => value.Length == 0 ? "not set" : value;
}
