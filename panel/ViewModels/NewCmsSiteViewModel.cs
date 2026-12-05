using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using XamppControl.Cms;
using XamppControl.Core;
using XamppControl.Updates;

namespace XamppControl.ViewModels;

/// <summary>How far a step of the install is.</summary>
public enum StepState
{
    /// <summary>Not started yet.</summary>
    Waiting,

    /// <summary>Running now.</summary>
    Running,

    /// <summary>Finished.</summary>
    Done,

    /// <summary>Failed; the install stopped here.</summary>
    Failed,
}

/// <summary>One line of the install's step list.</summary>
public sealed class CmsStepRow : ObservableObject
{
    private StepState _state = StepState.Waiting;
    private string _title;
    private string _detail;

    /// <summary>Creates a waiting step.</summary>
    /// <param name="step">Which step of the install this is.</param>
    /// <param name="title">What the step does, e.g. "Create database shop".</param>
    /// <param name="detail">What it will do, in a few words; replaced by what it did when it is done.</param>
    public CmsStepRow(CmsStep step, string title, string detail)
    {
        Step = step;
        _title = title;
        _detail = detail;
    }

    /// <summary>Which step of the install this is.</summary>
    public CmsStep Step { get; }

    /// <summary>What the step does.</summary>
    public string Title
    {
        get => _title;
        set => SetField(ref _title, value);
    }

    /// <summary>What the step will do, then what it did, or why it failed.</summary>
    public string Detail
    {
        get => _detail;
        set
        {
            if (SetField(ref _detail, value))
            {
                OnPropertyChanged(nameof(HasDetail));
            }
        }
    }

    /// <summary>True when there is a second line to show.</summary>
    public bool HasDetail => _detail.Length > 0;

    /// <summary>How far the step is.</summary>
    public StepState State
    {
        get => _state;
        set
        {
            if (SetField(ref _state, value))
            {
                OnPropertyChanged(nameof(IsWaiting));
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(IsDone));
                OnPropertyChanged(nameof(IsFailed));
            }
        }
    }

    /// <summary>True before the step starts; it is drawn gray with an empty ring.</summary>
    public bool IsWaiting => State == StepState.Waiting;

    /// <summary>True while the step runs; its ring is orange.</summary>
    public bool IsRunning => State == StepState.Running;

    /// <summary>True when the step is finished; it gets a green check mark.</summary>
    public bool IsDone => State == StepState.Done;

    /// <summary>True when the step failed; it gets a red cross.</summary>
    public bool IsFailed => State == StepState.Failed;
}

