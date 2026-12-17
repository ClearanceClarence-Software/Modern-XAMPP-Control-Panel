using System.Collections.ObjectModel;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.Updates;

namespace XamppControl.ViewModels;

/// <summary>
/// State of the PHP and MariaDB updates dialog: installed versions, the official feeds, and the running update.
/// </summary>
public sealed class UpdatesViewModel : ObservableObject
{
    private const string LogSource = "update";

    private readonly MainViewModel _main;
    private readonly Dictionary<string, string> _sizes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _sizesAsked = new(StringComparer.OrdinalIgnoreCase);

    private string _phpInstalled = "";
    private string _mariaInstalled = "";
    private PhpBranch? _selectedPhp;
    private MariaDbMajor? _selectedMajor;
    private MariaDbRelease? _mariaLatest;
    private MariaDbRelease? _mariaActiveLatest;
    private bool _hasLastRunSucceeded;
    private string? _mariaSeriesAsked;
    private string _phpAvailable = Loc.T("Updates.Checking");
    private string _mariaAvailable = Loc.T("Updates.Checking");
    private bool _isBusy;
    private string _status = "";
    private bool _showProgress;
    private bool _progressIndeterminate = true;
    private double _progress;
    private bool _makeSqlDump = true;
    private Func<Task>? _rollback;
    private string _rollbackLabel = "";
    private string? _pendingRemove;
    private bool _importedLegacy;
    private string _fileZillaInstalled = "";
    private string _fileZillaAvailable = Loc.T("Updates.Checking");
    private string? _fileZillaLatest;
    private string _mailpitInstalled = "";
    private string _mailpitAvailable = Loc.T("Updates.Checking");
    private string _mailpitAction = Loc.T("Updates.Install");
    private MailpitRelease? _mailpitLatest;
    private bool _isMailpitInstalled;
    private string _nginxInstalled = "";
    private string _nginxAvailable = Loc.T("Updates.Checking");
    private string _nginxAction = Loc.T("Updates.Install");
    private NginxRelease? _nginxLatest;
    private string? _nginxVersion;
    private string _phpMyAdminInstalled = "";
    private string _phpMyAdminAvailable = Loc.T("Updates.Checking");
    private string _phpMyAdminAction = Loc.T("Updates.Install");
    private PhpMyAdminRelease? _phpMyAdminLatest;
    private string? _phpMyAdminVersion;

    // The installed versions as numbers only; the *Installed properties are display text and may be translated.
    private string? _phpVersion;
    private string? _mariaVersion;
    private string? _mailpitVersion;

    /// <summary>
    /// Creates the dialog's state and reads the installed versions; the feeds load in <see cref="CheckAsync"/>.
    /// </summary>
    /// <param name="main">The main window's view model; supplies the XAMPP folder, the modules and the log.</param>
    /// <summary>The panel this window belongs to; the Extras window opened from here needs it.</summary>
    public MainViewModel Main => _main;

    public UpdatesViewModel(MainViewModel main)
    {
        _main = main;
        RefreshInstalled();
    }

    /// <summary>Every recognizable PHP build, the active one first, then parked builds newest first.</summary>
    public ObservableCollection<InstalledVersion> PhpVersions { get; } = [];

    /// <summary>Every recognizable MariaDB build, the active one first, then parked builds newest first.</summary>
    public ObservableCollection<InstalledVersion> MariaVersions { get; } = [];

    private string _phpSummary = "";
    private string _mariaSummary = "";

    /// <summary>PHP in one line, for the section's heading.</summary>
    public string PhpSummary
    {
        get => _phpSummary;
        private set => SetField(ref _phpSummary, value);
    }

    /// <summary>MariaDB in one line, for the section's heading.</summary>
    public string MariaSummary
    {
        get => _mariaSummary;
        private set => SetField(ref _mariaSummary, value);
    }

    /// <summary>PHP branches from windows.php.net, newest branch first; empty until the feed has loaded.</summary>
    public ObservableCollection<PhpBranch> PhpBranches { get; } = [];

    /// <summary>Stable MariaDB release series from downloads.mariadb.org; empty until the feed has loaded.</summary>
    public ObservableCollection<MariaDbMajor> MariaMajors { get; } = [];

    /// <summary>The active PHP as "PHP 8.4.10", or "Not found" when php\php.exe is missing.</summary>
    public string PhpInstalled
    {
        get => _phpInstalled;
        private set => SetField(ref _phpInstalled, value);
    }

    /// <summary>The active MariaDB as "MariaDB 11.4.5", or "Not found" when mysql\bin has no server.</summary>
    public string MariaInstalled
    {
        get => _mariaInstalled;
        private set => SetField(ref _mariaInstalled, value);
    }

    /// <summary>The installed FileZilla Server, such as "FileZilla Server 0.9.41 (bundled with XAMPP)".</summary>
    public string FileZillaInstalled
    {
        get => _fileZillaInstalled;
        private set => SetField(ref _fileZillaInstalled, value);
    }

    /// <summary>One line comparing the newest FileZilla Server with the installed one, or why it can't.</summary>
    public string FileZillaAvailable
    {
        get => _fileZillaAvailable;
        private set => SetField(ref _fileZillaAvailable, value);
    }

    /// <summary>The installed Mailpit, such as "Mailpit 1.29.5" or "Not installed".</summary>
    public string MailpitInstalled
    {
        get => _mailpitInstalled;
        private set => SetField(ref _mailpitInstalled, value);
    }

    /// <summary>One line comparing the newest Mailpit with the installed one, or why it can't.</summary>
    public string MailpitAvailable
    {
        get => _mailpitAvailable;
        private set => SetField(ref _mailpitAvailable, value);
    }

    /// <summary>The Mailpit button's text: "Install", "Update" or "Reinstall".</summary>
    public string MailpitAction
    {
        get => _mailpitAction;
        private set => SetField(ref _mailpitAction, value);
    }

    /// <summary>True once GitHub has answered, so the Mailpit button can install.</summary>
    public bool CanInstallMailpit => IsIdle && _mailpitLatest is not null;

    /// <summary>The installed nginx, such as "nginx 1.28.0" or "Not installed".</summary>
    public string NginxInstalled
    {
        get => _nginxInstalled;
        private set => SetField(ref _nginxInstalled, value);
    }

    /// <summary>One line comparing the newest stable nginx with the installed one, or why it can't.</summary>
    public string NginxAvailable
    {
        get => _nginxAvailable;
        private set => SetField(ref _nginxAvailable, value);
    }

