using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using XamppControl.Cms;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.Php;
using XamppControl.Sites;
using XamppControl.Updates;

namespace XamppControl.ViewModels;

/// <summary>One editable row of the Sites window.</summary>
public sealed class SiteRow : ObservableObject
{
    private readonly ServiceSettings _services;
    private string _host;
    private string _folder;
    private bool _useHttps;
    private readonly List<string> _phpVersions = [""];
    private int _phpIndex;

    /// <summary>Creates a row from a stored site, or an empty one for "Add site".</summary>
    /// <param name="site">The stored site; its values are copied, so editing the row doesn't change it.</param>
    /// <param name="services">Supplies Apache's ports for the row's link, read when the link is built.</param>
    /// <param name="browser">Read on each click for the configured browser; null uses the system default.</param>
    /// <param name="editor">Read on each click for the configured editor; null opens the folder in Explorer.</param>
    /// <param name="root">The XAMPP folder, for the terminal's PATH.</param>
    public SiteRow(
        Site site,
        ServiceSettings services,
        Func<string?> browser,
        Func<string?> editor,
        string root,
        IReadOnlyList<InstalledVersion>? phpVersions = null)
    {
        _services = services;
        _host = site.Host;
        _folder = site.Folder;
        _useHttps = site.UseHttps;
        OpenCommand = new RelayCommand(() => Shell.OpenUrl(Url, browser()), () => Host.Length > 0);
        AdminCommand = new RelayCommand(
            () => Shell.OpenUrl(Url + (Installed?.System.AdminPath ?? ""), browser()),
            () => IsCms);
        EditorCommand = new RelayCommand(() => Shell.OpenFolderInEditor(Folder.Trim(), editor()), HasFolder);
        TerminalCommand = new RelayCommand(
            () => Shell.OpenTerminal(Folder.Trim(), root, SitePhp.Resolve(root, Php)?.Path),
            HasFolder);

        IReadOnlyList<InstalledVersion> installed = phpVersions ?? [];
        string? active = installed.FirstOrDefault(build => build.IsActive)?.Version;
        PhpChoices.Add(active is null ? Loc.T("Sites.PhpDefault") : Loc.T("Sites.PhpDefaultVersion", active));
        foreach (InstalledVersion build in installed.Where(build => !build.IsActive))
        {
            _phpVersions.Add(build.Version);
            PhpChoices.Add(build.IsOldPhp ? Loc.T("Sites.PhpOld", build.Version) : $"PHP {build.Version}");
        }

        // A version the site was set to that is no longer installed stays in its list, marked as missing.
        string wanted = site.Php.Trim();
        if (wanted.Length > 0 && !_phpVersions.Contains(wanted))
        {
            _phpVersions.Add(wanted);
            PhpChoices.Add(Loc.T("Sites.PhpMissing", wanted));
        }
        _phpIndex = Math.Max(0, _phpVersions.IndexOf(wanted));
    }

    /// <summary>The PHP list: the default first, then the other installed versions.</summary>
    public List<string> PhpChoices { get; } = [];

    /// <summary>The chosen line of <see cref="PhpChoices"/>; 0 is the default.</summary>
    public int PhpIndex
    {
        get => _phpIndex;
        set => SetField(ref _phpIndex, value >= 0 && value < _phpVersions.Count ? value : 0);
    }

    /// <summary>The chosen PHP version; empty for the default.</summary>
    public string Php => _phpVersions[PhpIndex];

