using Avalonia.Controls;
using Avalonia.Interactivity;
using XamppControl.Core;
using XamppControl.ViewModels;

namespace XamppControl.Views;

/// <summary>Edits php.ini through the <see cref="PhpSettingsViewModel"/> set as data context.</summary>
public partial class PhpSettingsView : ToolView
{
    /// <summary>Loads the markup.</summary>
    public PhpSettingsView() => InitializeComponent();

    private PhpSettingsViewModel? ViewModel => DataContext as PhpSettingsViewModel;

    /// <inheritdoc />
    public override bool IsBusy => ViewModel is { IsBusy: true };

    /// <summary>Asks whether a newer Xdebug exists for the active PHP.</summary>
    /// <returns>A task that completes when the answer is shown.</returns>
    public override async Task OnShownAsync()
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.CheckXdebugUpdateAsync();
        }
    }

    private void OpenIni_Click(object? sender, RoutedEventArgs e) => ViewModel?.OpenIni();

    private async void PhpInfo_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.OpenPhpInfoAsync(ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);
        }
    }

    private async void Xdebug_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.XdebugActionAsync();
        }
    }

    private async void XdebugUpdate_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.UpdateXdebugAsync();
        }
    }

    private async void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.SaveAsync();
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
