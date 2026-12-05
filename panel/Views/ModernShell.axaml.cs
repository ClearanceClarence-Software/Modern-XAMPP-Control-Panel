using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using XamppControl.Core;
using XamppControl.ViewModels;

namespace XamppControl.Views;

/// <summary>
/// The Modern layout of the main window: a sidebar, the modules as rows with a switch, and the tools (Sites,
/// Databases, Logs...) as pages beside it. It shares the <see cref="MainViewModel"/> with the Classic layout, and
/// a page is the same <see cref="ToolView"/> the Classic layout shows in a window.
/// </summary>
public partial class ModernShell : UserControl
{
    /// <summary>The page that lists the modules; the one the layout opens with.</summary>
    public const string ModulesPage = "modules";

    // How often the "3 of 6 running" line is brought up to date. The modules are rebuilt whenever the settings
    // change, so asking them on a timer is simpler than following every row.
    private static readonly TimeSpan _summaryInterval = TimeSpan.FromSeconds(1);

    private const double VersionsPageWidth = 760;

    private readonly DispatcherTimer _summaryTimer;
    private MainViewModel? _subscribed;
    private ToolView? _page;
    private string _pageName = ModulesPage;

    /// <summary>Loads the markup, shows the logo and starts following the log and the running modules.</summary>
    public ModernShell()
    {
        InitializeComponent();
        if (AppIcon.LoadLogo() is { } logo)
        {
            Logo.Source = logo;
            Logo.IsVisible = true;
            LogoFallback.IsVisible = false;
        }

        _summaryTimer = new DispatcherTimer { Interval = _summaryInterval };
        _summaryTimer.Tick += (_, _) => UpdateSummary();
        DataContextChanged += (_, _) => Subscribe();
        Loc.Changed += OnLanguageChanged;
    }

    /// <summary>True while the open page is in the middle of something; the main window then stays open.</summary>
    public bool IsPageBusy => _page is { IsBusy: true };

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private MainWindow? Main => TopLevel.GetTopLevel(this) as MainWindow;

