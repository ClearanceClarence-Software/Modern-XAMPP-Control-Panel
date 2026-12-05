using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using XamppControl.Core;
using XamppControl.ViewModels;

namespace XamppControl.Views;

/// <summary>
/// Lists the databases with the chosen one's details and actions beside the list; the caller sets a
/// <see cref="DatabasesViewModel"/> as data context.
/// </summary>
public partial class DatabasesView : ToolView
{
    /// <summary>Loads the markup.</summary>
    public DatabasesView() => InitializeComponent();

    private DatabasesViewModel? ViewModel => DataContext as DatabasesViewModel;

    /// <inheritdoc />
    public override bool IsBusy => ViewModel is { IsBusy: true };

    /// <inheritdoc />
    public override async Task OnShownAsync()
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.RefreshAsync();
        }
    }

    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { Selected: { } database } viewModel)
        {
            await viewModel.ExportAsync(database);
        }
    }

    private async void ImportInto_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { Selected: { } database } viewModel)
        {
            return;
        }

        if (await PickSqlAsync(Loc.T("Databases.ChooseSqlFileToImportInto", database.Name)) is { } sqlFile)
        {
            await viewModel.ImportAsync(database.Name, sqlFile);
        }
    }

    private async void Import_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        if (await PickSqlAsync(Loc.T("Databases.ChooseSqlFileToImport")) is { } sqlFile)
        {
            await viewModel.ImportAsync(DatabasesViewModel.DatabaseNameFor(sqlFile), sqlFile);
        }
    }

    private async void Drop_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { Selected: { } database } viewModel)
        {
            await viewModel.DropAsync(database);
        }
    }

    private async void PhpMyAdmin_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { Selected: { } database } viewModel)
        {
            await viewModel.OpenInPhpMyAdminAsync(database, () => ConfirmWindow.AskToStartApacheAsync(Owner));
        }
    }

    /// <summary>Asks for one .sql file, starting in the dump folder.</summary>
    /// <param name="title">The picker's title bar text.</param>
    /// <returns>The chosen file's local path; null when the picker is canceled.</returns>
    private async Task<string?> PickSqlAsync(string title)
    {
        IStorageFolder? start = ViewModel is { } viewModel && Directory.Exists(viewModel.DumpFolder)
            ? await StorageProvider.TryGetFolderFromPathAsync(viewModel.DumpFolder)
            : null;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = start,
            FileTypeFilter = [new FilePickerFileType(Loc.T("Databases.SqlDumps")) { Patterns = ["*.sql"] }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }
}
