using System.Collections.ObjectModel;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.Php;
using XamppControl.Updates;

namespace XamppControl.ViewModels;

/// <summary>One extra in the Extras list: what it is, whether it is installed, and its button.</summary>
/// <param name="kind">The extra.</param>
public sealed class ExtraRow(ExtraKind kind) : ObservableObject
{
    private string? _version;
    private string? _latest;

    /// <summary>The extra.</summary>
    public ExtraKind Kind { get; } = kind;

    /// <summary>Its name, e.g. "Composer".</summary>
    public string Name => ExtraTools.NameOf(Kind);

    /// <summary>True for a PHP extension; false for a command-line tool.</summary>
    public bool IsExtension => ExtraTools.IsExtension(Kind);

    /// <summary>What it is for, in a sentence.</summary>
    public string Description => Kind switch
    {
        ExtraKind.Composer => Loc.T("Extras.ComposerNote"),
        ExtraKind.WpCli => Loc.T("Extras.WpCliNote"),
        ExtraKind.Cloudflared => Loc.T("Extras.CloudflaredNote"),
        ExtraKind.Imagick => Loc.T("Extras.ImagickNote"),
        ExtraKind.Apcu => Loc.T("Extras.ApcuNote"),
        ExtraKind.Redis => Loc.T("Extras.RedisNote"),
        _ => Loc.T("Extras.NodeNote"),
    };

    /// <summary>The installed version; "?" when it isn't recorded; null when the extra isn't installed.</summary>
    public string? Version
    {
        get => _version;
        set
        {
            if (SetField(ref _version, value))
            {
                OnPropertyChanged(nameof(IsInstalled));
                OnPropertyChanged(nameof(State));
                OnPropertyChanged(nameof(ActionLabel));
                OnPropertyChanged(nameof(HasUpdate));
            }
        }
    }

    /// <summary>The newest version the tool's site offers; null until it has answered.</summary>
    public string? Latest
    {
        get => _latest;
        set
        {
            if (SetField(ref _latest, value))
            {
                OnPropertyChanged(nameof(State));
                OnPropertyChanged(nameof(ActionLabel));
                OnPropertyChanged(nameof(HasUpdate));
            }
        }
    }

    /// <summary>True when the extra is installed; its state label is green.</summary>
    public bool IsInstalled => Version is not null;

    /// <summary>True when the site offers a newer version than the installed one; the button turns orange.</summary>
    public bool HasUpdate =>
        Version is not null and not "?"
        && Latest is not null
        && VersionUtil.Parse(Latest) > VersionUtil.Parse(Version);

    /// <summary>True when the installed version is known to be the newest.</summary>
    private bool IsCurrent => Version is not null and not "?" && Latest is not null && !HasUpdate;

    /// <summary>
    /// "Installed: 2.8.12 · run: composer", followed by "you have the newest" or "2.9.0 is available" once the
    /// tool's site has answered; or "Not installed".
    /// </summary>
    public string State
    {
        get
        {
            if (Version is null)
            {
                return Loc.T("Extras.NotInstalled");
            }

            string installed;
            if (ExtraTools.IsExtension(Kind))
            {
                // An extension is no command: what matters is that php.ini loads it.
                installed = Loc.T("Extras.ExtensionInstalled", Version == "?" ? "" : Version);
            }
            else if (Version == "?")
            {
                installed = Loc.T("Extras.InstalledNoVersion", ExtraTools.CommandOf(Kind));
            }
            else
            {
                installed = Loc.T("Extras.Installed", Version, ExtraTools.CommandOf(Kind));
            }

            if (HasUpdate)
            {
                return $"{installed}   ·   {Loc.T("Extras.NewerAvailable", Latest ?? "")}";
            }
            return IsCurrent ? $"{installed}   ·   {Loc.T("Extras.IsNewest")}" : installed;
        }
    }

    /// <summary>
    /// The button: "Install"; "Update to x" when a newer version is out; "Reinstall" when the installed one is
    /// the newest; "Get the newest" while the site has not answered.
    /// </summary>
    public string ActionLabel
    {
        get
        {
            if (!IsInstalled)
            {
                return Loc.T("Extras.Install");
            }
            if (HasUpdate)
            {
                return Loc.T("Updates.UpdateTo", Latest ?? "");
            }
            return Loc.T(IsCurrent ? "Updates.Reinstall" : "Extras.GetNewest");
        }
    }
}

