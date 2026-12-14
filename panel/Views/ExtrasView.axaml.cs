using Avalonia.Controls;
using Avalonia.Interactivity;
using XamppControl.Core;
using XamppControl.ViewModels;

namespace XamppControl.Views;

/// <summary>
/// The Extras: Composer, WP-CLI and Node.js with their install buttons. The caller sets an
/// <see cref="ExtrasViewModel"/> as data context.
/// </summary>
public partial class ExtrasView : ToolView
{
    /// <summary>Loads the markup.</summary>
    public ExtrasView() => InitializeComponent();

    private ExtrasViewModel? ViewModel => DataContext as ExtrasViewModel;

    /// <inheritdoc />
    public override bool IsBusy => ViewModel is { IsBusy: true };

    /// <summary>Looks up the newest version of each tool when the view appears.</summary>
    /// <returns>A task that completes when the rows say whether they are current.</returns>
    public override async Task OnShownAsync()
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.CheckAsync();
        }
    }

    private async void Install_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel && sender is Control { DataContext: ExtraRow row })
        {
            await viewModel.InstallAsync(row);
        }
    }

    private async void Remove_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel || sender is not Control { DataContext: ExtraRow row })
        {
            return;
        }

        string message = Loc.T(row.IsExtension ? "Extras.RemoveExtensionMessage" : "Extras.RemoveToolMessage", row.Name);
        ConfirmChoice choice = await ConfirmWindow.AskAsync(
            Owner, Loc.T("Extras.RemoveTitle", row.Name), message, Loc.T("Extras.Remove"));
        if (choice == ConfirmChoice.Primary)
        {
            await viewModel.RemoveAsync(row);
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
