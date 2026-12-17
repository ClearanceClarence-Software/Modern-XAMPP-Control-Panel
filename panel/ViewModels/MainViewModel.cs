using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using Avalonia.Threading;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.Updates;

namespace XamppControl.ViewModels;

/// <summary>The main window: module rows, log pane, side buttons and the status polling behind them.</summary>
public sealed class MainViewModel : ObservableObject, IModuleHost, IDisposable
{
    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _updateTimer;
    private readonly HashSet<ComponentUpdate> _announcedUpdates = [];
    private readonly object _logFileLock = new();
    private IReadOnlyList<ComponentUpdate> _componentUpdates = [];
    private LatestComponents? _latestComponents;
    private bool _isRefreshing;
    private string _root = "";
    private string _subtitle = "";
    private int _logFontSize;
    private AppRelease? _appUpdate;
    private string _appUpdateNotes = "";
    private bool _isInstallingAppUpdate;
    private string _appUpdateStatus = "";
    private double _appUpdateProgress;
    private bool _isAppUpdateProgressIndeterminate = true;

    /// <summary>Loads the modules and runs the startup sequence in the background, which then starts polling.</summary>
    /// <param name="settings">The loaded settings; kept and updated in place when the Config dialog saves.</param>
    public MainViewModel(AppSettings settings)
    {
        Settings = settings;
        Shell.UsePowerShell = settings.UsePowerShell;
        _logFontSize = settings.LogFontSize;

        ShellCommand = new RelayCommand(OpenShell);
        ExplorerCommand = new RelayCommand(() => Shell.Open(Root));
        ServicesCommand = new RelayCommand(() => Shell.Open("services.msc"));
        HelpCommand = new RelayCommand(
            () => Shell.OpenUrl("https://www.apachefriends.org/faq_windows.html", Settings.Browser));
        ClearLogCommand = new RelayCommand(() => Log.Clear());
        OpenAppUpdateCommand = new RelayCommand(
            () => Shell.OpenUrl(AppUpdate?.Url ?? AppUpdateCheck.ReleasesUrl, Settings.Browser));

        LoadModules();
        Loc.Changed += OnLanguageChanged;

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _pollTimer.Tick += async (_, _) => await RefreshAsync(quiet: false);

        // A panel left open for days still hears about updates.
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(24) };
        _updateTimer.Tick += async (_, _) => await CheckDailyAsync();