/// <summary>
/// The New site window: a form where a name is enough, the steps of the setup as they run, and the
/// logins when it is done.
/// </summary>
public sealed class NewCmsSiteViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly string _phpVersion;
    private CancellationTokenSource? _cancel;
    private string _name = "";
    private string _title = "";
    private string _folder = "";
    private string _database = "";
    private string _databaseUser = "";
    private string _tablePrefix = "wp_";
    private string _adminUser = "admin";
    private string _adminEmail = "";
    private string _adminPassword = CmsInstaller.NewPassword();
    private string _problem = "";
    private string _versionNote = "";
    private string _startedNote = "";
    private string _doneNote = "";
    private bool _createsUser = true;
    private bool _isDebug = true;
    private bool _opensWhenDone = true;
    private bool _isInstalling;
    private bool _isDone;
    private bool _isFailed;
    private bool _isDatabasePasswordShown;
    private CmsSystem _system = CmsSystem.WordPress;
    private int _loadGeneration;
    private CmsRelease? _release;
    private WordPressLanguage? _language;
    private CmsInstallResult? _result;

    /// <summary>Creates the form; <see cref="LoadAsync"/> fills the version and language lists.</summary>
    /// <param name="main">The panel; supplies the XAMPP folder, the settings, the sites and the log.</param>
    public NewCmsSiteViewModel(MainViewModel main)
    {
        _main = main;
        _phpVersion = XamppPaths.FileVersion(Path.Combine(main.Root, "php", "php.exe")) ?? "";
    }

    /// <summary>The systems to choose from.</summary>
    public IReadOnlyList<CmsSystem> Systems => CmsSystem.All;

    /// <summary>The system to set up; changing it reads that system's versions.</summary>
    public CmsSystem ChosenSystem
    {
        get => _system;
        set
        {
            // The list box sets null for a moment when its items change; the system stays what it was.
            if (value is null || !SetField(ref _system, value))
            {
                return;
            }

            OnPropertyChanged(nameof(IsFullInstall));
            OnPropertyChanged(nameof(InstallLabel));
            OnPropertyChanged(nameof(SystemNote));
            OnPropertyChanged(nameof(HasSystemNote));
            _ = LoadReleasesAsync();
        }
    }

    /// <summary>
    /// True when the panel installs the system completely (WordPress), so the form asks for the login, the
    /// language and the table prefix. False when the system's own installer asks for those.
    /// </summary>
    public bool IsFullInstall => ChosenSystem.IsInstalledByPanel;

    /// <summary>The main button's text: "Install WordPress", "Set up Joomla".</summary>
    public string InstallLabel =>
        Loc.T(IsFullInstall ? "NewSite.Install" : "NewSite.SetUp", ChosenSystem.Name);

    /// <summary>
    /// Under the system, for one that finishes in its own installer: what the panel does and what is left.
    /// </summary>
    public string SystemNote => IsFullInstall ? "" : Loc.T("NewSite.PreparedOnlyNote", ChosenSystem.Name);

    /// <summary>True when <see cref="SystemNote"/> has something to say.</summary>
    public bool HasSystemNote => !IsFullInstall;

    /// <summary>The versions to choose from; empty until the system's feed has answered.</summary>
    public ObservableCollection<CmsRelease> Releases { get; } = [];

    /// <summary>The languages to choose from.</summary>
    public ObservableCollection<WordPressLanguage> Languages { get; } = [];

    /// <summary>The steps of the install, in order.</summary>
    public ObservableCollection<CmsStepRow> Steps { get; } = [];

    /// <summary>The site's short name as typed, e.g. "shop"; the address, folder and database follow it.</summary>
    public string Name
    {
        get => _name;
        set
        {
            string before = _name;
            if (!SetField(ref _name, value))
            {
                return;
            }

            // A field keeps following the name until the user types something of their own into it.
            Title = Follow(Title, SiteNames.TitleFor(before), SiteNames.TitleFor(value));
            Folder = Follow(Folder, FolderFor(before), FolderFor(value));
            Database = Follow(Database, SiteNames.DatabaseFor(before), SiteNames.DatabaseFor(value));
            DatabaseUser = Follow(DatabaseUser, SiteNames.DatabaseFor(before), SiteNames.DatabaseFor(value));
            AdminEmail = Follow(AdminEmail, SiteNames.EmailFor(before), SiteNames.EmailFor(value));
            OnPropertyChanged(nameof(Host));
            OnPropertyChanged(nameof(Address));
            OnFormChanged();
        }
    }

    /// <summary>The site's host name: the name with ".test" added, or the name itself when it has a dot.</summary>
    public string Host => SiteNames.HostFor(Name);

    /// <summary>The address the site will have, shown under the name.</summary>
    public string Address => Host.Length == 0
        ? ""
        : CmsInstaller.SiteUrl(Host, _main.Settings.Services.ApacheSslPort).TrimEnd('/');

    /// <summary>The site title WordPress shows; the other systems ask for it in their own installer.</summary>
    public string Title
    {
        get => _title;
        set => SetField(ref _title, value);
    }

    /// <summary>The folder the system is unpacked into.</summary>
    public string Folder
    {
        get => _folder;
        set
        {
            if (SetField(ref _folder, value))
            {
                OnFormChanged();
            }
        }
    }

    /// <summary>The version to install.</summary>
    public CmsRelease? Release
    {
        get => _release;
        set
        {
            if (SetField(ref _release, value))
            {
                UpdateVersionNote();
                OnFormChanged();
            }
        }
    }

    /// <summary>The language to install in.</summary>
    public WordPressLanguage? Language
    {
        get => _language;
        set => SetField(ref _language, value);
    }

    /// <summary>Under the version: what PHP it needs and which one runs, or why the list is empty.</summary>
    public string VersionNote
    {
        get => _versionNote;
        private set => SetField(ref _versionNote, value);
    }

    /// <summary>The database to create.</summary>
    public string Database
    {
        get => _database;
        set
        {
            if (SetField(ref _database, value))
            {
                OnFormChanged();
            }
        }
    }

    /// <summary>The database user to create for the site.</summary>
    public string DatabaseUser
    {
        get => _databaseUser;
        set
        {
            if (SetField(ref _databaseUser, value))
            {
                OnFormChanged();
            }
        }
    }

    /// <summary>The prefix of WordPress's tables.</summary>
    public string TablePrefix
    {
        get => _tablePrefix;
        set
        {
            if (SetField(ref _tablePrefix, value))
            {
                OnFormChanged();
            }
        }
    }

    /// <summary>True creates a database user for this site only; false makes the site connect as root.</summary>
    public bool CreatesUser
    {
        get => _createsUser;
        set
        {
            if (SetField(ref _createsUser, value))
            {
                OnFormChanged();
            }
        }
    }

    /// <summary>The WordPress administrator's user name.</summary>
    public string AdminUser
    {
        get => _adminUser;
        set
        {
            if (SetField(ref _adminUser, value))
            {
                OnFormChanged();
            }
        }
    }

    /// <summary>The WordPress administrator's email address.</summary>
    public string AdminEmail
    {
        get => _adminEmail;
        set
        {
            if (SetField(ref _adminEmail, value))
            {
                OnFormChanged();
            }
        }
    }

    /// <summary>The WordPress administrator's password; a generated one until the user types their own.</summary>
    public string AdminPassword
    {
        get => _adminPassword;
        set
        {
            if (SetField(ref _adminPassword, value))
            {
                OnFormChanged();
            }
        }
    }

    /// <summary>True turns WP_DEBUG and the debug log on.</summary>
    public bool IsDebug
    {
        get => _isDebug;
        set => SetField(ref _isDebug, value);
    }

    /// <summary>True opens wp-admin in the browser when the install is done.</summary>
    public bool OpensWhenDone
    {
        get => _opensWhenDone;
        set => SetField(ref _opensWhenDone, value);
    }

    /// <summary>
    /// What keeps the form from being installed, as a sentence; empty when it is ready or still untouched.
    /// </summary>
    public string Problem
    {
        get => _problem;
        private set
        {
            if (SetField(ref _problem, value))
            {
                OnPropertyChanged(nameof(HasProblem));
            }
        }
    }

    /// <summary>True when <see cref="Problem"/> has something to say.</summary>
    public bool HasProblem => _problem.Length > 0;

    /// <summary>True when the form can be installed: a name, a version, and nothing wrong.</summary>
    public bool CanInstall => IsForm && Name.Trim().Length > 0 && Release is not null && BuildProblem() is null;

    /// <summary>True while the form shows.</summary>
    public bool IsForm => !_isInstalling && !_isDone;

    /// <summary>True while the steps run, and after one failed.</summary>
    public bool IsInstalling
    {
        get => _isInstalling;
        private set
        {
            if (SetField(ref _isInstalling, value))
            {
                OnStageChanged();
            }
        }
    }

    /// <summary>True when the site is set up and the last page shows.</summary>
    public bool IsDone
    {
        get => _isDone;
        private set
        {
            if (SetField(ref _isDone, value))
            {
                OnStageChanged();
            }
        }
    }

    /// <summary>True when a step failed; the step list stays up with Back instead of Cancel.</summary>
    public bool IsFailed
    {
        get => _isFailed;
        private set
        {
            if (SetField(ref _isFailed, value))
            {
                OnPropertyChanged(nameof(IsRunning));
            }
        }
    }

    /// <summary>True while steps are actually running; the window can't be closed meanwhile.</summary>
    public bool IsRunning => IsInstalling && !IsFailed;

    /// <summary>Above the steps: "Setting up WordPress 7.1.5 at shop.test".</summary>
    public string Heading => Loc.T("NewSite.Installing", ChosenSystem.Name, Release?.Label ?? "", Host);

    /// <summary>Beside the heading: "step 5 of 8".</summary>
    public string ProgressText =>
        Loc.T("NewSite.StepOf", Math.Min(Steps.Count, Steps.Count(step => !step.IsWaiting)), Steps.Count);

    /// <summary>The progress bar's value from 0 to 100.</summary>
    public double ProgressValue => Steps.Count == 0 ? 0 : 100.0 * Steps.Count(step => step.IsDone) / Steps.Count;

    /// <summary>
    /// Under the steps: what the install did besides them, such as starting MySQL, or why it stopped.
    /// </summary>
    public string StartedNote
    {
        get => _startedNote;
        private set => SetField(ref _startedNote, value);
    }

    /// <summary>The headline when done: "shop.test is ready".</summary>
    public string DoneTitle =>
        IsFullInstall ? Loc.T("NewSite.IsReady", Host) : Loc.T("NewSite.IsReadyForInstaller", Host, ChosenSystem.Name);

    /// <summary>Under the headline: version and language, or what still needs a look.</summary>
    public string DoneNote
    {
        get => _doneNote;
        private set => SetField(ref _doneNote, value);
    }

    /// <summary>True when the install ended with something that needs a look; the note is amber.</summary>
    public bool HasWarning => _result?.Warning is not null;

    /// <summary>The address of the system's admin pages.</summary>
    public string AdminUrl => (_result?.SiteUrl ?? "") + ChosenSystem.AdminPath;

    /// <summary>The address of the system's own installer, for a system the panel only prepares.</summary>
    public string InstallerUrl => (_result?.SiteUrl ?? "") + ChosenSystem.InstallerPath;

    /// <summary>The main button on the last page: "Open wp-admin", or "Open the installer".</summary>
    public string OpenLabel => Loc.T(IsFullInstall ? "NewSite.OpenAdmin" : "NewSite.OpenInstaller");

    /// <summary>What to know before the system's installer runs on XAMPP; empty when there is nothing.</summary>
    public string Hint => IsFullInstall ? "" : ChosenSystem.Hint;

    /// <summary>True when <see cref="Hint"/> has something to say.</summary>
    public bool HasHint => Hint.Length > 0;

    /// <summary>The site's address.</summary>
    public string SiteUrl => _result?.SiteUrl ?? "";

    /// <summary>The user the site connects to the database as, with the host it connects from.</summary>
    public string DatabaseLogin => $"{_result?.DatabaseUser}@localhost";

    /// <summary>The database password, as dots until Show is clicked.</summary>
    public string DatabasePasswordText
    {
        get
        {
            string password = _result?.DatabasePassword ?? "";
            if (password.Length == 0)
            {
                return Loc.T("NewSite.NoPassword");
            }
            return _isDatabasePasswordShown ? password : new string('•', password.Length);
        }
    }

    /// <summary>The Show button's text: "Show", then "Hide".</summary>
    public string ShowPasswordLabel => Loc.T(_isDatabasePasswordShown ? "NewSite.Hide" : "NewSite.Show");

    /// <summary>The server the site connects to, with the port when it isn't 3306.</summary>
    public string DatabaseHost => CmsInstaller.DatabaseHost(_main.Settings.Services.MySqlPort);

    /// <summary>Where the logins were saved, as a sentence; empty when they weren't.</summary>
    public string LoginFileNote => _result?.LoginFile is { } file
        ? Loc.T("NewSite.AlsoSavedTo", MockMachine.Pretty(file))
        : "";

    /// <summary>True when the logins were saved to a file.</summary>
    public bool HasLoginFile => _result?.LoginFile is not null;

    /// <summary>True when a site was installed, so the Sites window reads its list again.</summary>
    public bool HasInstalled => _result is { IsSuccess: true };

    /// <summary>
    /// Asks wordpress.org for the versions and languages, and picks the latest and the panel's language.
    /// </summary>
    /// <returns>A task that completes when both lists are filled, or the note under the version says why not.</returns>
    public async Task LoadAsync()
    {
        await LoadReleasesAsync();

        List<WordPressLanguage> languages;
        try
        {
            languages = await WordPressFeed.GetLanguagesAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // English is built in, so the install works without the list of language packs.
            languages = [WordPressLanguage.English];
        }
        foreach (WordPressLanguage language in languages)
        {
            Languages.Add(language);
        }
        Language = PreferredLanguage(languages);
    }

    /// <summary>Reads the versions of the chosen system and picks the latest.</summary>
    /// <returns>A task that completes when the list is filled, or the note under the version says why not.</returns>
    private async Task LoadReleasesAsync()
    {
        // Switching the system while a feed is still answering starts a new read; the old answer is dropped.
        int generation = ++_loadGeneration;
        CmsSystem system = ChosenSystem;
        Releases.Clear();
        Release = null;
        VersionNote = Loc.T("NewSite.LoadingVersions");
        OnFormChanged();
        try
        {
            List<CmsRelease> releases = await CmsFeed.GetReleasesAsync(system);
            if (generation != _loadGeneration)
            {
                return;
            }

            foreach (CmsRelease release in releases)
            {
                Releases.Add(release);
            }
            Release = Releases.FirstOrDefault();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException
            or JsonException)
        {
            // Without the list nothing can be installed; the note says so, and choosing the system again retries.
            if (generation == _loadGeneration)
            {
                VersionNote = Loc.T("NewSite.VersionsUnavailable", ex.Message);
            }
        }
    }

    /// <summary>Replaces the administrator's password with a new generated one.</summary>
    public void NewAdminPassword() => AdminPassword = CmsInstaller.NewPassword();

    /// <summary>Shows or hides the database password on the last page.</summary>
    public void ToggleDatabasePassword()
    {
        _isDatabasePasswordShown = !_isDatabasePasswordShown;
        OnPropertyChanged(nameof(DatabasePasswordText));
        OnPropertyChanged(nameof(ShowPasswordLabel));
    }

    /// <summary>The logins as text, for the clipboard.</summary>
    /// <returns>The site's and the database's login, one value per line.</returns>
    public string LoginsAsText()
    {
        var text = new StringBuilder();
        if (IsFullInstall)
        {
            text.AppendLine(AdminUrl);
            text.AppendLine($"{AdminUser.Trim()} / {AdminPassword}");
            text.AppendLine();
        }
        text.AppendLine($"Database: {Database}");
        text.AppendLine($"{_result?.DatabaseUser} / {_result?.DatabasePassword}");
        text.Append($"Host: {DatabaseHost}");
        return text.ToString();
    }

    /// <summary>Opens the admin pages, or the system's own installer when the panel only prepared the site.</summary>
    public void OpenAdmin() =>
        Shell.OpenUrl(IsFullInstall ? AdminUrl : InstallerUrl, _main.Settings.Browser);

    /// <summary>Opens the site in the configured browser.</summary>
    public void OpenSite() => Shell.OpenUrl(SiteUrl, _main.Settings.Browser);

    /// <summary>Opens the site's folder in the configured editor, or in Explorer when none is set.</summary>
    public void OpenEditor() => Shell.OpenFolderInEditor(Folder.Trim(), _main.Settings.Editor);

    /// <summary>Opens the site's folder in Explorer.</summary>
    public void OpenFolder() => Shell.Open(Folder.Trim());

    /// <summary>Stops a running download; steps after it run to their end.</summary>
    public void Cancel() => _cancel?.Cancel();

    /// <summary>Goes back to the form after a failed install, with everything typed still there.</summary>
    public void BackToForm()
    {
        IsFailed = false;
        IsInstalling = false;
    }

    /// <summary>Checks the form and runs the install, showing each step as it goes.</summary>
    /// <returns>A task that completes when the site is set up or a step has failed.</returns>
    public async Task InstallAsync()
    {
        if (BuildProblem() is { } problem)
        {
            Problem = problem;
            return;
        }
        if (BuildPlan() is not { } plan)
        {
            return;
        }

        bool wasMySqlStopped = _main.FindModule("MySQL") is { IsRunning: false };
        bool wasApacheStopped = _main.FindModule("Apache") is { IsRunning: false };
        ResetSteps(plan);
        StartedNote = "";
        IsFailed = false;
        IsInstalling = true;
        OnPropertyChanged(nameof(Heading));

        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        CmsInstallResult result;
        try
        {
            result = await CmsInstaller.InstallAsync(_main, plan, Report, cancel.Token);
        }
        finally
        {
            _cancel = null;
        }

        _result = result;
        if (!result.IsSuccess)
        {
            MarkRunningStep(StepState.Failed, result.Error ?? "");
            StartedNote = Loc.T("NewSite.FailedAndUndone");
            IsFailed = true;
            return;
        }

        if (result.Warning is { } warning)
        {
            MarkRunningStep(StepState.Failed, warning);
        }
        DoneNote = result.Warning ?? (IsFullInstall
            ? Loc.T("NewSite.DoneSummary", CmsVersions.Pretty(result.Version), plan.Language.Name)
            : Loc.T("NewSite.DoneSummaryPrepared", ChosenSystem.Name, CmsVersions.Pretty(result.Version)));
        StartedNote = StartedText(wasMySqlStopped, wasApacheStopped);
        IsInstalling = false;
        IsDone = true;
        if (OpensWhenDone && result.Warning is null && !MockMachine.IsActive)
        {
            OpenAdmin();
        }
    }

    /// <summary>Shows the install halfway, for the screenshot tool: four steps done, the fifth running.</summary>
    internal void PoseInstalling()
    {
        if (BuildPlan() is not { } plan)
        {
            return;
        }

        ResetSteps(plan);
        MockMachine.PoseCmsSteps(Report, CmsStep.WriteConfig);
        StartedNote = Loc.T("NewSite.StartedBoth");
        IsInstalling = true;
        OnPropertyChanged(nameof(Heading));
    }

    /// <summary>The form as a plan.</summary>
    /// <returns>The plan; null while no version is chosen.</returns>
    private CmsPlan? BuildPlan()
    {
        if (Release is not { } release)
        {
            return null;
        }

        string title = Title.Trim();
        return new CmsPlan
        {
            System = ChosenSystem,
            Host = Host,
            Title = title.Length > 0 ? title : SiteNames.TitleFor(Name),
            Folder = Folder.Trim().TrimEnd('\\', '/'),
            Release = release,

            // Only WordPress is installed in a language here; the other systems ask in their own installer.
            Language = IsFullInstall && Language is { } language ? language : WordPressLanguage.English,
            Database = Database.Trim(),
            DatabaseUser = CreatesUser ? DatabaseUser.Trim() : null,
            TablePrefix = TablePrefix.Trim(),
            AdminUser = AdminUser,
            AdminEmail = AdminEmail,
            AdminPassword = AdminPassword,
            IsDebug = IsDebug,
        };
    }

    /// <summary>What is wrong with the form.</summary>
    /// <returns>The first problem; null when it can be installed, or while no version is chosen.</returns>
    private string? BuildProblem() =>
        BuildPlan() is { } plan ? CmsInstaller.FindProblem(plan, _main.Settings.Sites) : null;

    /// <summary>Lists the steps for a plan, all waiting.</summary>
    /// <param name="plan">Names what each step works on; decides which steps there are.</param>
    private void ResetSteps(CmsPlan plan)
    {
        Steps.Clear();
        Add(CmsStep.Download, Loc.T("NewSite.StepDownload", plan.System.Name, plan.Release.Label), "");
        Add(CmsStep.Unpack, Loc.T("NewSite.StepUnpack", MockMachine.Pretty(plan.Folder)), "");
        Add(CmsStep.CreateDatabase, Loc.T("NewSite.StepDatabase", plan.Database), "");
        Add(
            CmsStep.CreateUser,
            Loc.T("NewSite.StepUser", plan.DatabaseUser ?? "root"),
            Loc.T("NewSite.StepUserDetail", plan.Database));
        if (plan.System.IsInstalledByPanel)
        {
            Add(CmsStep.WriteConfig, Loc.T("NewSite.StepConfig"), Loc.T("NewSite.StepConfigDetail"));
            Add(CmsStep.Install, Loc.T("NewSite.StepInstall"), Loc.T("NewSite.StepInstallDetail"));
        }
        Add(CmsStep.AddSite, Loc.T("NewSite.StepSite", Address), Loc.T("NewSite.StepSiteDetail"));
        Add(CmsStep.RestartApache, Loc.T("NewSite.StepApache"), "");
        OnProgressChanged();

        void Add(CmsStep step, string title, string detail) => Steps.Add(new CmsStepRow(step, title, detail));
    }

    /// <summary>Receives the installer's progress and shows it in the step list.</summary>
    /// <param name="step">The step that started or finished; one the list doesn't have is ignored.</param>
    /// <param name="detail">Null when the step started; what it did when it finished.</param>
    private void Report(CmsStep step, string? detail)
    {
        if (Steps.FirstOrDefault(row => row.Step == step) is not { } row)
        {
            return;
        }

        if (detail is null)
        {
            row.State = StepState.Running;
        }
        else
        {
            row.State = StepState.Done;
            row.Detail = detail;
        }
        OnProgressChanged();
    }

    /// <summary>Marks the step that was running when the setup stopped.</summary>
    /// <param name="state">What the step ended as.</param>
    /// <param name="detail">Why, for the step's second line.</param>
    private void MarkRunningStep(StepState state, string detail)
    {
        // A failure before the first step (MySQL not starting, the database already there) belongs to the first one.
        CmsStepRow? row = Steps.FirstOrDefault(step => step.IsRunning) ?? Steps.FirstOrDefault(step => step.IsWaiting);
        if (row is not null)
        {
            row.State = state;
            row.Detail = detail;
        }
        OnProgressChanged();
    }

    private void OnProgressChanged()
    {
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(ProgressValue));
    }

    private void OnFormChanged()
    {
        // The form starts empty, and an empty form is not an error; problems show once there is a name.
        Problem = Name.Trim().Length == 0 ? "" : BuildProblem() ?? "";
        OnPropertyChanged(nameof(CanInstall));
    }

    /// <summary>Tells the window that the page changed, and with it everything the last page shows.</summary>
    private void OnStageChanged()
    {
        OnPropertyChanged(nameof(IsForm));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(CanInstall));
        OnPropertyChanged(nameof(DoneTitle));
        OnPropertyChanged(nameof(HasWarning));
        OnPropertyChanged(nameof(AdminUrl));
        OnPropertyChanged(nameof(InstallerUrl));
        OnPropertyChanged(nameof(OpenLabel));
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(HasHint));
        OnPropertyChanged(nameof(SiteUrl));
        OnPropertyChanged(nameof(DatabaseLogin));
        OnPropertyChanged(nameof(DatabasePasswordText));
        OnPropertyChanged(nameof(LoginFileNote));
        OnPropertyChanged(nameof(HasLoginFile));
        OnPropertyChanged(nameof(HasInstalled));
    }

    /// <summary>
    /// Says under the version which PHP it needs and which one runs, or that the build is unfinished.
    /// </summary>
    private void UpdateVersionNote()
    {
        if (Release is not { } release)
        {
            return;
        }
        if (release.MinimumPhp is not { } minimum || _phpVersion.Length == 0)
        {
            VersionNote = release.IsPrerelease ? Loc.T("NewSite.PrereleaseNote") : "";
            return;
        }

        bool isNewEnough = VersionUtil.Parse(_phpVersion) >= VersionUtil.Parse(minimum);
        VersionNote = Loc.T(isNewEnough ? "NewSite.PhpIsFine" : "NewSite.PhpIsTooOld", minimum, _phpVersion);
    }

    /// <summary>The language the form starts on.</summary>
    /// <param name="languages">The languages WordPress has, English first; never empty.</param>
    /// <returns>The language the panel is shown in when WordPress has it; otherwise English.</returns>
    private static WordPressLanguage PreferredLanguage(List<WordPressLanguage> languages)
    {
        string panelLanguage = Loc.Current.Split('-', '_')[0];
        return languages.FirstOrDefault(language =>
                language.Locale.StartsWith(panelLanguage + "_", StringComparison.OrdinalIgnoreCase)
                && !language.Locale.StartsWith("en_", StringComparison.OrdinalIgnoreCase))
            ?? languages[0];
    }

    /// <summary>What the setup started besides its steps, as a sentence for under them.</summary>
    /// <param name="wasMySqlStopped">True when MySQL was stopped before the setup.</param>
    /// <param name="wasApacheStopped">True when Apache was stopped before the setup.</param>
    /// <returns>The sentence; empty when both were running already.</returns>
    private static string StartedText(bool wasMySqlStopped, bool wasApacheStopped)
    {
        if (wasMySqlStopped && wasApacheStopped)
        {
            return Loc.T("NewSite.StartedBoth");
        }
        if (wasMySqlStopped)
        {
            return Loc.T("NewSite.StartedMySql");
        }
        return wasApacheStopped ? Loc.T("NewSite.StartedApache") : "";
    }

    /// <summary>Keeps a field in step with the name until the user has typed into it.</summary>
    /// <param name="current">The field's text.</param>
    /// <param name="previousAuto">What the field was filled with for the name before this change.</param>
    /// <param name="newAuto">What it would be filled with now.</param>
    /// <returns>The new fill when the field still held the old one; otherwise the field's own text.</returns>
    private static string Follow(string current, string previousAuto, string newAuto) =>
        current == previousAuto ? newAuto : current;

    /// <summary>The folder a site with this name starts in: one named after it in htdocs.</summary>
    /// <param name="name">The name as typed.</param>
    /// <returns>The folder, shown as C:\xampp on the pretend PC; empty for an empty name.</returns>
    private string FolderFor(string name) => SiteNames.FolderFor(MockMachine.Pretty(_main.Root), name);
}
