using System.Collections.ObjectModel;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.Updates;

namespace XamppControl.ViewModels;

/// <summary>One extra in the Extras list: what it is, whether it is installed, and its button.</summary>
/// <param name="kind">The extra.</param>
public sealed class ExtraRow(ExtraKind kind) : ObservableObject
{
    private string? _version;

    /// <summary>The extra.</summary>
    public ExtraKind Kind { get; } = kind;

    /// <summary>Its name, e.g. "Composer".</summary>
    public string Name => ExtraTools.NameOf(Kind);

    /// <summary>What it is for, in a sentence.</summary>
    public string Description => Kind switch
    {
        ExtraKind.Composer => Loc.T("Extras.ComposerNote"),
        ExtraKind.WpCli => Loc.T("Extras.WpCliNote"),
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
            }
        }
    }

    /// <summary>True when the extra is installed; its state label is green.</summary>
    public bool IsInstalled => Version is not null;

    /// <summary>"Installed 2.8.12 · run: composer", or "Not installed".</summary>
    public string State => Version switch
    {
        null => Loc.T("Extras.NotInstalled"),
        "?" => Loc.T("Extras.InstalledNoVersion", ExtraTools.CommandOf(Kind)),
        _ => Loc.T("Extras.Installed", Version, ExtraTools.CommandOf(Kind)),
    };

    /// <summary>The button's text: "Install", or "Get the newest" once installed.</summary>
    public string ActionLabel => Loc.T(IsInstalled ? "Extras.GetNewest" : "Extras.Install");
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
            Rows.Add(new ExtraRow(kind) { Version = ExtraTools.InstalledVersion(main.Root, kind) });
        }
    }

    /// <summary>The extras, in a fixed order.</summary>
    public ObservableCollection<ExtraRow> Rows { get; } = [];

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