    /// <summary>The nginx button's text: "Install", "Update" or "Reinstall".</summary>
    public string NginxAction
    {
        get => _nginxAction;
        private set => SetField(ref _nginxAction, value);
    }

    /// <summary>True once nginx.org has answered, so the nginx button can install.</summary>
    public bool CanInstallNginx => IsIdle && _nginxLatest is not null;

    /// <summary>The installed phpMyAdmin, such as "phpMyAdmin 5.2.1" or "Not installed".</summary>
    public string PhpMyAdminInstalled
    {
        get => _phpMyAdminInstalled;
        private set => SetField(ref _phpMyAdminInstalled, value);
    }

    /// <summary>One line comparing the newest phpMyAdmin with the installed one, or why it can't.</summary>
    public string PhpMyAdminAvailable
    {
        get => _phpMyAdminAvailable;
        private set => SetField(ref _phpMyAdminAvailable, value);
    }

    /// <summary>The phpMyAdmin button's text: "Install", "Update to …" or "Reinstall".</summary>
    public string PhpMyAdminAction
    {
        get => _phpMyAdminAction;
        private set => SetField(ref _phpMyAdminAction, value);
    }

    /// <summary>True once phpmyadmin.net has answered, so the phpMyAdmin button can install.</summary>
    public bool CanInstallPhpMyAdmin => IsIdle && _phpMyAdminLatest is not null;

    /// <summary>
    /// One line comparing the selected branch's newest build with the active PHP, or the feed's error.
    /// </summary>
    public string PhpAvailable
    {
        get => _phpAvailable;
        private set => SetField(ref _phpAvailable, value);
    }

    /// <summary>
    /// One line comparing the selected series' newest release with the active MariaDB, or the feed's error.
    /// </summary>
    public string MariaAvailable
    {
        get => _mariaAvailable;
        private set => SetField(ref _mariaAvailable, value);
    }

    /// <summary>The PHP branch to download; null until the feed has loaded or when it has no builds.</summary>
    public PhpBranch? SelectedPhp
    {
        get => _selectedPhp;
        set
        {
            if (SetField(ref _selectedPhp, value))
            {
                UpdatePhpAvailable();
            }
        }
    }

    /// <summary>
    /// The MariaDB series to download; changing it loads that series' newest release in the background.
    /// </summary>
    public MariaDbMajor? SelectedMajor
    {
        get => _selectedMajor;
        set
        {
            if (SetField(ref _selectedMajor, value))
            {
                _ = LoadMariaLatestAsync();
            }
        }
    }

    /// <summary>True makes a MariaDB update write an SQL dump of all databases before it changes anything.</summary>
    public bool MakeSqlDump
    {
        get => _makeSqlDump;
        set => SetField(ref _makeSqlDump, value);
    }