/// <summary>
/// The Extras: Composer, WP-CLI and Node.js, installed into the XAMPP folder and put on the path of the
/// terminals the panel opens.
/// </summary>
public sealed class ExtrasViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private string _status = "";
    private bool _isBusy;
    private bool _isProgressIndeterminate;
    private double _progress;

    /// <summary>Lists the extras with what is installed.</summary>
    /// <param name="main">The panel: its XAMPP folder and log.</param>
    public ExtrasViewModel(MainViewModel main)
    {
        _main = main;
        foreach (ExtraKind kind in ExtraTools.All)
        {
            var row = new ExtraRow(kind) { Version = ExtraTools.InstalledVersion(main.Root, kind) };
            (ExtraTools.IsExtension(kind) ? Extensions : Tools).Add(row);
        }
    }

    /// <summary>The command-line tools: Composer, WP-CLI, Node.js and Cloudflare Tunnel.</summary>
    public ObservableCollection<ExtraRow> Tools { get; } = [];

    /// <summary>The PHP extensions: Imagick, APCu and Redis.</summary>
    public ObservableCollection<ExtraRow> Extensions { get; } = [];

    /// <summary>Where the extras are installed, for the note under the list.</summary>
    public string FolderNote => Loc.T("Extras.FolderNote", MockMachine.Pretty(Path.Combine(_main.Root, "tools")));

    /// <summary>What is being done, or how the last install ended.</summary>
    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    /// <summary>True while an extra is downloaded and installed; the buttons are off.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
            }
        }
    }

    /// <summary>True when nothing is being installed.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>The download's progress, 0 to 100.</summary>
    public double Progress
    {
        get => _progress;
        private set => SetField(ref _progress, value);
    }

    /// <summary>True while the download's size is unknown; the bar then runs without an end.</summary>
    public bool IsProgressIndeterminate
    {
        get => _isProgressIndeterminate;
        private set => SetField(ref _isProgressIndeterminate, value);
    }

    /// <summary>
    /// Asks each tool's site for its newest version, so a row says whether the installed one is current. A site
    /// that does not answer leaves its row as it is.
    /// </summary>
    /// <returns>A task that completes when every site has answered or failed.</returns>
    public Task CheckAsync() => Task.WhenAll(Tools.Concat(Extensions).Select(CheckRowAsync));

    /// <summary>
    /// Removes an extra. A tool's folder is deleted. An extension is switched off in php.ini first, the web
    /// server is restarted so PHP lets go of the file, and then the file is deleted.
    /// </summary>
    /// <param name="row">The installed extra.</param>
    /// <returns>A task that completes when the extra is gone or the reason it is not is shown.</returns>
    public async Task RemoveAsync(ExtraRow row)
    {
        if (IsBusy || !row.IsInstalled)
        {
            return;
        }

        IsBusy = true;
        IsProgressIndeterminate = true;
        try
        {
            if (ExtraTools.PackageOf(row.Kind) is { } package)
            {
                if (!MockMachine.IsActive && PeclInstaller.SwitchOff(_main.Root, package))
                {
                    _main.Write("extras", $"php.ini: {row.Name} is switched off (the file before is php.ini.bak).");
                }
                await RestartWebServerAsync();
                await Task.Run(() => ExtraTools.RemoveExtensionFiles(_main.Root, row.Kind));
            }
            else
            {
                await Task.Run(() => ExtraTools.RemoveTool(_main.Root, row.Kind));
            }

            if (!MockMachine.IsActive)
            {
                row.Version = ExtraTools.InstalledVersion(_main.Root, row.Kind);
            }
            Status = Loc.T("Extras.Removed", row.Name);
            _main.Write("extras", $"{row.Name} was removed.", LogLevel.Ok);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file still in use: a terminal running the tool, or a PHP that has the extension loaded.
            _main.Write("extras", $"Removing {row.Name} failed: {ex.Message}", LogLevel.Error);
            row.Version = ExtraTools.InstalledVersion(_main.Root, row.Kind);
            Status = Loc.T("Extras.RemoveFailed", row.Name, ex.Message);
        }
        finally
        {
            IsBusy = false;
            IsProgressIndeterminate = false;
        }
    }

    /// <summary>Restarts Apache or nginx, whichever runs, so PHP reads php.ini again.</summary>
    private async Task RestartWebServerAsync()
    {
        if (_main.FindModule("Apache") is { IsRunning: true } apache)
        {
            Status = Loc.T("Common.RestartingApache");
            await apache.RestartForConfigChangeAsync();
        }
        if (_main.FindModule(NginxDriver.Name) is { IsRunning: true } nginx)
        {
            await nginx.RestartForConfigChangeAsync();
        }
    }

    /// <summary>The php.ini line that loads an extension, to tell the user where the change is.</summary>
    /// <param name="kind">An extension.</param>
    /// <returns>The line number, counted from 1; 0 when php.ini cannot be read or does not load it.</returns>
    private int IniLineOf(ExtraKind kind)
    {
        try
        {
            string iniPath = Path.Combine(_main.Root, "php", "php.ini");
            return ExtraTools.PackageOf(kind) is { } package && File.Exists(iniPath)
                ? PhpIni.Load(iniPath).LineNumberOf(package)
                : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only the hint about the line is lost.
            return 0;
        }
    }

    private async Task CheckRowAsync(ExtraRow row)
    {
        try
        {
            row.Latest = await ExtraTools.LatestVersionAsync(_main.Root, row.Kind);
        }
        catch (Exception)
        {
            // A version check: without an answer the button keeps saying "Get the newest", which still works.
            row.Latest = null;
        }
    }

    /// <summary>Downloads and installs an extra, or replaces it with the newest version.</summary>
    /// <param name="row">The extra's row.</param>
    /// <returns>A task that completes when the row shows the result.</returns>
    public async Task InstallAsync(ExtraRow row)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            string version = await ExtraTools.InstallAsync(_main, row.Kind, line => Status = line, ShowProgress);
            if (MockMachine.IsActive)
            {
                // The pretend PC downloads nothing; the bar ran, and the list stays as it was.
                Status = "";
                return;
            }

            row.Version = version;
            if (ExtraTools.IsExtension(row.Kind))
            {
                // PHP inside Apache only sees a new extension after a restart.
                if (_main.FindModule("Apache") is { IsRunning: true } apache)
                {
                    Status = Loc.T("Common.RestartingApache");
                    await apache.RestartForConfigChangeAsync();
                }
                if (_main.FindModule(NginxDriver.Name) is { IsRunning: true } nginx)
                {
                    await nginx.RestartForConfigChangeAsync();
                }
                int line = IniLineOf(row.Kind);
                Status = line > 0
                    ? Loc.T("Extras.ExtensionDoneAt", row.Name, version, line)
                    : Loc.T("Extras.ExtensionDone", row.Name, version);
                if (line > 0)
                {
                    _main.Write(
                        "extras",
                        $"php.ini: line {line} loads {row.Name} (the file before the change is php.ini.bak).");
                }
                return;
            }
            Status = Loc.T("Extras.Done", row.Name, version);
        }
        catch (Exception ex) when (ex is HttpRequestException
                                       or OperationCanceledException
                                       or IOException
                                       or UnauthorizedAccessException
                                       or InvalidOperationException
                                       or System.Text.Json.JsonException
                                       or InvalidDataException)
        {
            // Offline, a feed in another shape, a file of the old version in use: the old install is still there
            // or the folder is incomplete; the row is read again so it shows which.
            _main.Write("extras", $"Installing {row.Name} failed: {ex.Message}", LogLevel.Error);
            row.Version = ExtraTools.InstalledVersion(_main.Root, row.Kind);
            Status = Loc.T("Extras.Failed", row.Name, ex.Message);
        }
        finally
        {
            Progress = 0;
            IsProgressIndeterminate = false;
            IsBusy = false;
        }
    }

    private void ShowProgress(double? fraction)
    {
        IsProgressIndeterminate = fraction is null;
        Progress = (fraction ?? 0) * 100;
    }
}
