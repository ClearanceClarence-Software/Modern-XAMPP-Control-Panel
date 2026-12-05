using Avalonia.Controls;
using Avalonia.Interactivity;
using XamppControl.ViewModels;

namespace XamppControl.Views;

/// <summary>
/// The Doctor: the list of checks with their fixes. The caller sets a <see cref="DoctorViewModel"/> as data
/// context.
/// </summary>
public partial class DoctorView : ToolView
{
    /// <summary>Loads the markup.</summary>
    public DoctorView() => InitializeComponent();

    private DoctorViewModel? ViewModel => DataContext as DoctorViewModel;

    /// <inheritdoc />
    public override bool IsBusy => ViewModel is { IsBusy: true };

    /// <summary>Runs the checks.</summary>
    /// <returns>A task that completes when the findings are listed.</returns>
    public override async Task OnShownAsync()
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.CheckAsync();
        }
    }

    private async void Check_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.CheckAsync();
        }
    }

    private async void Fix_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel && sender is Control { DataContext: DoctorRow row })
        {
            await viewModel.FixAsync(row, AskAsync);
        }
    }

    /// <summary>Asks before a fix that changes files.</summary>
    /// <param name="title">The question's heading.</param>
    /// <param name="message">What the step does.</param>
    /// <param name="button">The text of the button that goes ahead.</param>
    /// <returns>True when the user chose to go ahead.</returns>
    private async Task<bool> AskAsync(string title, string message, string button) =>
        await ConfirmWindow.AskAsync(Owner, title, message, button) == ConfirmChoice.Primary;

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
