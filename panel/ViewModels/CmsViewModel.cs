using System.Collections.ObjectModel;
using System.Text;
using XamppControl.Cms;
using XamppControl.Core;

namespace XamppControl.ViewModels;

/// <summary>
/// The CMS window: the local sites that run a content management system, and the way to set up a new one.
/// It knows WordPress, Joomla and Drupal.
/// </summary>
public sealed class CmsViewModel : ObservableObject
{
    private string _summary = "";
    private string _status = "";
    private bool _isBusy;

    /// <summary>Lists the sites whose folder holds a system the panel knows.</summary>
    /// <param name="main">The panel; supplies the sites, the settings and the XAMPP folder.</param>
    public CmsViewModel(MainViewModel main)
    {
        Main = main;
        Reload();
    }

    /// <summary>The panel, for the New WordPress site window opened from here.</summary>
    public MainViewModel Main { get; }

    /// <summary>The sites that run a system, in the order of the Sites window.</summary>
    public ObservableCollection<SiteRow> Sites { get; } = [];

    /// <summary>True when no site runs a system yet; a note shows where the list would be.</summary>
    public bool IsEmpty => Sites.Count == 0;

    /// <summary>The line at the bottom: "2 WordPress sites"; empty without any.</summary>
    public string Summary
    {
        get => _summary;
        private set => SetField(ref _summary, value);
    }

    /// <summary>True while a site is being deleted; the window's buttons are disabled meanwhile.</summary>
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

    /// <summary>The opposite of <see cref="IsBusy"/>, for IsEnabled bindings.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>
    /// The line at the bottom left: a hint while nothing happened, then progress and the last result.
    /// </summary>
    public string Status
    {
        get => _status.Length > 0 ? _status : Loc.T("Cms.Note");
        private set => SetField(ref _status, value);
    }

    /// <summary>Reads from a site what deleting it would remove, and says it in words for the question.</summary>
    /// <param name="row">A row of <see cref="Sites"/>.</param>
    /// <returns>What to remove, and the text that tells the user exactly that.</returns>
    public (CmsRemoval Removal, string Question) DescribeDelete(SiteRow row)
    {
        CmsRemoval removal = CmsRemover.Plan(Main.Root, row.ToSite());
        var question = new StringBuilder();
        question.AppendLine(Loc.T("Cms.DeleteIntro"));
        question.AppendLine();
        question.AppendLine(removal.CanDeleteFolder
            ? Loc.T("Cms.DeleteFolderLine", MockMachine.Pretty(removal.Folder))
            : Loc.T("Cms.DeleteFolderKeptLine", MockMachine.Pretty(removal.Folder)));
        if (removal.Database is { } database)
        {
            question.AppendLine(Loc.T("Cms.DeleteDatabaseLine", database));
        }
        if (removal.DatabaseUser is { } user)
        {
            question.AppendLine(Loc.T("Cms.DeleteUserLine", user));
        }
        question.AppendLine(Loc.T("Cms.DeleteAddressLine", removal.Host));
        question.AppendLine();
        question.Append(Loc.T("Cms.DeleteNoUndo"));
        return (removal, question.ToString());
    }

    /// <summary>Deletes a site after the user said yes, and reads the list again.</summary>
    /// <param name="removal">What to remove, from <see cref="DescribeDelete"/>.</param>
    /// <returns>A task that completes when the site is gone or the status line says what stopped it.</returns>
    public async Task DeleteAsync(CmsRemoval removal)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            CmsRemovalResult result =
                await CmsRemover.RemoveAsync(Main, removal, progress => Status = progress);
            if (MockMachine.IsActive)
            {
                // Nothing is deleted on the pretend PC; the row leaves the list so the window shows the result.
                if (Sites.FirstOrDefault(row => row.Host == removal.Host) is { } gone)
                {
                    Sites.Remove(gone);
                }
                UpdateSummary();
            }
            else
            {
                Reload();
            }
            Status = result.DumpFile is { } dump
                ? result.Message + " " + Loc.T("Cms.CopySavedTo", dump)
                : result.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Reads the list again from the panel's sites; called after a new site was set up.</summary>
    public void Reload()
    {
        Sites.Clear();
        foreach (Site site in Main.Settings.Sites)
        {
            var row = new SiteRow(
                site,
                Main.Settings.Services,
                () => Main.Settings.Browser,
                () => Main.Settings.Editor,
                Main.Root);
            if (row.IsCms)
            {
                Sites.Add(row);
            }
        }
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        Summary = IsEmpty ? "" : Loc.Plural("Cms.Summary", Sites.Count);
        OnPropertyChanged(nameof(IsEmpty));
    }
}
