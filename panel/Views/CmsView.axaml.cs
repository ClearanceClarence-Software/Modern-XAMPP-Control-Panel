using Avalonia.Controls;
using Avalonia.Interactivity;
using XamppControl.Cms;
using XamppControl.Core;
using XamppControl.ViewModels;

namespace XamppControl.Views;

/// <summary>
/// Lists the local sites that run a content management system and opens the New WordPress site window. The caller
/// sets a <see cref="CmsViewModel"/> as data context.
/// </summary>
public partial class CmsView : ToolView
{
    /// <summary>Loads the markup.</summary>
    public CmsView() => InitializeComponent();

    private CmsViewModel? ViewModel => DataContext as CmsViewModel;

    /// <inheritdoc />
    public override bool IsBusy => ViewModel is { IsBusy: true };

    private async void NewSite_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var newSite = new NewCmsSiteViewModel(viewModel.Main);
        await new NewCmsSiteWindow { DataContext = newSite }.ShowDialog(Owner);
        if (newSite.HasInstalled)
        {
            viewModel.Reload();
        }
    }

    private async void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel || sender is not Control { DataContext: SiteRow row })
        {
            return;
        }

        // The question names everything that goes, read from the site itself, before anything is touched.
        (CmsRemoval removal, string question) = viewModel.DescribeDelete(row);
        ConfirmChoice choice = await ConfirmWindow.AskAsync(
            Owner,
            Loc.T("Cms.DeleteTitle", removal.Host),
            question,
            Loc.T("Cms.DeleteButton", removal.Host));
        if (choice == ConfirmChoice.Primary)
        {
            await viewModel.DeleteAsync(removal);
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