    /// <summary>Shows a page, or the modules.</summary>
    /// <param name="name">
    /// The page's name, as the sidebar entries carry it in their Tag: "sites", "cms", "databases", "logs", "ports",
    /// "doctor", "php", "versions" or "extras". <see cref="ModulesPage"/> and unknown names show the modules.
    /// </param>
    /// <returns>
    /// A task that completes when the page has loaded. Nothing changes while the open page is busy; a note beside
    /// its title says so.
    /// </returns>
    public async Task NavigateAsync(string name)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }
        if (IsPageBusy)
        {
            BusyNote.IsVisible = true;
            return;
        }
        if (name == _pageName)
        {
            return;
        }

        await LeavePageAsync(viewModel);
        ToolView? page = CreatePage(name, viewModel);
        _page = page;
        _pageName = page is null ? ModulesPage : name;
        PageHost.Content = page;
        PageTitle.Text = TitleFor(_pageName);
        PageArea.IsVisible = page is not null;
        ModulesArea.IsVisible = page is null;
        MarkChosenEntry();
        if (page is not null)
        {
            await page.OnShownAsync();
        }
    }

    /// <summary>Lets go of the open page, for when the layout is switched back to Classic.</summary>
    public void Release()
    {
        _page?.OnHidden();
        _page = null;
        PageHost.Content = null;
        _summaryTimer.Stop();
        Loc.Changed -= OnLanguageChanged;
        if (_subscribed is not null)
        {
            _subscribed.Log.CollectionChanged -= OnLogChanged;
            _subscribed = null;
        }
    }

    /// <summary>Starts the running-modules line when the layout comes on screen.</summary>
    /// <param name="e">Carries the visual root.</param>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateSummary();
        _summaryTimer.Start();
    }

    /// <summary>Stops the timer when the layout leaves the screen.</summary>
    /// <param name="e">Carries the visual root.</param>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _summaryTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private static ToolView? CreatePage(string name, MainViewModel viewModel) => name switch
    {
        "sites" => new SitesView { DataContext = new SitesViewModel(viewModel) },
        "cms" => new CmsView { DataContext = new CmsViewModel(viewModel) },
        "databases" => new DatabasesView { DataContext = new DatabasesViewModel(viewModel) },
        "logs" => new LogViewerView { DataContext = new LogViewerViewModel(viewModel) },
        "ports" => new NetstatView { DataContext = new NetstatViewModel(viewModel) },
        "extras" => new ExtrasView
        {
            DataContext = new ExtrasViewModel(viewModel),
            MaxWidth = VersionsPageWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
        },
        "doctor" => new DoctorView { DataContext = new DoctorViewModel(viewModel) },
        "php" => new PhpSettingsView { DataContext = new PhpSettingsViewModel(viewModel) },

        // Versions is a narrow column of cards; stretched over the whole page they would be mostly empty.
        "versions" => new UpdatesView
        {
            DataContext = new UpdatesViewModel(viewModel),
            MaxWidth = VersionsPageWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
        },
        _ => null,
    };

    /// <summary>The heading of a page, in the current language.</summary>
    /// <param name="name">The page's name.</param>
    /// <returns>The same words as the page's sidebar entry.</returns>
    private static string TitleFor(string name) => name switch
    {
        "sites" => Loc.T("Main.Sites"),
        "cms" => Loc.T("Main.Cms"),
        "databases" => Loc.T("Common.Databases"),
        "logs" => Loc.T("Main.Logs"),
        "ports" => Loc.T("Modern.Ports"),
        "extras" => Loc.T("Extras.Title"),
        "doctor" => Loc.T("Main.Doctor"),
        "php" => Loc.T("Modern.Php"),
        "versions" => Loc.T("Common.Versions"),
        _ => Loc.T("Modern.Modules"),
    };

    /// <summary>
    /// Stops the open page and brings the update notices up to date after the pages that change them.
    /// </summary>
    /// <param name="viewModel">The panel.</param>
    /// <returns>A task that completes when the notices are current.</returns>
    private async Task LeavePageAsync(MainViewModel viewModel)
    {
        ToolView? left = _page;
        BusyNote.IsVisible = false;
        left?.OnHidden();
        _page = null;
        if (left is PhpSettingsView or UpdatesView)
        {
            viewModel.RefreshComponentUpdates();
        }
        if (left is UpdatesView)
        {
            // A switch to another PHP or MariaDB branch needs the feeds asked again, about the branch active now.
            await viewModel.CheckForComponentUpdatesAsync(isQuiet: true);
        }
    }

    private void MarkChosenEntry()
    {
        foreach (Button entry in NavList.Children.OfType<Button>())
        {
            entry.Classes.Set("sel", entry.Tag is string page && page == _pageName);
        }
    }

    /// <summary>Follows the log of the current view model, so new lines scroll into view.</summary>
    private void Subscribe()
    {
        if (_subscribed is not null)
        {
            _subscribed.Log.CollectionChanged -= OnLogChanged;
        }

        _subscribed = ViewModel;
        if (_subscribed is not null)
        {
            _subscribed.Log.CollectionChanged += OnLogChanged;
        }
        UpdateSummary();
    }

    private void OnLanguageChanged()
    {
        PageTitle.Text = TitleFor(_pageName);
        UpdateSummary();
    }

    /// <summary>Writes how many modules run under the sidebar.</summary>
    private void UpdateSummary()
    {
        if (ViewModel is { } viewModel)
        {
            int running = viewModel.Modules.Count(module => module.IsRunning);
            RunningText.Text = Loc.T("Modern.RunningOf", running, viewModel.Modules.Count);
        }
    }

    /// <summary>Scrolls the panel log to a line that was just added.</summary>
    /// <param name="sender">The log.</param>
    /// <param name="e">Says what changed; only additions scroll.</param>
    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || ViewModel is not { Log.Count: > 0 } viewModel)
        {
            return;
        }

        LogEntry newestEntry = viewModel.Log[^1];

        // Background priority lets the list handle the added item before it is asked to scroll to it.
        Dispatcher.UIThread.Post(() => LogList.ScrollIntoView(newestEntry), DispatcherPriority.Background);
    }

    private async void Nav_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page })
        {
            await NavigateAsync(page);
        }
    }

    // Settings stay a dialog: its changes apply together on Save, and Cancel drops them.
    private async void Settings_Click(object? sender, RoutedEventArgs e)
    {
        if (IsPageBusy)
        {
            BusyNote.IsVisible = true;
        }
        else if (Main is { } main)
        {
            await main.OpenSettingsAsync();
        }
    }

    private async void About_Click(object? sender, RoutedEventArgs e)
    {
        if (Main is { } main)
        {
            await main.OpenAboutAsync();
        }
    }

    private async void AppUpdate_Click(object? sender, RoutedEventArgs e)
    {
        if (Main is { } main)
        {
            await main.OpenAppUpdateAsync();
        }
    }

    private void Theme_Click(object? sender, RoutedEventArgs e) => Main?.ToggleTheme();

    private void Quit_Click(object? sender, RoutedEventArgs e) => Main?.Close();

    private async void ChangeRoot_Click(object? sender, RoutedEventArgs e)
    {
        if (Main is { } main)
        {
            await main.PickRootAsync(isXamppMissing: false);
        }
    }

    private void DownloadXampp_Click(object? sender, RoutedEventArgs e) => MainWindow.OpenXamppDownload(ViewModel);

    private async void StartAll_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.StartAllAsync();
        }
    }

    private async void StopAll_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.StopAllAsync();
        }
    }

    // The "↑ 8.5.13" on a module row: straight to the page that installs it.
    private async void UpdateHint_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel && (sender as Control)?.DataContext is ModuleViewModel module)
        {
            bool isInPhp = viewModel.ComponentUpdateFor(module.Name) is { IsInPhpWindow: true };
            await NavigateAsync(isInPhp ? "php" : "versions");
        }
    }

    private async void CopySelected_Click(object? sender, RoutedEventArgs e)
    {
        IEnumerable<string> lines = LogList.SelectedItems?.OfType<LogEntry>().Select(entry => entry.ToString()) ?? [];
        await CopyAsync(string.Join(Environment.NewLine, lines));
    }

    private async void CopyAll_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await CopyAsync(string.Join(Environment.NewLine, viewModel.Log.Select(entry => entry.ToString())));
        }
    }

    private Task CopyAsync(string text) => Main is { } main ? main.CopyAsync(text) : Task.CompletedTask;
}