    /// <summary>True while an update, switch or rollback runs; the window refuses to close meanwhile.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(CanInstallMailpit));
                OnPropertyChanged(nameof(CanInstallNginx));
                OnPropertyChanged(nameof(CanInstallPhpMyAdmin));
            }
        }
    }

    /// <summary>The opposite of <see cref="IsBusy"/>, for enabling controls in XAML.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>The dialog's status line: the current step, the last result, or a remove confirmation.</summary>
    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    /// <summary>True while work runs, which shows the progress bar.</summary>
    public bool ShowProgress
    {
        get => _showProgress;
        private set => SetField(ref _showProgress, value);
    }

    /// <summary>True when the current step has no percentage, which shows the bar as a sweep.</summary>
    public bool ProgressIndeterminate
    {
        get => _progressIndeterminate;
        private set => SetField(ref _progressIndeterminate, value);
    }

    /// <summary>Progress of the current step in percent, 0..100; ignored while the bar is indeterminate.</summary>
    public double Progress
    {
        get => _progress;
        private set => SetField(ref _progress, value);
    }

    /// <summary>True when the last update left a rollback to offer.</summary>
    public bool CanRollback => _rollback is not null;

    /// <summary>
    /// The rollback button's text, e.g. "Switch back to PHP 8.3.14"; empty when there is no rollback.
    /// </summary>
    public string RollbackLabel
    {
        get => _rollbackLabel;
        private set => SetField(ref _rollbackLabel, value);
    }

    // ── installed versions ───────────────────────────────────

    /// <summary>
    /// Re-reads the installed and stored versions and refreshes the comparison lines; the first call also moves
    /// backups made by earlier panel versions into the version store.
    /// </summary>
    private void RefreshInstalled()
    {
        string root = _main.Root;

        if (!_importedLegacy)
        {
            _importedLegacy = true;
            List<string> moved = VersionStore.ImportLegacyBackups(root);
            if (moved.Count > 0)
            {
                _main.Write(LogSource, "Added earlier backups as installed versions: " + string.Join(", ", moved));
            }
        }

        Fill(PhpVersions, VersionStore.List(root, Component.Php));
        Fill(MariaVersions, VersionStore.List(root, Component.MariaDb));
        PhpSummary = Summarize(PhpVersions);
        MariaSummary = Summarize(MariaVersions);
        string? phpVersion = XamppPaths.FileVersion(Path.Combine(root, "php", "php.exe"));
        _phpVersion = phpVersion;
        PhpInstalled = phpVersion is null ? Loc.T("Updates.NotFound") : $"PHP {phpVersion}";

        string? server = FileTools.FirstExisting(Path.Combine(root, "mysql", "bin"), "mariadbd.exe", "mysqld.exe");
        string? mariaVersion = XamppPaths.FileVersion(server);
        _mariaVersion = mariaVersion;
        MariaInstalled = mariaVersion is null ? Loc.T("Updates.NotFound") : $"MariaDB {mariaVersion}";

        FileZillaInstalled = DescribeInstalledFileZilla(root);
        string? mailpitVersion = MailpitUpdater.InstalledVersion(root);
        _isMailpitInstalled = mailpitVersion is not null;
        _mailpitVersion = mailpitVersion == "?" ? null : mailpitVersion;
        MailpitInstalled = mailpitVersion switch
        {
            null => Loc.T("Updates.NotInstalled"),
            "?" => Loc.T("Updates.MailpitVersionUnknown"),
            _ => $"Mailpit {mailpitVersion}",
        };

        string? nginxVersion = NginxUpdater.InstalledVersion(root);
        _nginxVersion = nginxVersion;
        NginxInstalled = nginxVersion switch
        {
            null => Loc.T("Updates.NotInstalled"),
            "?" => Loc.T("Updates.NginxVersionUnknown"),
            _ => $"nginx {nginxVersion}",
        };

        string? phpMyAdminVersion = PhpMyAdminUpdater.InstalledVersion(root);
        _phpMyAdminVersion = phpMyAdminVersion;
        PhpMyAdminInstalled = phpMyAdminVersion switch
        {
            null => Loc.T("Updates.NotInstalled"),
            "?" => Loc.T("Updates.PhpMyAdminVersionUnknown"),
            _ => $"phpMyAdmin {phpMyAdminVersion}",
        };

        UpdatePhpAvailable();
        UpdateMariaAvailable();
        UpdateFileZillaAvailable();
        UpdateMailpitAvailable();
        UpdateNginxAvailable();
        UpdatePhpMyAdminAvailable();
        MarkActiveUpdates();

        // After a switch to another series the row needs that series' newest release; a no-op when it is known.
        _ = LoadMariaActiveLatestAsync();
        _ = LoadSizesAsync();
    }

    /// <summary>The newest build of the active PHP's own branch, from the loaded feed; null when not listed.</summary>
    private PhpBranch? ActivePhpBranch =>
        PhpBranches.FirstOrDefault(
            branch => !branch.IsOld && branch.Branch == VersionUtil.MajorMinor(_phpVersion ?? ""));

    /// <summary>
    /// Puts "Update to x.y.z" on the active PHP and MariaDB rows when their own branch or series has a newer
    /// build, and takes it off when they are current.
    /// </summary>
    private void MarkActiveUpdates()
    {
        Mark(PhpVersions, _phpVersion, ActivePhpBranch?.Version);
        Mark(MariaVersions, _mariaVersion, _mariaActiveLatest?.Version);
        PhpSummary = Summarize(PhpVersions);
        MariaSummary = Summarize(MariaVersions);

        void Mark(ObservableCollection<InstalledVersion> rows, string? installed, string? latest)
        {
            // Only a newer build of the same branch counts: 8.5.13 for 8.5.12, never 8.6.0.
            // And only when that build isn't already installed and parked; then "Switch to" is the way.
            List<string> versions = rows.Select(row => row.Version).ToList();
            bool isNew = latest is not null && VersionUtil.IsPatchOf(latest, installed) && !versions.Contains(latest);
            string? updateTo = isNew ? latest : null;
            for (int index = 0; index < rows.Count; index++)
            {
                InstalledVersion row = rows[index];

                // A parked build with a newer build of its own branch installed is a leftover of an update.
                string? replacedBy = row.IsActive
                    ? null
                    : versions.Where(other => VersionUtil.IsPatchOf(other, row.Version))
                        .OrderByDescending(VersionUtil.Parse)
                        .FirstOrDefault();
                InstalledVersion marked = row with
                {
                    UpdateTo = row.IsActive ? updateTo : null,
                    ReplacedBy = replacedBy,
                    SizeText = _sizes.GetValueOrDefault(row.Path, ""),
                };
                if (marked != row)
                {
                    rows[index] = marked;
                }
            }
        }
    }

    /// <summary>
    /// Measures the parked builds' folders in the background and puts the sizes on their rows, so it shows what
    /// removing an old build frees. Each folder is measured once per window.
    /// </summary>
    private async Task LoadSizesAsync()
    {
        List<string> folders = PhpVersions.Concat(MariaVersions)
            .Where(row => !row.IsActive && !_sizes.ContainsKey(row.Path) && _sizesAsked.Add(row.Path))
            .Select(row => row.Path)
            .ToList();
        try
        {
            foreach (string folder in folders)
            {
                long bytes = MockMachine.IsActive
                    ? MockMachine.PretendSize(folder)
                    : await Task.Run(() => FileTools.FolderSize(folder));
                _sizes[folder] = FileTools.FormatSize(bytes);
            }
        }
        catch (Exception ex)
        {
            // Runs fire-and-forget, so nothing may escape; a folder removed meanwhile just shows no size.
            _main.Debug(LogSource, "Couldn't measure a version folder: " + ex.Message);
        }

        if (folders.Count > 0)
        {
            MarkActiveUpdates();
        }
    }

    /// <summary>Loads the newest release of the active MariaDB's own series, for its row's update button.</summary>
    private async Task LoadMariaActiveLatestAsync()
    {
        string series = VersionUtil.MajorMinor(_mariaVersion ?? "");
        if (_mariaVersion is null || _mariaSeriesAsked == series)
        {
            return;
        }

        // Asked once per series and window, whether it answers or not.
        _mariaSeriesAsked = series;
        try
        {
            _mariaActiveLatest = await ReleaseFeeds.GetMariaDbLatestAsync(series);
            MarkActiveUpdates();
        }
        catch (Exception ex)
        {
            // Runs fire-and-forget, so nothing may escape; a series the feed no longer lists (an old XAMPP's
            // 10.4) or no network simply means the row gets no update button.
            _main.Debug(LogSource, $"No newer MariaDB {series} found: {ex.Message}");
        }
    }

    /// <summary>
    /// The active row's update button: installs the newest build of the branch or series that is active, whatever
    /// the "Install another version" list is set to.
    /// </summary>
    /// <param name="component">PHP or MariaDB.</param>
    /// <returns>The build the update replaced, as <see cref="InstallAndFindSupersededAsync"/> gives it.</returns>
    public Task<InstalledVersion?> UpdateActiveAsync(Component component)
    {
        if (component == Component.Php)
        {
            // Without the active branch in the feed there is nothing to update to; never fall back on the list.
            if (ActivePhpBranch is not { } branch)
            {
                return Task.FromResult<InstalledVersion?>(null);
            }
            SelectedPhp = branch;
            return InstallAndFindSupersededAsync(component, InstallPhpLatestAsync);
        }

        return InstallAndFindSupersededAsync(
            component,
            () => _mariaActiveLatest is { } release ? InstallMariaAsync(release) : Task.CompletedTask);
    }

    /// <summary>
    /// Runs an install and tells which build it superseded: the one that was active before, when the new active
    /// build is a newer one of the same branch or series (8.5.12 after an update to 8.5.13). The window then asks
    /// whether to remove it.
    /// </summary>
    /// <param name="component">PHP or MariaDB.</param>
    /// <param name="install">The install to run.</param>
    /// <returns>
    /// The superseded build, now parked; null when the install failed, changed nothing, or moved to another
    /// branch (then the old branch is a version of its own, not a leftover).
    /// </returns>
    public async Task<InstalledVersion?> InstallAndFindSupersededAsync(Component component, Func<Task> install)
    {
        ObservableCollection<InstalledVersion> rows = component == Component.Php ? PhpVersions : MariaVersions;
        string? before = rows.FirstOrDefault(row => row.IsActive)?.Version;

        // A copy of the same version may already be parked; the superseded build is the one parked by this run.
        HashSet<string> parkedBefore = rows.Where(row => !row.IsActive).Select(row => row.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _hasLastRunSucceeded = false;
        await install();

        string? after = rows.FirstOrDefault(row => row.IsActive)?.Version;
        InstalledVersion? parked = before is not null && VersionUtil.IsPatchOf(after, before)
            ? rows.FirstOrDefault(row => !row.IsActive && row.Version == before && !parkedBefore.Contains(row.Path))
            : null;
        if (parked is not null && !_hasLastRunSucceeded)
        {
            // The new build is active but something went wrong after the swap (Apache didn't start): no question
            // then, and the log says where the old build is, which the install left unsaid for the question.
            _main.Write(LogSource, $"{parked.Title} stays installed in \"{parked.Path}\"; you can switch back any time.");
            return null;
        }
        return parked;
    }

    /// <summary>Says that the superseded build was kept, after the window's question was answered with Keep.</summary>
    /// <param name="version">The parked build from <see cref="InstallAndFindSupersededAsync"/>.</param>
    public void KeepSuperseded(InstalledVersion version)
    {
        // The install's own message left this open until the question was answered.
        Status = Loc.T("Updates.StaysInstalled", version.Title);
        _main.Write(LogSource, $"{version.Title} stays installed in \"{version.Path}\"; you can switch back any time.");
    }

    /// <summary>
    /// Removes the build an update superseded, after the window's question was answered with Remove. The
    /// "switch back" button goes with it, since there is nothing left to switch back to.
    /// </summary>
    /// <param name="version">The parked build from <see cref="InstallAndFindSupersededAsync"/>.</param>
    public void RemoveSuperseded(InstalledVersion version)
    {
        if (IsBusy || version.IsActive)
        {
            return;
        }

        RemoveNow(version);
    }

    /// <summary>Sets <see cref="PhpMyAdminAvailable"/> and the button text from the release phpmyadmin.net reported.</summary>
    private void UpdatePhpMyAdminAvailable()
    {
        if (_phpMyAdminLatest is not { } latest)
        {
            return;
        }

        // One without its release mark counts as not current, so the button offers the update.
        bool isInstalled = _phpMyAdminVersion is not null;
        bool isCurrent = isInstalled
            && _phpMyAdminVersion != "?"
            && VersionUtil.Parse(_phpMyAdminVersion) >= VersionUtil.Parse(latest.Version);
        PhpMyAdminAvailable = isCurrent
            ? Loc.T("Updates.PhpMyAdminNewestYouHaveIt", latest.Version)
            : Loc.T("Updates.PhpMyAdminIsAvailable", latest.Version);
        if (!isInstalled)
        {
            PhpMyAdminAction = Loc.T("Updates.Install");
        }
        else
        {
            PhpMyAdminAction = isCurrent ? Loc.T("Updates.Reinstall") : Loc.T("Updates.UpdateTo", latest.Version);
        }
        OnPropertyChanged(nameof(CanInstallPhpMyAdmin));
    }

    /// <summary>Sets <see cref="NginxAvailable"/> and the button text from the release nginx.org reported.</summary>
    private void UpdateNginxAvailable()
    {
        if (_nginxLatest is not { } latest)
        {
            return;
        }

        // An install without a version note counts as not current, so the button offers the update.
        bool isInstalled = _nginxVersion is not null;
        bool isCurrent = isInstalled
            && _nginxVersion != "?"
            && VersionUtil.Parse(_nginxVersion) >= VersionUtil.Parse(latest.Version);
        NginxAvailable = isCurrent
            ? Loc.T("Updates.NginxNewestYouHaveIt", latest.Version)
            : Loc.T("Updates.NginxIsAvailable", latest.Version);
        if (!isInstalled)
        {
            NginxAction = Loc.T("Updates.Install");
        }
        else
        {
            NginxAction = isCurrent ? Loc.T("Updates.Reinstall") : Loc.T("Updates.UpdateTo", latest.Version);
        }
        OnPropertyChanged(nameof(CanInstallNginx));
    }

    /// <summary>Sets <see cref="MailpitAvailable"/> and the button text from the release GitHub reported.</summary>
    private void UpdateMailpitAvailable()
    {
        if (_mailpitLatest is not { } latest)
        {
            return;
        }

        // An exe without a version resource parses as 0.0 and counts as not current, so the button offers the update.
        Version installed = VersionUtil.Parse(_mailpitVersion);
        bool isInstalled = _isMailpitInstalled;
        bool isCurrent = isInstalled && installed >= VersionUtil.Parse(latest.Version);
        MailpitAvailable = isCurrent
            ? Loc.T("Updates.MailpitNewestYouHaveIt", latest.Version)
            : Loc.T("Updates.MailpitIsAvailable", latest.Version);
        if (!isInstalled)
        {
            MailpitAction = Loc.T("Updates.Install");
        }
        else
        {
            MailpitAction = isCurrent ? Loc.T("Updates.Reinstall") : Loc.T("Updates.UpdateTo", latest.Version);
        }
        OnPropertyChanged(nameof(CanInstallMailpit));
    }

    /// <summary>Names the FileZilla Server the FileZilla row controls.</summary>
    /// <param name="root">The XAMPP folder, where the bundled 0.9.41 lives.</param>
    /// <returns>The server and version, or "Not installed".</returns>
    private static string DescribeInstalledFileZilla(string root)
    {
        if (FileZillaServer.FindInstallFolder() is { } installFolder)
        {
            return Loc.T("Updates.FileZillaWindowsService", FileZillaServer.VersionOf(installFolder) ?? "1.x");
        }

        string legacyExe = Path.Combine(root, "FileZillaFTP", "FileZillaServer.exe");
        if (XamppPaths.FileVersion(legacyExe) is { } legacyVersion)
        {
            return Loc.T("Updates.FileZillaBundledFrom2012", legacyVersion);
        }
        return File.Exists(legacyExe) ? Loc.T("Updates.FileZillaBundled") : Loc.T("Updates.NotInstalled");
    }

    /// <summary>Sets <see cref="FileZillaAvailable"/> from the version the website states.</summary>
    private void UpdateFileZillaAvailable()
    {
        if (_fileZillaLatest is not { } latest)
        {
            return;
        }

        bool isCurrent = FileZillaServer.FindInstallFolder() is { } installFolder
            && VersionUtil.Parse(FileZillaServer.VersionOf(installFolder)) >= VersionUtil.Parse(latest);
        FileZillaAvailable = isCurrent
            ? Loc.T("Updates.OnNewestVersion", latest)
            : Loc.T("Updates.FileZillaIsAvailable", latest);
    }

    /// <summary>
    /// Sets <see cref="PhpAvailable"/> from the selected branch; leaves it as is when none is selected.
    /// </summary>
    private void UpdatePhpAvailable()
    {
        if (SelectedPhp is not { } branch)
        {
            return;
        }

        if (branch.IsOld)
        {
            PhpAvailable = Loc.T("Updates.PhpOldNote", branch.Branch);
            return;
        }

        Version installed = VersionUtil.Parse(_phpVersion);
        Version latest = VersionUtil.Parse(branch.Version);
        if (installed == latest)
        {
            PhpAvailable = Loc.T("Updates.OnNewestBuildOfBranch");
        }
        else if (installed > latest)
        {
            PhpAvailable = Loc.T("Updates.PhpOlderThanInstalled", branch.Version);
        }
        else
        {
            PhpAvailable = Loc.T("Updates.PhpIsAvailable", branch.Version);
        }
    }

    /// <summary>
    /// Sets <see cref="MariaAvailable"/> from the loaded release; leaves it as is while none is loaded.
    /// </summary>
    private void UpdateMariaAvailable()
    {
        if (_mariaLatest is not { } release)
        {
            return;
        }

        Version installed = VersionUtil.Parse(_mariaVersion);
        Version latest = VersionUtil.Parse(release.Version);
        if (installed == latest)
        {
            MariaAvailable = Loc.T("Updates.OnNewestReleaseOfSeries");
        }
        else if (installed > latest)
        {
            MariaAvailable = Loc.T("Updates.MariaOlderThanInstalled", release.Version);
        }
        else
        {
            MariaAvailable = Loc.T("Updates.MariaIsAvailable", release.Version);
        }
    }

    /// <summary>One line for a section's heading: the active version, how many more, and a waiting update.</summary>
    /// <param name="rows">The section's installed versions.</param>
    /// <returns>Such as "8.5.13 active · 2 more installed · update available"; "Not found" without any.</returns>
    internal static string Summarize(IReadOnlyCollection<InstalledVersion> rows)
    {
        if (rows.Count == 0)
        {
            return Loc.T("Updates.NotFound");
        }

        var parts = new List<string>();
        if (rows.FirstOrDefault(row => row.IsActive) is { } active)
        {
            parts.Add(Loc.T("Updates.SummaryActive", active.Version));
        }
        int parked = rows.Count(row => !row.IsActive);
        if (parked > 0)
        {
            parts.Add(Loc.T(parts.Count > 0 ? "Updates.SummaryMore" : "Updates.SummaryInstalled", parked));
        }
        if (rows.Any(row => row.HasUpdate))
        {
            parts.Add(Loc.T("Updates.SummaryUpdate"));
        }
        return string.Join("  ·  ", parts);
    }

    /// <summary>Whether the user left a section of the Versions tool folded.</summary>
    /// <param name="section">"php", "mariadb", "filezilla", "nginx" or "mailpit".</param>
    /// <returns>True when it is folded.</returns>
    public bool IsFolded(string section) => _main.Settings.FoldedVersions.Contains(section);

    /// <summary>Remembers a section as folded or open.</summary>
    /// <param name="section">The section's name.</param>
    /// <param name="isFolded">True when only its heading shows.</param>
    public void SetFolded(string section, bool isFolded)
    {
        List<string> folded = _main.Settings.FoldedVersions;
        folded.Remove(section);
        if (isFolded)
        {
            folded.Add(section);
        }
        _main.Settings.Save();
    }

    private static void Fill(ObservableCollection<InstalledVersion> target, List<InstalledVersion> versions)
    {
        target.Clear();
        foreach (InstalledVersion version in versions)
        {
            target.Add(version);
        }
    }

    // ── installed versions: switch, remove, add ──────────────

    /// <summary>
    /// Makes a stored version the active one; a running server is stopped for the swap and restarted.
    /// </summary>
    /// <param name="version">
    /// A stored, inactive version from <see cref="PhpVersions"/> or <see cref="MariaVersions"/>.
    /// </param>
    /// <returns>
    /// A task that completes when the switch has finished or failed; the outcome is in <see cref="Status"/>.
    /// </returns>
    public Task SwitchAsync(InstalledVersion version) =>
        RunAsync(ctx => VersionSwitcher.SwitchAsync(ctx, version));

    /// <summary>
    /// First click asks for confirmation in the status line; a second click on the same version deletes it.
    /// </summary>
    /// <param name="version">A stored version; the active one and calls while busy are ignored.</param>
    public void Remove(InstalledVersion version)
    {
        if (IsBusy || version.IsActive)
        {
            return;
        }

        if (_pendingRemove != version.Path)
        {
            _pendingRemove = version.Path;
            Status = version.Component == Component.MariaDb
                ? Loc.T("Updates.ClickRemoveAgainMaria", version.Title, version.Detail)
                : Loc.T("Updates.ClickRemoveAgain", version.Title, version.Detail);
            return;
        }

        _pendingRemove = null;
        RemoveNow(version);
    }

    /// <summary>Deletes a parked build and reports the outcome in the status line and the log.</summary>
    /// <param name="version">The build to delete; for MariaDB its databases go with it.</param>
    private void RemoveNow(InstalledVersion version)
    {
        // A "switch back" offered by the last install may point at this very build; it goes with it.
        SetRollback(null, "");
        try
        {
            VersionStore.Remove(version);
            Status = Loc.T("Updates.WasRemoved", version.Title);
            _main.Write(LogSource, $"Removed {version.Title} ({version.Path}).", LogLevel.Ok);
        }
        catch (Exception ex)
        {
            // Runs straight from a button click, so any failure (a locked file, a folder that vanished, a refusal
            // to remove the active version) must end up in the status line rather than crash the app.
            Status = Loc.T("Updates.CouldntRemove", version.Title, ex.Message);
            _main.Write(LogSource, Status, LogLevel.Error);
        }

        RefreshInstalled();
    }

    /// <summary>Moves an existing install (e.g. C:\xampp\mysql_old) into the version store.</summary>
    /// <param name="component">
    /// Which kind of install the folder holds; decides which server executable proves it.
    /// </param>
    /// <param name="folder">Full path of the install's top folder; it is moved, not copied.</param>
    public void Import(Component component, string folder)
    {
        if (IsBusy)
        {
            return;
        }

        try
        {
            string version = VersionStore.Import(_main.Root, component, folder);
            string name = component == Component.Php ? "PHP" : "MariaDB";
            Status = Loc.T("Updates.AddedUseSwitch", name, version);
            _main.Write(LogSource, $"Added {name} {version} from \"{folder}\".", LogLevel.Ok);
        }
        catch (Exception ex)
        {
            // Runs straight from a button click, so any failure (not an install, already in the store, a locked
            // folder) must end up in the status line rather than crash the app.
            Status = Loc.T("Updates.CouldntAddFolder", ex.Message);
        }

        RefreshInstalled();
    }

    // ── checking feeds ───────────────────────────────────────

    /// <summary>Re-reads the installed versions and loads the PHP and MariaDB feeds in parallel.</summary>
    /// <returns>
    /// A task that completes when both feeds have loaded or failed; failures show in the comparison lines.
    /// </returns>
    public async Task CheckAsync()
    {
        RefreshInstalled();
        PhpAvailable = Loc.T("Updates.Checking");
        MariaAvailable = Loc.T("Updates.Checking");
        FileZillaAvailable = Loc.T("Updates.Checking");
        MailpitAvailable = Loc.T("Updates.Checking");
        NginxAvailable = Loc.T("Updates.Checking");
        PhpMyAdminAvailable = Loc.T("Updates.Checking");
        await Task.WhenAll(
            LoadPhpAsync(),
            LoadMariaMajorsAsync(),
            LoadFileZillaLatestAsync(),
            LoadMailpitLatestAsync(),
            LoadNginxLatestAsync(),
            LoadPhpMyAdminLatestAsync());
    }

    /// <summary>Reads the newest phpMyAdmin from phpmyadmin.net.</summary>
    private async Task LoadPhpMyAdminLatestAsync()
    {
        try
        {
            _phpMyAdminLatest = await PhpMyAdminUpdater.GetLatestAsync();
            UpdatePhpMyAdminAvailable();
        }
        catch (Exception ex)
        {
            // An update check: whatever goes wrong with the network or the answer is shown in the line and the
            // dialog stays usable.
            PhpMyAdminAvailable = Loc.T("Updates.CouldntReachPhpMyAdmin", ex.Message);
        }
    }

    /// <summary>Reads the newest stable nginx from nginx.org.</summary>
    private async Task LoadNginxLatestAsync()
    {
        try
        {
            _nginxLatest = await NginxUpdater.GetLatestAsync();
            UpdateNginxAvailable();
        }
        catch (Exception ex)
        {
            // An update check: whatever goes wrong with the network or the page is shown in the line and the
            // dialog stays usable.
            NginxAvailable = Loc.T("Updates.CouldntReachNginx", ex.Message);
        }
    }

    /// <summary>Reads the newest Mailpit release from GitHub.</summary>
    private async Task LoadMailpitLatestAsync()
    {
        try
        {
            // An install without a version note (made by hand or by an earlier panel) is asked once and remembered.
            if (await MailpitUpdater.RecordVersionAsync(_main.Root) is { } recorded)
            {
                _mailpitVersion = recorded;
                MailpitInstalled = $"Mailpit {recorded}";
            }
            _mailpitLatest = await MailpitUpdater.GetLatestAsync();
            UpdateMailpitAvailable();
        }
        catch (Exception ex)
        {
            // An update check: whatever goes wrong with the network or the API is shown in the line and the
            // dialog stays usable.
            MailpitAvailable = Loc.T("Updates.CouldntReachGitHub", ex.Message);
        }
    }

    /// <summary>Reads the newest FileZilla Server version from filezilla-project.org.</summary>
    private async Task LoadFileZillaLatestAsync()
    {
        try
        {
            _fileZillaLatest = await ReleaseFeeds.GetFileZillaServerLatestAsync();
            if (_fileZillaLatest is null)
            {
                FileZillaAvailable = Loc.T("Updates.DownloadPageNoNewest");
                return;
            }
            UpdateFileZillaAvailable();
        }
        catch (Exception ex)
        {
            // An update check: whatever goes wrong with the network or the page is shown in the line and the
            // dialog stays usable (installing a downloaded installer still works).
            FileZillaAvailable = Loc.T("Updates.CouldntReachFileZilla", ex.Message);
        }
    }

    /// <summary>Fills <see cref="PhpBranches"/> and selects the active PHP's branch, or the newest one.</summary>
    private async Task LoadPhpAsync()
    {
        try
        {
            List<PhpBranch> branches = await ReleaseFeeds.GetPhpBranchesAsync();
            PhpBranches.Clear();
            foreach (PhpBranch branch in branches)
            {
                PhpBranches.Add(branch);
            }

            string currentBranch = VersionUtil.MajorMinor(_phpVersion ?? "");
            SelectedPhp = branches.FirstOrDefault(branch => branch.Branch == currentBranch)
                          ?? branches.FirstOrDefault();
            UpdatePhpAvailable();
            MarkActiveUpdates();
            if (branches.Count == 0)
            {
                PhpAvailable = Loc.T("Updates.NoThreadSafeBuildsFound");
            }
        }
        catch (Exception ex)
        {
            // An update check: whatever goes wrong with the network or the feed is shown in the line and the
            // dialog stays usable (install from zip still works).
            PhpAvailable = Loc.T("Updates.CouldntReachPhpNet", ex.Message);
        }
    }

    /// <summary>
    /// Fills <see cref="MariaMajors"/> and selects the active series, else the newest LTS, else the first.
    /// </summary>
    private async Task LoadMariaMajorsAsync()
    {
        try
        {
            List<MariaDbMajor> majors = await ReleaseFeeds.GetMariaDbMajorsAsync();
            MariaMajors.Clear();
            foreach (MariaDbMajor major in majors)
            {
                MariaMajors.Add(major);
            }

            string currentSeries = VersionUtil.MajorMinor(_mariaVersion ?? "");
            SelectedMajor = majors.FirstOrDefault(major => major.Id == currentSeries)
                            ?? majors.FirstOrDefault(major => major.IsLts)
                            ?? majors.FirstOrDefault();
            if (majors.Count == 0)
            {
                MariaAvailable = Loc.T("Updates.NoStableReleasesFound");
            }
        }
        catch (Exception ex)
        {
            // An update check: whatever goes wrong with the network or the feed is shown in the line and the
            // dialog stays usable (install from zip still works).
            MariaAvailable = Loc.T("Updates.CouldntReachMariaDb", ex.Message);
        }
    }

    /// <summary>Loads the newest release of <see cref="SelectedMajor"/> and updates the comparison line.</summary>
    private async Task LoadMariaLatestAsync()
    {
        _mariaLatest = null;
        if (SelectedMajor is not { } major)
        {
            return;
        }

        MariaAvailable = Loc.T("Updates.Checking");
        try
        {
            MariaDbRelease release = await ReleaseFeeds.GetMariaDbLatestAsync(major.Id);
            if (SelectedMajor?.Id != major.Id)
            {
                // The selection changed while this release loaded; the newer request owns the line.
                return;
            }

            _mariaLatest = release;
            UpdateMariaAvailable();
        }
        catch (Exception ex)
        {
            // Runs fire-and-forget from the SelectedMajor setter, so nothing may escape; the error shows in
            // the line and the install button reports that no series is chosen.
            MariaAvailable = Loc.T("Updates.CouldntReadRelease", ex.Message);
        }
    }

    // ── installing ───────────────────────────────────────────

    /// <summary>Downloads the selected branch's newest build, verifies its checksum and installs it.</summary>
    /// <returns>
    /// A task that completes when the update has finished or failed; the outcome is in <see cref="Status"/>.
    /// </returns>
    public Task InstallPhpLatestAsync() => RunAsync(async ctx =>
    {
        if (SelectedPhp is not { } branch)
        {
            return UpdateResult.Fail(Loc.T("Updates.ChoosePhpBranchFirst"));
        }

        string fileName = Path.GetFileName(new Uri(branch.ZipUrl).LocalPath);
        // The archive of old branches publishes no checksums.
        string? expectedSha256 = branch.Sha256
            ?? (branch.IsOld ? null : await ReleaseFeeds.GetPhpSha256Async(fileName));
        string? zip = await DownloadAsync(ctx, $"PHP {branch.Version}", branch.ZipUrl, fileName, expectedSha256);
        if (zip is null)
        {
            return UpdateResult.Fail(Loc.T("Updates.DownloadFailedChecksum"));
        }
        return branch.IsOld
            ? await PhpUpdater.InstallBesideAsync(ctx, zip)
            : await PhpUpdater.InstallAsync(ctx, zip);
    });

    /// <summary>Installs PHP from a zip the user picked.</summary>
    /// <param name="zip">Full path of a PHP 8 Thread Safe x64 zip.</param>
    /// <returns>
    /// A task that completes when the update has finished or failed; the outcome is in <see cref="Status"/>.
    /// </returns>
    public Task InstallPhpFromZipAsync(string zip) => RunAsync(ctx => PhpUpdater.InstallAsync(ctx, zip));

    /// <summary>Downloads the selected series' newest release, verifies its checksum and installs it.</summary>
    /// <returns>
    /// A task that completes when the update has finished or failed; the outcome is in <see cref="Status"/>.
    /// </returns>
    public Task InstallMariaLatestAsync() => _mariaLatest is { } release
        ? InstallMariaAsync(release)
        : RunAsync(_ => Task.FromResult(UpdateResult.Fail(Loc.T("Updates.ChooseMariaSeriesFirst"))));

    /// <summary>Downloads one MariaDB release, verifies its checksum and installs it.</summary>
    /// <param name="release">The release to install.</param>
    /// <returns>A task that completes when the update has finished or failed.</returns>
    private Task InstallMariaAsync(MariaDbRelease release) => RunAsync(async ctx =>
    {
        string? zip = await DownloadAsync(
            ctx,
            $"MariaDB {release.Version}",
            release.ZipUrl,
            $"mariadb-{release.Version}-winx64.zip",
            release.Sha256);
        if (zip is null)
        {
            return UpdateResult.Fail(Loc.T("Updates.DownloadFailedChecksum"));
        }
        return await MariaDbUpdater.InstallAsync(ctx, zip, MakeSqlDump);
    });

    /// <summary>
    /// Installs MariaDB from a zip the user picked, with an SQL dump first when <see cref="MakeSqlDump"/> is set.
    /// </summary>
    /// <param name="zip">Full path of a MariaDB winx64 zip.</param>
    /// <returns>
    /// A task that completes when the update has finished or failed; the outcome is in <see cref="Status"/>.
    /// </returns>
    public Task InstallMariaFromZipAsync(string zip) =>
        RunAsync(ctx => MariaDbUpdater.InstallAsync(ctx, zip, MakeSqlDump));

    /// <summary>Runs a FileZilla Server installer the user downloaded and switches the FileZilla row to it.</summary>
    /// <param name="installer">Full path of FileZilla_Server_…_win64-setup.exe.</param>
    /// <returns>
    /// A task that completes when the installer has closed and the result is known; the outcome is in
    /// <see cref="Status"/>.
    /// </returns>
    public Task InstallFileZillaAsync(string installer) =>
        RunAsync(ctx => FileZillaUpdater.InstallAsync(ctx, installer));

    /// <summary>Downloads the newest Mailpit into root\mailpit and points PHP's mail() at it.</summary>
    /// <returns>A task that completes when the install has finished or failed; the outcome is in <see cref="Status"/>.</returns>
    public Task InstallMailpitAsync() =>
        _mailpitLatest is { } release ? RunAsync(ctx => MailpitUpdater.InstallAsync(ctx, release)) : Task.CompletedTask;

    /// <summary>Downloads the newest stable nginx into root\nginx; its row appears in the module list.</summary>
    /// <returns>A task that completes when the install has finished or failed.</returns>
    public Task InstallNginxAsync() =>
        _nginxLatest is { } release ? RunAsync(ctx => NginxUpdater.InstallAsync(ctx, release)) : Task.CompletedTask;

    /// <summary>Downloads the newest phpMyAdmin into root\phpMyAdmin, keeping its settings and the old version.</summary>
    /// <returns>A task that completes when the install has finished or failed.</returns>
    public Task InstallPhpMyAdminAsync() =>
        _phpMyAdminLatest is { } release
            ? RunAsync(ctx => PhpMyAdminUpdater.InstallAsync(ctx, release))
            : Task.CompletedTask;

    /// <summary>Opens phpmyadmin.net in the configured browser.</summary>
    public void OpenPhpMyAdminPage() => Shell.OpenUrl(PhpMyAdminUpdater.ProjectUrl, _main.Settings.Browser);

    /// <summary>Opens nginx.org in the configured browser.</summary>
    public void OpenNginxPage() => Shell.OpenUrl(NginxUpdater.ProjectUrl, _main.Settings.Browser);

    /// <summary>Opens Mailpit's project page in the configured browser.</summary>
    public void OpenMailpitPage() => Shell.OpenUrl(MailpitUpdater.ProjectUrl, _main.Settings.Browser);

    /// <summary>Opens FileZilla Server's official download page in the configured browser.</summary>
    public void OpenFileZillaDownloadPage() => Shell.OpenUrl(FileZillaServer.DownloadPage, _main.Settings.Browser);

    /// <summary>Runs the rollback the last update offered; does nothing while busy or when there is none.</summary>
    /// <returns>
    /// A task that completes when the rollback has finished or failed; the outcome is in <see cref="Status"/>.
    /// </returns>
    public async Task RollbackAsync()
    {
        if (_rollback is not { } rollback || IsBusy)
        {
            return;
        }

        IsBusy = true;
        ShowProgress = true;
        ProgressIndeterminate = true;
        try
        {
            await rollback();
            Status = Loc.T("Updates.RolledBack");
            SetRollback(null, "");
        }
        catch (Exception ex)
        {
            // A rollback moves folders and drives servers, so anything may fail; the dialog reports it and stays
            // open with the rollback still offered.
            Status = Loc.T("Updates.RollbackFailed", ex.Message);
            _main.Write(LogSource, Status, LogLevel.Error);
        }
        finally
        {
            IsBusy = false;
            ShowProgress = false;
            RefreshInstalled();
        }
    }

    /// <summary>Downloads to %TEMP%\XamppControl and verifies the SHA-256.</summary>
    /// <param name="ctx">The update dialog's context; download progress goes to its progress bar.</param>
    /// <param name="displayName">What is downloaded, e.g. "PHP 8.4.10", shown in the status line.</param>
    /// <param name="url">The zip's download address.</param>
    /// <param name="fileName">The file name to save under in the temp folder; an existing file is replaced.</param>
    /// <param name="sha256">
    /// The published SHA-256 in hex, any case; null or empty skips the check with a warning.
    /// </param>
    /// <returns>
    /// Full path of the downloaded zip; null when the checksum did not match (the file is then deleted).
    /// </returns>
    private static async Task<string?> DownloadAsync(
        UpdateContext ctx,
        string displayName,
        string url,
        string fileName,
        string? sha256)
    {
        string target = Path.Combine(Path.GetTempPath(), "XamppControl", fileName);

        ctx.Status(Loc.T("Updates.Downloading", displayName));
        ctx.Log(url);
        await ReleaseFeeds.DownloadAsync(url, target, ctx.Progress);

        if (string.IsNullOrEmpty(sha256))
        {
            ctx.Log("No published checksum to compare against; continuing.", LogLevel.Warn);
            return target;
        }

        ctx.Status(Loc.T("Updates.VerifyingDownload"));
        ctx.Progress(null);
        string actual = await ReleaseFeeds.Sha256Async(target);
        if (!actual.Equals(sha256, StringComparison.OrdinalIgnoreCase))
        {
            ctx.Log($"SHA-256 mismatch: expected {sha256}, got {actual}.", LogLevel.Error);
            File.Delete(target);
            return null;
        }

        ctx.Log("SHA-256 verified.", LogLevel.Ok);
        return target;
    }

    /// <summary>
    /// Runs one update step with the dialog marked busy and reports its result in the status line and log.
    /// </summary>
    /// <param name="work">The update to run; receives a context wired to this dialog's status and progress bar.</param>
    private async Task RunAsync(Func<UpdateContext, Task<UpdateResult>> work)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ShowProgress = true;
        ProgressIndeterminate = true;
        SetRollback(null, "");
        _pendingRemove = null;

        var ctx = new UpdateContext(
            _main,
            status: text => Status = text,
            progress: fraction =>
            {
                ProgressIndeterminate = fraction is null;
                Progress = (fraction ?? 0) * 100;
            });

        try
        {
            _hasLastRunSucceeded = false;
            UpdateResult result = await work(ctx);
            _hasLastRunSucceeded = result.Success;
            Status = result.Message;
            _main.Write(LogSource, result.Message, result.Success ? LogLevel.Ok : LogLevel.Error);
            SetRollback(result.Rollback, result.RollbackLabel ?? Loc.T("Updates.RollBack"));
        }
        catch (Exception ex)
        {
            // The top-level handler for every update: downloads, file moves and server starts can fail in any way,
            // and the dialog must report it and become usable again rather than crash the panel.
            Status = Loc.T("Updates.UpdateFailed", ex.Message);
            _main.Write(LogSource, Status, LogLevel.Error);
        }
        finally
        {
            IsBusy = false;
            ShowProgress = false;
            RefreshInstalled();
        }
    }

    /// <summary>
    /// For the screenshot scene only: shows the window as it is right after switching PHP, with the result line
    /// and the button that switches back.
    /// </summary>
    internal void PoseSwitched()
    {
        Status = Loc.T("Updates.PhpNowActive", "8.4.27", "8.3.29");
        SetRollback(() => Task.CompletedTask, Loc.T("Updates.SwitchBackToPhp", "8.3.29"));
    }

    /// <summary>Sets or clears the rollback the dialog offers.</summary>
    /// <param name="rollback">The action the rollback button runs; null hides the button.</param>
    /// <param name="label">The button's text; empty when <paramref name="rollback"/> is null.</param>
    private void SetRollback(Func<Task>? rollback, string label)
    {
        _rollback = rollback;
        RollbackLabel = label;
        OnPropertyChanged(nameof(CanRollback));
    }
}