    /// <summary>The host name as typed, such as myproject.test.</summary>
    public string Host
    {
        get => _host;
        set
        {
            if (SetField(ref _host, value))
            {
                OnPropertyChanged(nameof(Url));
                OpenCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Full path of the site's document root.</summary>
    public string Folder
    {
        get => _folder;
        set
        {
            if (SetField(ref _folder, value))
            {
                OnPropertyChanged(nameof(Installed));
                OnPropertyChanged(nameof(IsCms));
                OnPropertyChanged(nameof(SystemLabel));
                OnPropertyChanged(nameof(AdminLabel));
                OnPropertyChanged(nameof(AdminTip));
                AdminCommand.RaiseCanExecuteChanged();
                EditorCommand.RaiseCanExecuteChanged();
                TerminalCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>True also serves the site over HTTPS.</summary>
    public bool UseHttps
    {
        get => _useHttps;
        set
        {
            if (SetField(ref _useHttps, value))
            {
                OnPropertyChanged(nameof(Url));
            }
        }
    }

    /// <summary>The site's address, HTTPS when turned on, with the port only when it isn't the default.</summary>
    public string Url
    {
        get
        {
            string host = NormalizedHost(Host);
            if (UseHttps)
            {
                int httpsPort = _services.ApacheSslPort;
                return httpsPort == 443 ? $"https://{host}/" : $"https://{host}:{httpsPort}/";
            }

            int httpPort = _services.ApachePort;
            return httpPort == 80 ? $"http://{host}/" : $"http://{host}:{httpPort}/";
        }
    }

    /// <summary>The content management system in the site's folder; null when it holds none the panel knows.</summary>
    public InstalledCms? Installed => CmsDetector.Detect(Folder.Trim());

    /// <summary>True when the folder holds a system; the row then has a button to its admin pages.</summary>
    public bool IsCms => Installed is not null;

    /// <summary>The system the site runs, for the CMS window: "WordPress 7.1.5".</summary>
    public string SystemLabel => Installed?.Label ?? "";

    /// <summary>The admin button's text, as the system calls it: "wp-admin", "Admin".</summary>
    public string AdminLabel => Installed?.System.AdminLabel ?? "";

    /// <summary>The admin button's tooltip: "WordPress 7.1.5: open the admin pages".</summary>
    public string AdminTip => Loc.T("Sites.AdminTip", SystemLabel);

    /// <summary>Opens <see cref="Url"/> in the configured browser.</summary>
    public RelayCommand OpenCommand { get; }

    /// <summary>Opens the system's admin pages in the configured browser.</summary>
    public RelayCommand AdminCommand { get; }

    /// <summary>Opens the site's folder in the configured editor, or in Explorer when none is set.</summary>
    public RelayCommand EditorCommand { get; }

    /// <summary>Opens a command prompt in the site's folder with php and mysql on PATH.</summary>
    public RelayCommand TerminalCommand { get; }

    private bool HasFolder() =>
        Folder.Trim().Length > 0 && (MockMachine.IsActive || Directory.Exists(Folder.Trim()));

    /// <summary>The row as a site to save, with the host name trimmed and lowercase and the folder trimmed.</summary>
    /// <returns>A new <see cref="Site"/>.</returns>
    public Site ToSite() => new()
    {
        Host = NormalizedHost(Host),
        Folder = Folder.Trim().TrimEnd('\\', '/'),
        UseHttps = UseHttps,
        Php = Php,
    };

    /// <summary>A host name as typed, cleaned up: trimmed, lowercase, without a scheme or a trailing slash.</summary>
    /// <param name="host">The text in the host box.</param>
    /// <returns>The bare host name.</returns>
    private static string NormalizedHost(string host)
    {
        string trimmed = host.Trim().ToLowerInvariant();
        foreach (string scheme in new[] { "https://", "http://" })
        {
            if (trimmed.StartsWith(scheme, StringComparison.Ordinal))
            {
                trimmed = trimmed[scheme.Length..];
            }
        }
        return trimmed.TrimEnd('/');
    }
}

/// <summary>The Sites window: local sites with their own host names, applied to Apache and the hosts file.</summary>
public sealed class SitesViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private bool _isBusy;
    private string _status = "";
    private string _trustStatus = "";
    private bool _canTrust;
    private List<InstalledVersion>? _phpVersions;

    /// <summary>Copies the stored sites into editable rows and reads whether the local authority is trusted.</summary>
    /// <param name="main">The panel; supplies the settings, the XAMPP folder and the log.</param>
    public SitesViewModel(MainViewModel main)
    {
        _main = main;
        Reload();
        AddCommand = new RelayCommand(() => Rows.Add(NewRow(new Site())), () => IsIdle);
    }

    /// <summary>The sites being edited, in the order they are written to Apache's config.</summary>
    public ObservableCollection<SiteRow> Rows { get; } = [];

    /// <summary>Adds an empty row.</summary>
    public RelayCommand AddCommand { get; }

    /// <summary>The address that keeps serving htdocs, as a reminder above the list.</summary>
    public string LocalhostNote =>
        Loc.T("Sites.LocalhostKeepsServing", VirtualHosts.MainDocumentRoot(_main.Root));

    /// <summary>True while the sites are being applied; the window's buttons are disabled meanwhile.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                AddCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>The opposite of <see cref="IsBusy"/>, for IsEnabled bindings.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>The status line: progress while applying, then the result or the first problem found.</summary>
    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    /// <summary>Whether Windows trusts the local certificate authority, as a sentence.</summary>
    public string TrustStatus
    {
        get => _trustStatus;
        private set => SetField(ref _trustStatus, value);
    }

    /// <summary>True when the authority exists but isn't trusted yet; shows the Trust button.</summary>
    public bool CanTrust
    {
        get => _canTrust;
        private set => SetField(ref _canTrust, value);
    }

    /// <summary>Reads the rows from the stored sites; edits that were not applied yet are dropped.</summary>
    private void Reload()
    {
        Rows.Clear();
        foreach (Site site in _main.Settings.Sites)
        {
            Rows.Add(NewRow(site));
        }
        Status = "";
        RefreshTrustStatus();
    }

    /// <summary>Removes a row; the change takes effect on Apply.</summary>
    /// <param name="row">A row of <see cref="Rows"/>; a row not in the list is ignored.</param>
    public void Remove(SiteRow row) => Rows.Remove(row);

    /// <summary>Checks the rows and applies them, reporting the outcome in <see cref="Status"/>.</summary>
    /// <returns>A task that completes when the sites are applied or the first problem is shown.</returns>
    public async Task ApplyAsync()
    {
        List<Site> sites = Rows.Select(row => row.ToSite()).ToList();
        if (SiteSetup.FindProblem(sites) is { } problem)
        {
            Status = problem;
            return;
        }

        IsBusy = true;
        try
        {
            SiteSetupResult result = await SiteSetup.ApplyAsync(_main, sites, progress => Status = progress);
            Status = result.Message;
        }
        catch (Exception ex)
        {
            // Applying writes files, runs httpd and restarts Apache, so anything may fail; the window reports it
            // and stays usable instead of crashing the panel.
            _main.Write("sites", ex.Message, LogLevel.Error);
            Status = Loc.T("Sites.ApplyingTheSitesFailed", ex.Message);
        }
        finally
        {
            IsBusy = false;
            RefreshTrustStatus();
        }
    }

    /// <summary>Asks Windows again to trust the local certificate authority.</summary>
    /// <returns>A task that completes when the user has answered Windows' prompt.</returns>
    public async Task TrustAsync()
    {
        IsBusy = true;
        try
        {
            await SiteSetup.TrustAuthorityAsync(_main);
        }
        finally
        {
            IsBusy = false;
            RefreshTrustStatus();
        }
    }

    /// <summary>Opens the settings folder, which holds local-ca.crt for Firefox or other computers.</summary>
    public static void ShowAuthorityFile()
    {
        Directory.CreateDirectory(AppSettings.Folder);
        Shell.Open(AppSettings.Folder);
    }

    /// <summary>Reads whether the authority exists and is trusted, and updates the sentence and the button.</summary>
    private void RefreshTrustStatus()
    {
        if (MockMachine.IsActive)
        {
            bool isMockTrusted = MockMachine.IsAuthorityTrusted;
            TrustStatus = Loc.T(isMockTrusted ? "Sites.WindowsTrustsTheAuthority" : "Sites.WindowsDoesntTrustTheAuthority");
            CanTrust = !isMockTrusted;
            return;
        }

        if (!File.Exists(LocalCertificates.AuthorityPfxPath))
        {
            TrustStatus = Loc.T("Sites.AuthorityIsCreatedFirstTime");
            CanTrust = false;
            return;
        }

        try
        {
            using X509Certificate2 authority = LocalCertificates.LoadOrCreateAuthority();
            bool isTrusted = LocalCertificates.IsTrusted(authority);
            TrustStatus = Loc.T(isTrusted ? "Sites.WindowsTrustsTheAuthority" : "Sites.WindowsDoesntTrustTheAuthority");
            CanTrust = !isTrusted;
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            TrustStatus = Loc.T("Sites.AuthorityCantBeRead", ex.Message);
            CanTrust = false;
        }
    }

    /// <summary>Creates a row bound to the panel's ports and browser.</summary>
    /// <param name="site">The site to copy into the row.</param>
    /// <returns>The new row.</returns>
    private SiteRow NewRow(Site site) =>
        new(
            site,
            _main.Settings.Services,
            () => _main.Settings.Browser,
            () => _main.Settings.Editor,
            _main.Root,
            _phpVersions ??= VersionStore.List(_main.Root, Component.Php));
}