        _ = StartupAsync();
    }

    /// <summary>The panel's settings; the same instance for the app's lifetime, updated in place on save.</summary>
    public AppSettings Settings { get; }

    /// <summary>One row per known module, in catalog order; rebuilt when the folder or the settings change.</summary>
    public ObservableCollection<ModuleViewModel> Modules { get; } = [];

    /// <summary>The log pane's entries, oldest first, trimmed to <see cref="AppSettings.MaxLogLines"/>.</summary>
    public ObservableCollection<LogEntry> Log { get; } = [];

    /// <summary>The XAMPP folder from the settings; it may hold no XAMPP (see <see cref="HasXampp"/>).</summary>
    public string Root
    {
        get => _root;
        private set
        {
            if (SetField(ref _root, value))
            {
                OnPropertyChanged(nameof(MissingXamppText));
            }
        }
    }

    /// <summary>The banner shown while <see cref="HasXampp"/> is false; names the folder that holds no XAMPP.</summary>
    public string MissingXamppText => Loc.T("Main.NothingToControlAt", MockMachine.Pretty(Root));

    /// <summary>The header's second line: "PHP version · folder", or the folder alone when php.exe has none.</summary>
    public string Subtitle
    {
        get => _subtitle;
        private set => SetField(ref _subtitle, value);
    }

    /// <summary>The log pane's font size in points, as last saved in the Config dialog.</summary>
    public int LogFontSize
    {
        get => _logFontSize;
        private set => SetField(ref _logFontSize, value);
    }

    /// <summary>True when the Modern layout is chosen: the sidebar with the tools as pages.</summary>
    public bool IsModernLayout => Settings.Layout == AppLayout.Modern;

    /// <summary>The panel's own version, shown in the header.</summary>
    public string Version => BuildInfo.Version;

    /// <summary>A newer release of the panel found at startup; null when none was found or checking is off.</summary>
    public AppRelease? AppUpdate
    {
        get => _appUpdate;
        private set
        {
            if (SetField(ref _appUpdate, value))
            {
                OnPropertyChanged(nameof(HasAppUpdate));
                OnPropertyChanged(nameof(AppUpdateText));
                OnPropertyChanged(nameof(AppUpdateDetail));
                OnPropertyChanged(nameof(CanInstallAppUpdate));
                OnPropertyChanged(nameof(AppUpdateHint));
            }
        }
    }

    /// <summary>True when <see cref="AppUpdate"/> is set; shows the update notice.</summary>
    public bool HasAppUpdate => AppUpdate is not null;

    /// <summary>
    /// The second line of the update notice, e.g. "v1.0.1 · See what's new"; empty without an update.
    /// </summary>
    public string AppUpdateDetail => AppUpdate is { } update ? Loc.T("Main.UpdateDetail", update.Version) : "";

    /// <summary>The What's new window's heading, e.g. "v0.2.1 is available"; empty without an update.</summary>
    public string AppUpdateText => AppUpdate is { } update ? Loc.T("Main.VersionIsAvailable", update.Version) : "";

    /// <summary>The line under the What's new title, naming the running version.</summary>
    public string AppUpdateSubtitle => Loc.T("WhatsNew.YouHaveHeresWhatChanged", BuildInfo.Version);

    /// <summary>
    /// What changed since the running version: the notes of every newer release, newest first, each under its
    /// version; empty without an update.
    /// </summary>
    public string AppUpdateNotes
    {
        get => _appUpdateNotes;
        private set => SetField(ref _appUpdateNotes, value);
    }

    /// <summary>Opens the release page of <see cref="AppUpdate"/>, or the releases list when there is none.</summary>
    public RelayCommand OpenAppUpdateCommand { get; }

    /// <summary>True when the update can be installed from here: the release has a zip and this is a plain exe.</summary>
    public bool CanInstallAppUpdate => AppUpdate?.ZipUrl is not null && AppUpdater.CanSelfUpdate && !IsInstallingAppUpdate;

    /// <summary>The line next to the What's new buttons: how the update is applied, or why it can't be from here.</summary>
    public string AppUpdateHint
    {
        get
        {
            if (!AppUpdater.CanSelfUpdate)
            {
                return Loc.T("WhatsNew.RunningFromTheIde");
            }
            return AppUpdate?.ZipUrl is null
                ? Loc.T("WhatsNew.ThisReleaseHasNoZip")
                : Loc.T("WhatsNew.InstallDownloadsTheSignedZip");
        }
    }

    /// <summary>True while the update downloads; disables the buttons and shows the progress bar.</summary>
    public bool IsInstallingAppUpdate
    {
        get => _isInstallingAppUpdate;
        private set
        {
            if (SetField(ref _isInstallingAppUpdate, value))
            {
                OnPropertyChanged(nameof(CanInstallAppUpdate));
            }
        }
    }

    /// <summary>The update's current step, or the error it stopped at.</summary>
    public string AppUpdateStatus
    {
        get => _appUpdateStatus;
        private set
        {
            if (SetField(ref _appUpdateStatus, value))
            {
                OnPropertyChanged(nameof(HasAppUpdateStatus));
            }
        }
    }

    /// <summary>True once an update has started or failed, so the status area shows.</summary>
    public bool HasAppUpdateStatus => AppUpdateStatus.Length > 0;

    /// <summary>The download as 0..100.</summary>
    public double AppUpdateProgress
    {
        get => _appUpdateProgress;
        private set => SetField(ref _appUpdateProgress, value);
    }

    /// <summary>True while the size of the download isn't known.</summary>
    public bool IsAppUpdateProgressIndeterminate
    {
        get => _isAppUpdateProgressIndeterminate;
        private set => SetField(ref _isAppUpdateProgressIndeterminate, value);
    }

    /// <summary>
    /// Downloads and stages <see cref="AppUpdate"/> and starts the script that swaps the exe after the panel exits.
    /// </summary>
    /// <returns>True when the caller should now close the panel; false when nothing was changed (the status says why).</returns>
    public async Task<bool> InstallAppUpdateAsync()
    {
        if (AppUpdate is not { } release || !CanInstallAppUpdate)
        {
            return false;
        }

        IsInstallingAppUpdate = true;
        IsAppUpdateProgressIndeterminate = true;
        try
        {
            if (MockMachine.IsActive)
            {
                // Only played: the bar runs and the install gives up, without touching the staging folder.
                AppUpdateStatus = Loc.T("Updates.Downloading", release.Version);
                await MockMachine.PlayDownloadAsync(fraction =>
                {
                    IsAppUpdateProgressIndeterminate = fraction is null;
                    AppUpdateProgress = (fraction ?? 0) * 100;
                });
                return false;
            }

            string newExe = await AppUpdater.DownloadAsync(
                release,
                status: text => AppUpdateStatus = text,
                progress: fraction =>
                {
                    IsAppUpdateProgressIndeterminate = fraction is null;
                    AppUpdateProgress = (fraction ?? 0) * 100;
                });

            AppUpdateStatus = Loc.T("WhatsNew.Restarting");
            if (!AppUpdater.ApplyOnExit(newExe))
            {
                AppUpdateStatus = Loc.T("WhatsNew.ThisBuildCantReplaceItself");
                return false;
            }

            Write("update", $"Updating to {release.Version}: the panel restarts in a moment.", LogLevel.Ok);
            return true;
        }
        catch (Exception ex)
        {
            // Downloads, checksums, zips and the script can each fail; the window reports it and nothing is changed.
            Write("update", "Update failed: " + ex.Message, LogLevel.Error);
            AppUpdateStatus = Loc.T("WhatsNew.UpdateFailed", ex.Message);
            return false;
        }
        finally
        {
            IsInstallingAppUpdate = false;
        }
    }

    /// <summary>True when the current folder contains apache or mysql.</summary>
    public bool HasXampp => XamppPaths.IsXampp(Root);

    /// <summary>Opens a command prompt in the XAMPP folder, through xampp_shell.bat when there is one.</summary>
    public RelayCommand ShellCommand { get; }

    /// <summary>Opens the XAMPP folder in Explorer.</summary>
    public RelayCommand ExplorerCommand { get; }

    /// <summary>Opens the Windows Services console.</summary>
    public RelayCommand ServicesCommand { get; }

    /// <summary>Opens the Apache Friends Windows FAQ in the configured browser.</summary>
    public RelayCommand HelpCommand { get; }

    /// <summary>Empties the log pane; the log file, when enabled, keeps its lines.</summary>
    public RelayCommand ClearLogCommand { get; }

    // ── startup / settings ───────────────────────────────────

    /// <summary>Resolves the XAMPP folder and rebuilds <see cref="Modules"/> and the header from it.</summary>
    private void LoadModules()
    {
        Root = XamppPaths.Resolve(Settings);

        Modules.Clear();
        foreach (ModuleDriver driver in ModuleCatalog.Create(Root, Settings))
        {
            Modules.Add(new ModuleViewModel(driver, this));
        }

        string? phpVersion = XamppPaths.FileVersion(Path.Combine(Root, "php", "php.exe"));
        Subtitle = MockMachine.Pretty(phpVersion is null ? Root : $"PHP {phpVersion} · {Root}");
        OnPropertyChanged(nameof(HasXampp));
        OnPropertyChanged(nameof(MissingXamppText));
        OnPropertyChanged(nameof(ComponentUpdateTip));
        OnPropertyChanged(nameof(XdebugUpdateTip));
        foreach (ModuleViewModel module in Modules)
        {
            module.RaiseUpdateHintChanged();
        }
    }

    /// <summary>
    /// Re-reads the texts this class builds itself after the language changed. The module rows need nothing here:
    /// <see cref="ApplySettingsAsync"/> rebuilds them right after it switches the language.
    /// </summary>
    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(AppUpdateDetail));
        OnPropertyChanged(nameof(AppUpdateText));
        OnPropertyChanged(nameof(AppUpdateSubtitle));
        OnPropertyChanged(nameof(AppUpdateHint));
        OnPropertyChanged(nameof(MissingXamppText));
    }

    /// <summary>
    /// Logs the startup lines the original XAMPP panel writes, checks services and ports, starts polling and
    /// then starts the autostart modules.
    /// </summary>
    /// <returns>A task that completes after "Control Panel Ready" is logged.</returns>
    private async Task StartupAsync()
    {
        Write("main", "Initializing Control Panel");
        Write("main", $"Control Panel Version: {BuildInfo.Version}  [ Compiled: {BuildInfo.CompiledOn} ]");
        Debug("main", $"Settings file: \"{Path.Combine(AppSettings.Folder, "settings.json")}\"");
        LogInstallation();

        await RefreshAsync(quiet: true);

        await LogInstalledServicesAsync();
        LogAlreadyRunning();

        if (Settings.CheckPortsOnStartup)
        {
            await CheckDefaultPortsAsync();
        }

        _pollTimer.Start();
        _updateTimer.Start();

        // The mock machine's Autostart ticks are for the Config window; its scenes start the modules themselves.
        if (!MockMachine.IsActive)
        {
            await AutoStartModulesAsync();
        }

        Write("main", "Control Panel Ready");

        // A shortcut the user removed by hand stays removed; one that points at an old location is rewritten.
        if (Settings.StartMenuShortcut && StartMenu.Exists)
        {
            await SyncStartMenuShortcutAsync();
        }

        if (Settings.CheckForAppUpdates)
        {
            await CheckForAppUpdateAsync(isManual: false);
            await CheckForComponentUpdatesAsync();
        }
    }

    /// <summary>Newer builds of the installed PHP, MariaDB and Mailpit; empty until the startup check has run.</summary>
    public IReadOnlyList<ComponentUpdate> ComponentUpdates
    {
        get => _componentUpdates;
        private set
        {
            _componentUpdates = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasComponentUpdates));
            OnPropertyChanged(nameof(HasVersionUpdates));
            OnPropertyChanged(nameof(ComponentUpdateCount));
            OnPropertyChanged(nameof(ComponentUpdateTip));
            OnPropertyChanged(nameof(HasXdebugUpdate));
            OnPropertyChanged(nameof(XdebugUpdateTip));
            foreach (ModuleViewModel module in Modules)
            {
                module.RaiseUpdateHintChanged();
            }
        }
    }

    /// <summary>True when <see cref="ComponentUpdates"/> has entries.</summary>
    public bool HasComponentUpdates => ComponentUpdates.Count > 0;

    /// <summary>The updates the Versions window installs: PHP, MariaDB and Mailpit.</summary>
    private IEnumerable<ComponentUpdate> VersionUpdates => ComponentUpdates.Where(update => !update.IsInPhpWindow);

    /// <summary>True when Versions has an update to install; shows the count on its button.</summary>
    public bool HasVersionUpdates => VersionUpdates.Any();

    /// <summary>The number on the Versions button.</summary>
    public string ComponentUpdateCount => VersionUpdates.Count().ToString(CultureInfo.CurrentCulture);

    /// <summary>True when a newer Xdebug exists for the active PHP; shows a mark on the PHP button.</summary>
    public bool HasXdebugUpdate => ComponentUpdates.Any(update => update.IsInPhpWindow);

    /// <summary>The PHP button's tooltip while a newer Xdebug exists; null otherwise, so no tooltip shows.</summary>
    public string? XdebugUpdateTip =>
        ComponentUpdates.FirstOrDefault(update => update.IsInPhpWindow) is { } update ? DescribeUpdate(update) : null;

    /// <summary>The Versions button's tooltip: one line per newer build; null without any, so no tooltip shows.</summary>
    public string? ComponentUpdateTip
    {
        get
        {
            List<string> lines = VersionUpdates.Select(DescribeUpdate).ToList();
            if (NewPhpBranchText is { } news)
            {
                lines.Add(news);
            }
            return lines.Count > 0 ? string.Join("\n", lines) : null;
        }
    }

    /// <summary>
    /// The news that a whole new PHP branch exists ("PHP 8.6 is out…"); null when the installed branch is the
    /// newest. It is news, not an update: it shows in the log and the Versions tooltip, never as a count or on a row.
    /// </summary>
    public string? NewPhpBranchText
    {
        get
        {
            string? installed = XamppPaths.FileVersion(Path.Combine(Root, "php", "php.exe"));
            if (_latestComponents?.PhpNewBranch is not { } newest || installed is null
                || VersionUtil.Parse(VersionUtil.MajorMinor(newest)) <= VersionUtil.Parse(VersionUtil.MajorMinor(installed)))
            {
                return null;
            }
            return Loc.T("Main.NewPhpBranchIsOut", VersionUtil.MajorMinor(newest), newest, VersionUtil.MajorMinor(installed));
        }
    }

    /// <summary>The newer build that belongs to a module's row.</summary>
    /// <param name="module">The module's display name.</param>
    /// <returns>The update, or null when the row's component is current or was never checked.</returns>
    public ComponentUpdate? ComponentUpdateFor(string module) =>
        ComponentUpdates.FirstOrDefault(update => update.Module == module);

    /// <summary>The sentence for one newer build, as the tooltips show it.</summary>
    /// <param name="update">The newer build.</param>
    /// <returns>"An update for PHP 8.5 is available: 8.5.13 (you have 8.5.12). Open Versions to install it."</returns>
    public static string DescribeUpdate(ComponentUpdate update) => Loc.T(
        update.IsInPhpWindow ? "Main.XdebugIsAvailable" : "Main.ComponentIsAvailable",
        update.Label,
        update.Latest,
        update.Installed);

    /// <summary>
    /// Asks the release feeds for patch releases of the installed PHP, MariaDB and Mailpit, and says what it
    /// finds in the log, on the Versions button and on the module rows. Offline, it finds nothing.
    /// </summary>
    /// <param name="isQuiet">
    /// True changes the notices without writing to the log; used after the Versions window closes, when another
    /// PHP or MariaDB may be active and the feeds must be asked about that one.
    /// </param>
    /// <returns>A task that completes when the feeds have answered or failed.</returns>
    public async Task CheckForComponentUpdatesAsync(bool isQuiet = false)
    {
        if (!HasXampp || !MockMachine.ChecksComponentUpdates || !Settings.CheckForAppUpdates)
        {
            _latestComponents = null;
            ComponentUpdates = [];
            return;
        }

        Debug("main", "Checking for new PHP, MariaDB, Mailpit and Xdebug versions");
        LatestComponents latest;
        try
        {
            latest = await ComponentUpdateCheck.FetchAsync(Root);

            // A feed that didn't answer this time (offline) keeps what it said before; Compare ignores an
            // answer that is about another branch than the one installed now.
            if (_latestComponents is { } old)
            {
                latest = latest with
                {
                    Php = latest.Php ?? old.Php,
                    PhpNewBranch = latest.PhpNewBranch ?? old.PhpNewBranch,
                    MariaDb = latest.MariaDb ?? old.MariaDb,
                    Mailpit = latest.Mailpit ?? old.Mailpit,
                    Xdebug = latest.Xdebug ?? old.Xdebug,
                };
            }
            _latestComponents = latest;
            RefreshComponentUpdates();
        }
        catch (Exception ex)
        {
            // Runs from a timer and from click handlers, where nothing may escape: a version file that can't be
            // read or a folder that vanished only means no notices this time.
            Debug("main", "Checking for new versions failed: " + ex.Message);
            return;
        }

        // With debug output on, the log says what each feed answered, so a missing notice can be explained.
        Debug("main", $"Newest in the feeds: PHP {latest.Php ?? "(no answer)"} (newer branch: " +
            $"{latest.PhpNewBranch ?? "none"}), MariaDB " +
            $"{latest.MariaDb ?? "(no answer)"}, Mailpit {latest.Mailpit ?? "(no answer)"}, Xdebug " +
            $"{latest.Xdebug ?? "(not installed or no answer)"}");
        if (ComponentUpdates.Count == 0)
        {
            Debug("main", "Nothing newer than what is installed");
        }
        if (isQuiet)
        {
            return;
        }

        // Each update is said once per run: the daily re-check only writes what it has not written before.
        foreach (ComponentUpdate update in ComponentUpdates.Where(update => _announcedUpdates.Add(update)))
        {
            Write("update",
                $"An update for {update.Label} is available: {update.Latest} (you have {update.Installed}). " +
                $"Open {(update.IsInPhpWindow ? "PHP" : "Versions")} to install it.",
                LogLevel.Ok);
        }

        // A new branch is news, not an update of the PHP in use: the log says it once per branch, ever; after
        // that it only stays in the Versions button's tooltip.
        if (latest.PhpNewBranch is { } newest && NewPhpBranchText is not null
            && Settings.AnnouncedPhpBranch != VersionUtil.MajorMinor(newest))
        {
            Write("update",
                $"PHP {VersionUtil.MajorMinor(newest)} is out ({newest}). Your PHP keeps working as it is; " +
                "Versions can install the new one next to it.");
            Settings.AnnouncedPhpBranch = VersionUtil.MajorMinor(newest);
            try
            {
                Settings.Save();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not being able to remember it only means the line is written again at the next start.
                Debug("main", "Couldn't save the settings: " + ex.Message);
            }
        }
    }

    /// <summary>
    /// The daily look for updates while the panel stays open: the panel's own and the installed components'.
    /// Runs only with "Check for new versions" on; what was already said is not said again.
    /// </summary>
    /// <returns>A task that completes when both checks have finished.</returns>
    private async Task CheckDailyAsync()
    {
        if (!Settings.CheckForAppUpdates)
        {
            return;
        }

        try
        {
            if (AppUpdate is null)
            {
                await CheckForAppUpdateAsync(isManual: false);
            }
            await CheckForComponentUpdatesAsync();
        }
        catch (Exception ex)
        {
            // Called from a timer, where an exception would end the panel; a failed look is tried again tomorrow.
            Debug("main", "Update check failed: " + ex.Message);
        }
    }

    /// <summary>
    /// Starts what "Start all" stands for: the modules ticked as Autostart in Config, or Apache and MySQL when
    /// none is ticked. Modules that already run, are busy or are not installed are left alone.
    /// </summary>
    /// <returns>A task that completes when every start attempt has finished.</returns>
    public async Task StartAllAsync()
    {
        List<string> ticked = ModuleCatalog.Names.Where(Settings.IsAutoStart).ToList();
        IEnumerable<string> names = ticked.Count > 0 ? ticked : ["Apache", "MySQL"];
        foreach (string name in names)
        {
            if (Find(name) is { IsInstalled: true } module)
            {
                await module.StartIfStoppedAsync();
            }
        }
    }

    /// <summary>
    /// Opens phpMyAdmin in the browser. The running web server serves it, Apache or nginx; when neither runs,
    /// Apache is offered to be started first.
    /// </summary>
    /// <param name="database">A database to open in it; null opens phpMyAdmin's start page.</param>
    /// <param name="confirmStartApache">Asks whether to start Apache; only called when it isn't running.</param>
    /// <returns>
    /// False when Apache is missing or didn't come up when started; true otherwise, also when the user declined.
    /// </returns>
    public async Task<bool> OpenPhpMyAdminAsync(string? database, Func<Task<bool>> confirmStartApache)
    {
        // nginx serves phpMyAdmin at the same address as Apache, so a running nginx needs no Apache.
        bool isNginxServing = Find(NginxDriver.Name) is { IsRunning: true };
        if (!isNginxServing)
        {
            if (Find("Apache") is not { IsInstalled: true } apache)
            {
                return false;
            }
            if (!apache.IsRunning)
            {
                if (!await confirmStartApache())
                {
                    return true;
                }

                await apache.StartIfStoppedAsync();
                if (!apache.IsRunning)
                {
                    return false;
                }
            }
        }

        int port = Settings.Services.ApachePort;
        string host = port == 80 ? "localhost" : $"localhost:{port}";
        string page = database is null ? "" : $"index.php?db={Uri.EscapeDataString(database)}";
        Shell.OpenUrl($"http://{host}/phpmyadmin/{page}", Settings.Browser);
        return true;
    }

    /// <summary>
    /// Compares the installed versions with what the last check found, without asking the feeds again; called
    /// after the Versions window closes, so an installed update clears its notice.
    /// </summary>
    public void RefreshComponentUpdates() =>
        ComponentUpdates = _latestComponents is { } latest && HasXampp
            ? ComponentUpdateCheck.Compare(Root, latest)
            : [];

    /// <summary>The About window's "Check for updates": the same check, with the outcome as one line.</summary>
    /// <returns>"vX.Y.Z is available", "You have the newest version", or why the check failed.</returns>
    public Task<string> CheckForAppUpdateNowAsync() => CheckForAppUpdateAsync(isManual: true);

    /// <summary>Looks for a newer release; a manual check also reports "up to date" and failures.</summary>
    /// <param name="isManual">True when started from the About window, so every outcome is returned.</param>
    /// <returns>One line describing the outcome.</returns>
    private async Task<string> CheckForAppUpdateAsync(bool isManual)
    {
        List<AppRelease> newerReleases;
        try
        {
            newerReleases = await AppUpdateCheck.FindNewerAsync(BuildInfo.Version);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Being offline is normal for a local server panel; the failure is only shown with debug output on.
            Debug("main", "Update check failed: " + ex.Message);
            return Loc.T("About.CouldntReachGitHub", ex.Message);
        }

        if (newerReleases.Count == 0)
        {
            AppUpdate = null;
            if (isManual)
            {
                Write("update", $"You have the newest version ({BuildInfo.Version}).");
            }
            return Loc.T("About.YouHaveTheNewestVersion", BuildInfo.Version);
        }

        AppUpdateNotes = string.Join("\n\n", newerReleases.Select(release =>
            release.Notes.Length > 0 ? $"{release.Version}\n{release.Notes}" : release.Version));
        AppUpdate = newerReleases[0];
        Write("update",
            $"{BuildInfo.AppName} {AppUpdate.Version} is available (you have {BuildInfo.Version}). " +
            "Click the link in the header to see what's new.",
            LogLevel.Ok);
        return Loc.T("About.VersionIsAvailable", AppUpdate.Version);
    }

    /// <summary>Logs the XAMPP folder and which modules it has, or an error when the folder holds no XAMPP.</summary>
    private void LogInstallation()
    {
        if (!XamppPaths.IsXampp(Root))
        {
            Write("main",
                $"No XAMPP installation found at \"{Root}\". Choose the folder that holds apache and mysql " +
                "(the banner above or \"Change…\" in the header), or install XAMPP from apachefriends.org first.",
                LogLevel.Error);
            return;
        }

        Write("main", $"XAMPP Installation Directory: \"{Root}\\\"");
        Debug("main", "Checking for module existence");
        foreach (ModuleViewModel module in Modules)
        {
            Debug("main", $"{module.Name}: {(module.IsInstalled ? "found" : "not installed")}");
        }
    }

    /// <summary>Reads each module's service state and logs the modules installed as a Windows service.</summary>
    /// <returns>A task that completes once every module's service state is known.</returns>
    private async Task LogInstalledServicesAsync()
    {
        Debug("main", "Checking for Windows services");
        foreach (ModuleViewModel module in Modules)
        {
            await module.RefreshServiceStateAsync();
            if (module.IsServiceInstalled)
            {
                Write(module.Driver.Tag, $"{module.Name} Service detected");
            }
        }
    }

    /// <summary>Logs the modules that were already running when the panel started, with their PIDs.</summary>
    private void LogAlreadyRunning()
    {
        foreach (ModuleViewModel module in Modules.Where(candidate => candidate.IsRunning))
        {
            Write(module.Driver.Tag, $"{module.Name} already running{ModuleDriver.PidText(module.PidValues)}");
        }
    }

    /// <summary>Starts every installed, stopped module that has autostart switched on, one after another.</summary>
    /// <returns>A task that completes when the last autostart module has been started.</returns>
    private async Task AutoStartModulesAsync()
    {
        foreach (string name in ModuleCatalog.Names.Where(Settings.IsAutoStart))
        {
            if (Find(name) is not { } module)
            {
                continue;
            }

            if (!module.IsInstalled)
            {
                Write("main", $"Autostart is on for {name}, but {name} isn't installed; skipping it.", LogLevel.Warn);
                continue;
            }

            Write("main", $"Autostart active: starting {name}");
            await module.StartIfStoppedAsync();
        }
    }

    /// <summary>
    /// Makes the Start menu match the setting: creates the shortcut when it is wanted and missing or points at an
    /// exe that has since moved, and removes it when it is no longer wanted.
    /// </summary>
    /// <returns>A task that completes when the shortcut is in step; failures are logged, never thrown.</returns>
    private async Task SyncStartMenuShortcutAsync()
    {
        if (MockMachine.IsActive)
        {
            return;
        }

        string exe = Environment.ProcessPath ?? "";
        if (!Settings.StartMenuShortcut)
        {
            if (StartMenu.Exists)
            {
                bool isRemoved = StartMenu.Remove();
                Write("main",
                    isRemoved ? "Start menu shortcut removed." : "The Start menu shortcut couldn't be removed.",
                    isRemoved ? LogLevel.Info : LogLevel.Warn);
            }
            return;
        }

        bool isCurrent = StartMenu.Exists
            && string.Equals(Settings.ShortcutTarget, exe, StringComparison.OrdinalIgnoreCase);
        if (isCurrent)
        {
            return;
        }

        if (await StartMenu.CreateAsync())
        {
            Settings.ShortcutTarget = exe;
            Settings.Save();
            Write("main", "Start menu shortcut created: search Windows for \"XAMPP\".", LogLevel.Ok);
        }
        else
        {
            Write("main", "The Start menu shortcut couldn't be created.", LogLevel.Warn);
        }
    }

    /// <summary>Saves the settings edited in the Config dialog and reloads the modules so they take effect.</summary>
    /// <param name="edited">The dialog's edited copy; its values are copied into <see cref="Settings"/>.</param>
    /// <returns>A task that completes after the modules are reloaded and "Configuration saved" is logged.</returns>
    public async Task ApplySettingsAsync(AppSettings edited)
    {
        bool isLanguageChanged = !string.Equals(Settings.Language, edited.Language, StringComparison.OrdinalIgnoreCase);
        Settings.CopyFrom(edited);
        Shell.UsePowerShell = Settings.UsePowerShell;
        Settings.Save();
        AppTheme.Apply(Settings.Theme);
        AppTheme.ApplyIcons(Settings.DuotoneIcons);
        OnPropertyChanged(nameof(IsModernLayout));
        if (isLanguageChanged)
        {
            // Open windows switch at once; text that code built earlier (status lines) follows as it is rebuilt.
            Loc.Apply(Settings.Language);
        }
        LogFontSize = Settings.LogFontSize;
        TrimLog();
        await SyncStartMenuShortcutAsync();

        // Rebuild modules so new paths, ports, service names and user-defined files take effect.
        await ReloadModulesAsync();

        // Another XAMPP folder has other versions, and unticking "Check for new versions" clears the notices.
        _latestComponents = null;
        await CheckForComponentUpdatesAsync(isQuiet: true);

        Write("main", "Configuration saved", LogLevel.Ok);
    }

    /// <summary>Applies a theme right away and saves it, for the header's sun/moon button.</summary>
    /// <param name="theme">One of the <see cref="AppTheme"/> names.</param>
    public void SetTheme(string theme)
    {
        Settings.Theme = AppTheme.Normalize(theme);
        Settings.Save();
        AppTheme.Apply(Settings.Theme);
    }

    /// <summary>Switches the main window's layout right away and saves it.</summary>
    /// <param name="layout">One of the <see cref="AppLayout"/> names.</param>
    public void SetLayout(string layout)
    {
        Settings.Layout = AppLayout.Normalize(layout);
        Settings.Save();
        OnPropertyChanged(nameof(IsModernLayout));
    }

    /// <summary>Switches to another XAMPP installation and saves it as the configured folder.</summary>
    /// <param name="path">The new XAMPP folder; trailing slashes and backslashes are removed before saving.</param>
    /// <returns>A task that completes after the settings are applied and the new folder is logged.</returns>
    public async Task ChangeRootAsync(string path)
    {
        AppSettings edited = Settings.Clone();
        edited.XamppRoot = path.TrimEnd('\\', '/');
        await ApplySettingsAsync(edited);
        Write("main", $"XAMPP Installation Directory: \"{Root}\\\"");
    }

    /// <summary>Re-reads modules and versions from disk, e.g. after PHP or MariaDB was updated.</summary>
    /// <returns>A task that completes once the new rows have their running and service states.</returns>
    public async Task ReloadModulesAsync()
    {
        LoadModules();
        await RefreshAsync(quiet: true);
        foreach (ModuleViewModel module in Modules)
        {
            await module.RefreshServiceStateAsync();
        }
    }

    /// <summary>Finds a module row by its display name.</summary>
    /// <param name="name">The display name, such as Apache or MySQL; compared ignoring case.</param>
    /// <returns>The row, or null when no module has that name.</returns>
    public ModuleViewModel? FindModule(string name) => Find(name);

    private ModuleViewModel? Find(string name) =>
        Modules.FirstOrDefault(module => string.Equals(module.Name, name, StringComparison.OrdinalIgnoreCase));

    // ── ports ────────────────────────────────────────────────

    /// <summary>Like XAMPP's "Check default ports on startup": warns about ports taken by other programs.</summary>
    /// <returns>A task that completes after every installed, stopped module has been checked.</returns>
    private async Task CheckDefaultPortsAsync()
    {
        Debug("main", "Checking default ports");
        List<Listener> listeners = await Task.Run(PortTable.ListAll);
        foreach (ModuleViewModel module in Modules.Where(candidate => candidate.IsInstalled && !candidate.IsRunning))
        {
            ReportBlockedPorts(module, listeners);
        }
    }

    /// <summary>
    /// Set by the main window: shows the port conflict dialog and returns the choice. Null, or a hidden window,
    /// means the start is simply refused as before.
    /// </summary>
    public Func<PortConflictPrompt, Task<PortConflictChoice>>? ResolvePortConflict { get; set; }

    /// <summary>
    /// Opens the Versions tool at a module that is not installed yet; set by the main window. Receives the
    /// module's name.
    /// </summary>
    public Func<string, Task>? InstallModuleRequested { get; set; }

    /// <summary>
    /// Asks whether to stop the running web server so the other one can start; set by the main window. Receives
    /// the running server's name and the one being started, and returns true to swap them.
    /// </summary>
    public Func<string, string, Task<bool>>? ConfirmWebServerSwap { get; set; }

    /// <summary>
    /// Apache and nginx listen on the same ports, so one runs at a time: before one starts, the other is stopped
    /// when the user agrees.
    /// </summary>
    /// <param name="module">The module about to start.</param>
    /// <returns>True when the module may start; false when the other web server keeps running.</returns>
    public async Task<bool> MakeWayForWebServerAsync(ModuleViewModel module)
    {
        string? otherName = module.Name switch
        {
            "Apache" => NginxDriver.Name,
            NginxDriver.Name => "Apache",
            _ => null,
        };
        if (otherName is null || Find(otherName) is not { IsRunning: true } other)
        {
            return true;
        }

        if (ConfirmWebServerSwap is null || !await ConfirmWebServerSwap(other.Name, module.Name))
        {
            Write(module.Driver.Tag,
                $"{module.Name} was not started: {other.Name} is running and uses the same ports.",
                LogLevel.Warn);
            return false;
        }

        if (!await other.StopForMaintenanceAsync())
        {
            Write(module.Driver.Tag, $"{other.Name} didn't stop, so {module.Name} was not started.", LogLevel.Error);
            return false;
        }
        return true;
    }

    /// <summary>
    /// Before starting a module: false (with a log explanation) if another program holds its ports. When the main
    /// window is showing, a dialog offers to end the blocking program, stop IIS, or move the module to free ports;
    /// after that the ports are checked again.
    /// </summary>
    /// <param name="module">The module about to start; ports held by programs inside the XAMPP folder are fine.</param>
    /// <returns>True when no program outside the XAMPP folder holds any of the module's configured ports.</returns>
    public async Task<bool> PortsAreFreeAsync(ModuleViewModel module)
    {
        List<Listener> listeners = await Task.Run(PortTable.ListAll);
        List<PortConflict> conflicts = FindBlockedPorts(module, listeners);
        if (conflicts.Count == 0)
        {
            return true;
        }

        ReportBlockedPorts(module, conflicts);
        if (ResolvePortConflict is null)
        {
            return false;
        }

        bool hasIis = conflicts.Any(conflict => conflict.IsSystem)
            && await WindowsServices.IsRunningAsync(PortConflicts.IisService);
        string? freeLabel = FreePortsLabel(conflicts, hasIis);
        (int? Http, int? Https) moveTo = AlternativePorts(module, listeners);
        string? moveLabel = null;
        if (moveTo.Http is { } http)
        {
            moveLabel = moveTo.Https is { } https
                ? Loc.T("Main.UsePortsAnd", http, https)
                : Loc.T("Main.UsePort", http);
        }

        var prompt = new PortConflictPrompt(module.Name, conflicts, freeLabel, moveLabel);
        PortConflictChoice choice = await ResolvePortConflict(prompt);
        switch (choice)
        {
            case PortConflictChoice.FreePorts:
                await FreePortsAsync(module, conflicts, hasIis);
                break;
            case PortConflictChoice.MovePorts when moveTo.Http is { } newHttp:
                MovePorts(module, newHttp, moveTo.Https);
                break;
            default:
                return false;
        }

        listeners = await Task.Run(PortTable.ListAll);
        conflicts = FindBlockedPorts(module, listeners);
        if (conflicts.Count > 0)
        {
            ReportBlockedPorts(module, conflicts);
            return false;
        }
        Write(module.Driver.Tag, "The ports are free now.", LogLevel.Ok);
        return true;
    }

    /// <summary>The module's configured ports that a program outside the XAMPP folder holds.</summary>
    /// <param name="module">The module whose configured ports are checked.</param>
    /// <param name="listeners">The listening sockets to check against, read once by the caller.</param>
    /// <returns>One entry per blocked port, in the order of the configured ports.</returns>
    private List<PortConflict> FindBlockedPorts(ModuleViewModel module, IReadOnlyList<Listener> listeners)
    {
        var conflicts = new List<PortConflict>();
        foreach (int port in module.Driver.ConfiguredPorts.Distinct())
        {
            if (PortTable.OwnerOf(port, listeners) is not { } pid)
            {
                continue;
            }

            string? ownerPath = ProcessScan.PathOf(pid);
            bool isOwnedByXampp = ownerPath is not null
                && ownerPath.StartsWith(Root, StringComparison.OrdinalIgnoreCase);
            if (isOwnedByXampp)
            {
                continue;
            }

            // PID 4 is the Windows kernel, which has no executable path or process name to show.
            string ownerName = ownerPath
                ?? ProcessScan.NameOf(pid)
                ?? (pid == 4 ? "System" : Loc.T("Main.UnknownProcess"));
            conflicts.Add(new PortConflict(port, pid, ownerName));
        }
        return conflicts;
    }

    /// <summary>Logs, in XAMPP's wording, each configured port that a program outside XAMPP holds.</summary>
    /// <param name="module">The module whose configured ports are checked.</param>
    /// <param name="listeners">The listening sockets to check against, read once by the caller.</param>
    /// <returns>True when at least one port is blocked, after the problem has been logged.</returns>
    private bool ReportBlockedPorts(ModuleViewModel module, IReadOnlyList<Listener> listeners)
    {
        List<PortConflict> conflicts = FindBlockedPorts(module, listeners);
        if (conflicts.Count == 0)
        {
            return false;
        }
        ReportBlockedPorts(module, conflicts);
        return true;
    }

    private void ReportBlockedPorts(ModuleViewModel module, List<PortConflict> conflicts)
    {
        string tag = module.Driver.Tag;
        Write(tag, "Problem detected!", LogLevel.Error);
        foreach (PortConflict conflict in conflicts)
        {
            Write(tag, $"Port {conflict.Port} in use by \"{conflict.OwnerName}\" with PID {conflict.Pid}!", LogLevel.Error);
        }
        Write(tag, $"{module.Name} WILL NOT start without the configured ports free!", LogLevel.Error);
        Write(tag, "You need to uninstall/disable/reconfigure the blocking application", LogLevel.Error);
        Write(tag, $"or reconfigure {module.Name} and the Control Panel to listen on a different port",
            LogLevel.Error);
    }

    /// <summary>The text of the button that frees the ports.</summary>
    /// <param name="conflicts">The blocked ports.</param>
    /// <param name="hasIis">True when the kernel holds a port and IIS is running, so stopping IIS should free it.</param>
    /// <returns>
    /// "Stop IIS", "End chrome.exe", "End the 2 programs"; null when only the kernel holds ports and IIS isn't there.
    /// </returns>
    private static string? FreePortsLabel(List<PortConflict> conflicts, bool hasIis)
    {
        List<PortConflict> processes = conflicts.Where(conflict => !conflict.IsSystem).ToList();
        bool hasSystem = conflicts.Any(conflict => conflict.IsSystem);
        if (hasSystem && !hasIis && processes.Count == 0)
        {
            return null;
        }

        // One whole text per combination, so a translation can order and inflect the words as it needs.
        bool stopsIis = hasSystem && hasIis;
        string[] names = processes.Select(process => process.ShortName).Distinct().ToArray();
        return names.Length switch
        {
            0 => stopsIis ? Loc.T("Main.StopIis") : "",
            1 => stopsIis ? Loc.T("Main.StopIisAndEndProgram", names[0]) : Loc.T("Main.EndProgram", names[0]),
            _ => stopsIis
                ? Loc.T("Main.StopIisAndEndThePrograms", names.Length)
                : Loc.T("Main.EndThePrograms", names.Length),
        };
    }

    /// <summary>Free ports a module could move to.</summary>
    /// <param name="module">The module; only Apache and MySQL can be moved.</param>
    /// <param name="listeners">The listening sockets, read once by the caller.</param>
    /// <returns>
    /// Apache's HTTP and HTTPS ports, or MySQL's port in Http; (null, null) when the module can't move or nothing is
    /// free.
    /// </returns>
    private (int? Http, int? Https) AlternativePorts(ModuleViewModel module, IReadOnlyList<Listener> listeners)
    {
        switch (module.Name)
        {
            case "Apache":
                {
                    int? http = PortConflicts.FirstFree([8080, 8081, 8000, 8888], listeners);
                    int? https = PortConflicts.FirstFree([4433, 8443, 4443], listeners);
                    return http is null || https is null ? (null, null) : (http, https);
                }
            case "MySQL":
                return (PortConflicts.FirstFree([3307, 3308, 3309], listeners), null);
            default:
                return (null, null);
        }
    }

    /// <summary>Stops IIS and ends the processes that hold the module's ports, then waits a moment for the ports.</summary>
    /// <param name="module">The module that is about to start; its tag names the log lines.</param>
    /// <param name="conflicts">The blocked ports and who holds them.</param>
    /// <param name="hasIis">True when IIS is running and the kernel holds a port, so IIS is stopped first.</param>
    /// <returns>A task that completes after the stop and kill attempts and a short wait for the ports.</returns>
    private async Task FreePortsAsync(ModuleViewModel module, List<PortConflict> conflicts, bool hasIis)
    {
        string tag = module.Driver.Tag;
        if (hasIis && conflicts.Any(conflict => conflict.IsSystem))
        {
            Write(tag, "Stopping IIS (World Wide Web Publishing Service)…");
            int exitCode = await WindowsServices.StopAsync(PortConflicts.IisService);
            Write(tag,
                exitCode switch
                {
                    0 => "IIS stopped. It starts again with Windows unless you disable it in Services.",
                    -2 => "Canceled at the admin prompt; IIS keeps running.",
                    _ => $"net stop {PortConflicts.IisService} exited with {exitCode}.",
                },
                exitCode == 0 ? LogLevel.Ok : LogLevel.Warn);
        }

        IEnumerable<PortConflict> processes = conflicts.Where(conflict => !conflict.IsSystem).DistinctBy(conflict => conflict.Pid);
        foreach (PortConflict conflict in processes)
        {
            Write(tag, $"Ending {conflict.OwnerName} (PID {conflict.Pid})…");
            ProcessScan.KillTree(conflict.Pid);
            if (ProcessScan.NameOf(conflict.Pid) is not null)
            {
                // Services and programs of other users need admin rights to end.
                int exitCode = await ElevatedHelper.RunAsync(
                    "taskkill.exe", $"/PID {conflict.Pid} /T /F", Environment.SystemDirectory);
                if (exitCode != 0)
                {
                    Write(tag, $"{conflict.ShortName} couldn't be ended (taskkill exited with {exitCode}).", LogLevel.Warn);
                }
            }
        }
        await Task.Delay(700);
    }

    /// <summary>Rewrites the module's config files and the panel's settings for the new ports.</summary>
    /// <param name="module">Apache or MySQL.</param>
    /// <param name="newHttp">Apache's new HTTP port, or MySQL's new port.</param>
    /// <param name="newHttps">Apache's new HTTPS port; null for MySQL.</param>
    private void MovePorts(ModuleViewModel module, int newHttp, int? newHttps)
    {
        string tag = module.Driver.Tag;
        ServiceSettings services = Settings.Services;
        try
        {
            List<string> changed;
            if (module.Name == "Apache" && newHttps is { } https)
            {
                changed = PortConflicts.MoveApache(Root, services.ApachePort, newHttp, services.ApacheSslPort, https);
                Write(tag, $"Apache now listens on {newHttp} (HTTP) and {https} (HTTPS); open http://localhost:{newHttp}/",
                    LogLevel.Ok);
                services.ApachePort = newHttp;
                services.ApacheSslPort = https;
            }
            else
            {
                changed = PortConflicts.MoveMySql(Root, services.MySqlPort, newHttp);
                Write(tag, $"MySQL now listens on {newHttp}; set that port in your apps and phpMyAdmin's config.inc.php.",
                    LogLevel.Ok);
                services.MySqlPort = newHttp;
            }
            foreach (string file in changed)
            {
                Write(tag, $"Updated \"{file}\"");
            }
            Settings.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A locked or read-only config file: the module stays on its old ports and the log says why.
            Write(tag, "The config files couldn't be changed: " + ex.Message, LogLevel.Error);
        }
    }

    // ── status polling ───────────────────────────────────────

    /// <summary>Detects which modules run and on which ports, and updates their rows.</summary>
    /// <param name="quiet">True updates the rows without logging status changes; false logs each change.</param>
    /// <returns>A task that completes after the rows are updated; at once when a refresh is already running.</returns>
    public async Task RefreshAsync(bool quiet)
    {
        if (_isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        try
        {
            // A copy, because LoadModules may rebuild the collection on the UI thread while detection runs.
            var modules = Modules.ToList();
            List<(ModuleViewModel Module, IReadOnlyList<int> Pids, string Ports)> statuses =
                await Task.Run(() => DetectStatuses(modules));

            foreach ((ModuleViewModel module, IReadOnlyList<int> pids, string ports) in statuses)
            {
                module.Apply(pids, ports, quiet);
            }
        }
        catch (Exception ex)
        {
            // Detection reads the live process list and TCP tables, where anything may fail; the error is logged
            // and the next timer tick tries again, so the panel keeps running.
            Write("main", "Status check failed: " + ex.Message, LogLevel.Error);
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    /// <summary>Detects every module's processes and listening ports; runs on a background thread.</summary>
    /// <param name="modules">The rows to check, in the order the results are returned.</param>
    /// <returns>One entry per module with its PIDs and its ports as display text.</returns>
    private static List<(ModuleViewModel Module, IReadOnlyList<int> Pids, string Ports)> DetectStatuses(
        IReadOnlyList<ModuleViewModel> modules)
    {
        Dictionary<int, SortedSet<int>> listening = PortTable.ListeningByPid();
        return modules
            .Select(module => DetectStatus(module, listening))
            .ToList();
    }

    /// <summary>Detects one module's processes and the ports they listen on.</summary>
    /// <param name="module">The row to check; a module that is not installed gets no PIDs.</param>
    /// <param name="listening">The listening ports per PID, read once for all modules.</param>
    /// <returns>
    /// The module, its PIDs, and its lowest four distinct ports joined with ", " (empty when it listens on none).
    /// </returns>
    private static (ModuleViewModel Module, IReadOnlyList<int> Pids, string Ports) DetectStatus(
        ModuleViewModel module,
        Dictionary<int, SortedSet<int>> listening)
    {
        IReadOnlyList<int> pids = module.IsInstalled ? module.Driver.DetectPids(listening) : Array.Empty<int>();
        IEnumerable<int> ports = pids
            .SelectMany(pid => listening.TryGetValue(pid, out SortedSet<int>? pidPorts)
                ? pidPorts
                : Enumerable.Empty<int>())
            .Distinct()
            .Order()
            .Take(4);
        return (module, pids, string.Join(", ", ports));
    }

    // ── IModuleHost / log ────────────────────────────────────

    string IModuleHost.Root => Root;

    /// <summary>Adds a line to the log pane and, when enabled, to the log file; safe to call from any thread.</summary>
    /// <param name="source">The tag shown in brackets, such as main or a module's tag; it also picks the color.</param>
    /// <param name="message">The text as the user reads it; most mirror the original XAMPP panel's wording.</param>
    /// <param name="level">Picks the color; <see cref="LogLevel.Debug"/> is written even with debug output off.</param>
    public void Write(string source, string message, LogLevel level = LogLevel.Info)
    {
        var entry = new LogEntry(source, MockMachine.Pretty(message), level);

        if (Settings.LogToFile)
        {
            AppendToFile(entry);
        }

        void AddToLog()
        {
            Log.Add(entry);
            TrimLog();
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            AddToLog();
        }
        else
        {
            Dispatcher.UIThread.Post(AddToLog);
        }
    }

    /// <summary>Writes a debug line; only shown when "Show debug information" is on.</summary>
    /// <param name="source">The tag shown in brackets, such as main or a module's tag.</param>
    /// <param name="message">The text as the user reads it.</param>
    public void Debug(string source, string message)
    {
        if (Settings.ShowDebug)
        {
            Write(source, message, LogLevel.Debug);
        }
    }

    /// <summary>Copies the last lines of a module's log file into the log pane, e.g. after a failed start.</summary>
    /// <param name="source">The tag shown in brackets on each copied line.</param>
    /// <param name="path">Full path of the log file; a missing or unreadable file logs a "no entries" warning.</param>
    /// <param name="lines">How many of the file's last non-empty lines to copy, at most.</param>
    public void TailLog(string source, string path, int lines)
    {
        IReadOnlyList<string> tailLines = Shell.Tail(path, lines);
        if (tailLines.Count == 0)
        {
            Write(source, $"  (no entries in {Path.GetFileName(path)})", LogLevel.Warn);
            return;
        }

        foreach (string line in tailLines)
        {
            Write(source, "  › " + line, LogLevel.Error);
        }
    }

    /// <summary>Drops the oldest log entries until at most <see cref="AppSettings.MaxLogLines"/> remain.</summary>
    private void TrimLog()
    {
        while (Log.Count > Settings.MaxLogLines)
        {
            Log.RemoveAt(0);
        }
    }

    /// <summary>Appends one entry, with the date in front, to the log file in the settings folder.</summary>
    /// <param name="entry">The entry as it appears in the log pane.</param>
    private void AppendToFile(LogEntry entry)
    {
        try
        {
            lock (_logFileLock)
            {
                Directory.CreateDirectory(AppSettings.Folder);
                File.AppendAllText(AppSettings.LogFilePath,
                    $"{DateTime.Now:yyyy-MM-dd} {entry}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging to file is best effort: whatever the disk does, the line is still shown in the log pane
            // and only the file misses it.
        }
    }

    // ── side buttons ─────────────────────────────────────────

    /// <summary>Opens a console in the XAMPP folder, set up by xampp_shell.bat when the installation has one.</summary>
    private void OpenShell()
    {
        if (Shell.UsePowerShell)
        {
            // xampp_shell.bat only sets up a command prompt; PowerShell gets the same folders on its PATH.
            Shell.OpenTerminal(Root, Root);
            return;
        }

        string shellBatch = Path.Combine(Root, "xampp_shell.bat");
        string arguments = File.Exists(shellBatch) ? $"/k \"{shellBatch}\"" : $"/k cd /d \"{Root}\"";
        var startInfo = new System.Diagnostics.ProcessStartInfo("cmd.exe", arguments)
        {
            UseShellExecute = true,
            WorkingDirectory = Directory.Exists(Root) ? Root : Environment.CurrentDirectory,
        };

        // The console runs on its own; the panel has no use for the process handle.
        System.Diagnostics.Process.Start(startInfo)?.Dispose();
    }

    /// <summary>The modules the panel itself started or that run as plain processes, not as Windows services.</summary>
    /// <returns>Running modules that <see cref="StopAllAsync"/> would stop, in panel order.</returns>
    public List<ModuleViewModel> RunningModules() =>
        Modules.Where(module => module.IsRunning && !module.IsServiceInstalled).ToList();

    /// <summary>Stops every running module that isn't a Windows service, in panel order (Apache first).</summary>
    /// <returns>A task that completes when every stop attempt has finished.</returns>
    public async Task StopAllAsync()
    {
        foreach (ModuleViewModel module in RunningModules())
        {
            try
            {
                await module.StopForMaintenanceAsync();
            }
            catch (Exception ex)
            {
                // Called from buttons and the tray menu, where nothing may escape; the other modules still stop.
                Write(module.Driver.Tag, $"Couldn't stop {module.Name}: {ex.Message}", LogLevel.Error);
            }
        }
    }

    /// <summary>Stops the status polling and stops following language changes.</summary>
    public void Dispose()
    {
        Loc.Changed -= OnLanguageChanged;
        _pollTimer.Stop();
        _updateTimer.Stop();
    }
}
