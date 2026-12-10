using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using XamppControl.Core;
using XamppControl.ViewModels;

namespace XamppControl.Views;

/// <summary>
/// Sets up a new WordPress site: a form, the steps as they run, and the logins when it is done. The caller sets a
/// <see cref="NewCmsSiteViewModel"/> as data context.
/// </summary>
public partial class NewCmsSiteWindow : Window
{
    /// <summary>Sets up the window, loads the version list when it opens, and blocks closing mid-install.</summary>
    public NewCmsSiteWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);

        Opened += async (_, _) =>
        {
            NameBox.Focus();
            if (ViewModel is { Releases.Count: 0 } viewModel)
            {
                await viewModel.LoadAsync();
            }
        };

        // Closing halfway would leave a database without a site, or a site without its address.
        Closing += (_, closingArgs) =>
        {
            if (ViewModel is { IsRunning: true })
            {
                closingArgs.Cancel = true;
            }
        };
    }

    private NewCmsSiteViewModel? ViewModel => DataContext as NewCmsSiteViewModel;

    /// <summary>Opens the version list; the screenshot tool calls this for the scene that shows it.</summary>
    internal void OpenVersionList() => VersionBox.IsDropDownOpen = true;

    private async void Browse_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Loc.T("NewSite.ChooseFolder"),
            AllowMultiple = false,
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            viewModel.Folder = path;
        }
    }

    private void NewPassword_Click(object? sender, RoutedEventArgs e) => ViewModel?.NewAdminPassword();

    private async void CopyPassword_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await CopyAsync(viewModel.AdminPassword);
        }
    }

    private async void CopyLogins_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await CopyAsync(viewModel.LoginsAsText());
        }
    }

    private async Task CopyAsync(string text)
    {
        if (Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    private async void Install_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.InstallAsync();
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => ViewModel?.Cancel();

    private void Back_Click(object? sender, RoutedEventArgs e) => ViewModel?.BackToForm();

    private void ShowPassword_Click(object? sender, RoutedEventArgs e) => ViewModel?.ToggleDatabasePassword();

    private void OpenAdmin_Click(object? sender, RoutedEventArgs e) => ViewModel?.OpenAdmin();

    private void OpenSite_Click(object? sender, RoutedEventArgs e) => ViewModel?.OpenSite();

    private void OpenEditor_Click(object? sender, RoutedEventArgs e) => ViewModel?.OpenEditor();

    private void OpenFolder_Click(object? sender, RoutedEventArgs e) => ViewModel?.OpenFolder();

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
