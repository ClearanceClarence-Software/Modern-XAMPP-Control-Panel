using Avalonia.Controls;
using Avalonia.Interactivity;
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

    private async void Install_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel && sender is Control { DataContext: ExtraRow row })
        {
            await viewModel.InstallAsync(row);
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
