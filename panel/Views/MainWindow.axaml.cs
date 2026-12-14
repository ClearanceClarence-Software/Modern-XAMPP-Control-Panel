using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using XamppControl.Core;
using XamppControl.Modules;
using XamppControl.ViewModels;

namespace XamppControl.Views;

/// <summary>
/// The control panel's main window: the module rows, the toolbar and the log, bound to a <see cref="MainViewModel"/>.
/// </summary>
public partial class MainWindow : Window
{
    // Window widths per layout: Modern shows the tool windows' content beside a sidebar, so it needs more room.
    private const double ClassicMinWidth = 900;
    private const double ModernMinWidth = 1180;
    private const double ModernWidth = 1280;

    private MainViewModel? _subscribedViewModel;
    private bool _isClosingConfirmed;
    private bool _isUpdateWindowOpen;
    private bool _isClosingInProgress;
    private ModernShell? _shell;

    /// <summary>Sets up the title, icon and logo, and asks for the XAMPP folder on open when none is found.</summary>
    public MainWindow()
    {
        InitializeComponent();

        Title = BuildInfo.WindowTitle;
        AppIcon.Apply(this);

        DataContextChanged += (_, _) => Subscribe();
        ActualThemeVariantChanged += (_, _) => UpdateThemeToggle();
        UpdateThemeToggle();
        Loc.Changed += OnLanguageChanged;

        Opened += async (_, _) =>
        {
            // Started minimized with minimize to tray on: go straight to the tray.
            bool startsInTray = WindowState == WindowState.Minimized
                && Tray is not null
                && ViewModel is { Settings.MinimizeToTray: true };
            if (startsInTray)
            {
                Hide();
            }

            // No XAMPP at the configured or default location: explain, then offer the folder picker.
            await ExplainMissingXamppAsync();
        };
    }

    /// <summary>Closes the panel without the running-modules question, for the update script to swap the exe.</summary>
    public void QuitForUpdate()
    {
        _isClosingConfirmed = true;
        Close();
    }

    /// <summary>Stops following language changes once the window is gone.</summary>
    /// <param name="e">Carries nothing.</param>
    protected override void OnClosed(EventArgs e)
    {
        Loc.Changed -= OnLanguageChanged;
        base.OnClosed(e);
    }

    /// <summary>Rebuilds the texts this window sets in code: the title and the theme button's tooltip.</summary>
    private void OnLanguageChanged()
    {
        Title = BuildInfo.WindowTitle;
        UpdateThemeToggle();
    }

    /// <summary>The tray icon, set by the app after the window is created; null when there is none.</summary>
    public TrayController? Tray { get; set; }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <summary>
    /// Asks what to do with running modules before the window closes: stop them, leave them running, or stay.
    /// Services are left alone either way, since Windows keeps them running.
    /// </summary>
    /// <param name="e">Canceled while the question is open and when the user chooses to stay.</param>
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        bool isShuttingDown = e.CloseReason == WindowCloseReason.OSShutdown;
        // The mock machine quits without asking, except in the scene that shows the question.
        bool isMockQuit = MockMachine.IsActive && MockMachine.Options?.Scene != "quit";
        if (!isShuttingDown && _shell is { IsPageBusy: true })
        {
            // A page in the middle of an update or an install: the same as its window refusing to close.
            e.Cancel = true;
            return;
        }
        if (_isClosingConfirmed || isShuttingDown || isMockQuit || ViewModel is not { } viewModel)
        {
            return;
        }

        List<ModuleViewModel> running = viewModel.RunningModules();
        if (running.Count == 0)
        {
            return;
        }

        e.Cancel = true;
        if (_isClosingInProgress)
        {
            return;
        }

        _isClosingInProgress = true;
        try
        {
            // Quit from the tray arrives with the window hidden; a dialog needs a visible owner.
            if (!IsVisible)
            {
                Tray?.ShowWindow();
            }

            // A remembered answer (the question's tick box, or Config) is given without asking.
            ConfirmChoice choice = viewModel.Settings.OnQuit switch
            {
                QuitChoice.Stop => ConfirmChoice.Primary,
                QuitChoice.Leave => ConfirmChoice.Secondary,
                _ => ConfirmChoice.Cancel,
            };
            if (choice == ConfirmChoice.Cancel)
            {
                string names = string.Join(Loc.T("Common.AndSeparator"), running.Select(module => module.Name));
                (choice, bool isRemembered) = await ConfirmWindow.AskAndRememberAsync(this,
                    Loc.Plural("Main.StillRunning", running.Count, names),
                    Loc.Plural("Main.StopBeforeQuitting", running.Count),
                    Loc.T("Main.StopAndQuit"),
                    Loc.T("Main.LeaveRunning"));
                if (choice == ConfirmChoice.Cancel)
                {
                    return;
                }
                if (isRemembered)
                {
                    viewModel.Settings.OnQuit = choice == ConfirmChoice.Primary ? QuitChoice.Stop : QuitChoice.Leave;
                    viewModel.Settings.Save();
                }
            }

            if (choice == ConfirmChoice.Primary)
            {
                await viewModel.StopAllAsync();
            }
            _isClosingConfirmed = true;
            Close();
        }
        finally
        {
            _isClosingInProgress = false;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        bool isMinimizedToTray = change.Property == WindowStateProperty
            && WindowState == WindowState.Minimized
            && Tray is not null
            && IsVisible
            && ViewModel is { Settings.MinimizeToTray: true };
        if (isMinimizedToTray)
        {
            // Posted, so the window finishes minimizing before it leaves the taskbar.
            Dispatcher.UIThread.Post(Hide);
        }
    }

    private async void ChangeRoot_Click(object? sender, RoutedEventArgs e) =>
        await PickRootAsync(isXamppMissing: false);

    private void DownloadXampp_Click(object? sender, RoutedEventArgs e) => OpenXamppDownload(ViewModel);

    /// <summary>Opens the page XAMPP is downloaded from.</summary>
    /// <param name="viewModel">Supplies the browser to use; null uses the default browser.</param>
    internal static void OpenXamppDownload(MainViewModel? viewModel) =>
        Shell.OpenUrl("https://www.apachefriends.org/download.html", viewModel?.Settings.Browser);

    /// <summary>
    /// While no XAMPP is found and the window shows: says which folders were checked and offers a download, the
    /// folder picker, or carrying on without.
    /// </summary>
    /// <returns>A task that completes when XAMPP is found or the user chose to continue without it.</returns>
    private async Task ExplainMissingXamppAsync()
    {
        // The "no-xampp" scene shows the banner alone; every other start explains what is missing.
        bool isBannerScene = MockMachine.Options?.Scene == "no-xampp";
        while (ViewModel is { HasXampp: false } viewModel && IsVisible && !isBannerScene)
        {
            MissingXamppChoice choice = await XamppMissingWindow.AskAsync(
                this, XamppPaths.SearchedFolders(viewModel.Settings), viewModel.Settings.Browser);
            if (choice != MissingXamppChoice.ChooseFolder)
            {
                return;
            }
            await PickRootAsync(isXamppMissing: true);
        }
    }

    /// <summary>Asks for a XAMPP folder and switches to it; logs an error when the folder is not XAMPP.</summary>
    /// <param name="isXamppMissing">True when no XAMPP was found, which the picker's title tells the user.</param>
    /// <returns>A task that completes when the picker is closed and any root change has been applied.</returns>
    internal async Task PickRootAsync(bool isXamppMissing)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = isXamppMissing ? Loc.T("Main.XamppNotFoundChooseFolder") : Loc.T("Main.ChooseYourXamppFolder"),
            AllowMultiple = false,
        });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } path)
        {
            return;
        }

        if (!XamppPaths.IsXampp(path))
        {
            viewModel.Write(
                "main",
                $"\"{path}\" is not a XAMPP folder (no apache or mysql folder inside).",
                LogLevel.Error);
            return;
        }

        await viewModel.ChangeRootAsync(path);
    }

    /// <summary>Moves the log subscription from the previous view model to the current one.</summary>
    private void Subscribe()
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.Log.CollectionChanged -= OnLogChanged;
            _subscribedViewModel.PropertyChanged -= OnViewModelChanged;
        }

        _subscribedViewModel = ViewModel;
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.Log.CollectionChanged += OnLogChanged;
            _subscribedViewModel.PropertyChanged += OnViewModelChanged;
            _subscribedViewModel.ResolvePortConflict = AskPortConflictAsync;
            _subscribedViewModel.ConfirmWebServerSwap = AskWebServerSwapAsync;
            _subscribedViewModel.InstallModuleRequested = OpenVersionsAtAsync;
        }
        ApplyLayout();
    }

    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsModernLayout))
        {
            ApplyLayout();
        }
    }

    /// <summary>
    /// Shows the layout the settings ask for. The Modern one is created when it is first chosen and dropped when
    /// Classic comes back, so a panel that never uses it never builds it.
    /// </summary>
    private void ApplyLayout()
    {
        bool isModern = ViewModel is { IsModernLayout: true };
        if (isModern && _shell is null)
        {
            _shell = new ModernShell();
            ModernHost.Content = _shell;
        }
        else if (!isModern && _shell is not null)
        {
            _shell.Release();
            ModernHost.Content = null;
            _shell = null;
        }

        ClassicRoot.IsVisible = !isModern;
        ModernHost.IsVisible = isModern;
        UpdateLayoutToggle(isModern);

        // The pages are the tool windows' content, which needs more room than the module table.
        MinWidth = isModern ? ModernMinWidth : ClassicMinWidth;
        if (isModern && Width < ModernWidth)
        {
            Width = ModernWidth;
        }
    }

    /// <summary>The port conflict dialog: who holds the ports, and the buttons to free them or move the module.</summary>
    /// <param name="prompt">The blocked ports and the available ways out.</param>
    /// <returns>The choice; Cancel when the window is hidden (autostart from the tray) or neither way out exists.</returns>
    private async Task<PortConflictChoice> AskPortConflictAsync(PortConflictPrompt prompt)
    {
        if (!IsVisible || (prompt.FreeLabel is null && prompt.MoveLabel is null))
        {
            return PortConflictChoice.Cancel;
        }

        string lines = string.Join(Environment.NewLine, prompt.Conflicts.Select(conflict =>
            Loc.T("Main.PortHeldBy", conflict.Port, conflict.OwnerName, conflict.Pid)));
        string hint = prompt.Conflicts.Any(conflict => conflict.IsSystem)
            ? Environment.NewLine + Environment.NewLine + Loc.T("Main.SystemMeansWindowsItself")
            : "";
        string message = $"{lines}{hint}{Environment.NewLine}{Environment.NewLine}" +
            (prompt.MoveLabel is null
                ? Loc.T("Main.EndTheProgramToFree")
                : Loc.T("Main.FreeThePortOrMove", prompt.ModuleName));

        // Primary is the free action when it exists; otherwise moving takes its place.
        string primary = prompt.FreeLabel ?? prompt.MoveLabel!;
        string? secondary = prompt.FreeLabel is null ? null : prompt.MoveLabel;
        ConfirmChoice choice = await ConfirmWindow.AskAsync(this,
            Loc.T("Main.CantStartPortInUse", prompt.ModuleName), message, primary, secondary);
        return choice switch
        {
            ConfirmChoice.Primary => prompt.FreeLabel is null ? PortConflictChoice.MovePorts : PortConflictChoice.FreePorts,
            ConfirmChoice.Secondary => PortConflictChoice.MovePorts,
            _ => PortConflictChoice.Cancel,
        };
    }

    /// <summary>Asks whether to stop the running web server so the other one can start.</summary>
    /// <param name="running">The web server that holds the ports now.</param>
    /// <param name="starting">The one the user wants to start.</param>
    /// <returns>True to stop the first and start the second.</returns>
    private async Task<bool> AskWebServerSwapAsync(string running, string starting)
    {
        ConfirmChoice choice = await ConfirmWindow.AskAsync(
            this,
            Loc.T("Main.WebServerSwapTitle", running),
            Loc.T("Main.WebServerSwapMessage", running, starting),
            Loc.T("Main.WebServerSwapAction", running, starting));
        return choice == ConfirmChoice.Primary;
    }

    /// <summary>Keeps the newest log line in view when lines are added.</summary>
    /// <param name="sender">The view model's log collection.</param>
    /// <param name="e">
    /// Only an <see cref="NotifyCollectionChangedAction.Add"/> scrolls; trimming and clearing do not.
    /// </param>
    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add)
        {
            return;
        }
        if (ViewModel is not { } viewModel || viewModel.Log.Count == 0)
        {
            return;
        }

        LogEntry newestEntry = viewModel.Log[^1];
        // Background priority lets the list handle the added item before it is asked to scroll to it.
        Dispatcher.UIThread.Post(() => LogList.ScrollIntoView(newestEntry), DispatcherPriority.Background);
    }

    private async void Settings_Click(object? sender, RoutedEventArgs e) => await OpenSettingsAsync();

    /// <summary>Opens the Config dialog on a copy of the settings and applies them when it is saved.</summary>
    /// <returns>A task that completes when the dialog is closed and its changes are applied.</returns>
    internal async Task OpenSettingsAsync()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        AppSettings edited = viewModel.Settings.Clone();
        var dialog = new SettingsWindow(edited, viewModel.Root);
        bool isSaved = await dialog.ShowDialog<bool>(this);
        if (isSaved)
        {
            await viewModel.ApplySettingsAsync(edited);
        }
    }

    private void Netstat_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        new NetstatWindow { DataContext = new NetstatViewModel(viewModel) }.Show(this);
    }

    private async void Databases_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await new DatabasesWindow { DataContext = new DatabasesViewModel(viewModel) }.ShowDialog(this);
        }
    }

    private void Logs_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            new LogViewerWindow { DataContext = new LogViewerViewModel(viewModel) }.Show(this);
        }
    }

    private async void Sites_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        await new SitesWindow { DataContext = new SitesViewModel(viewModel) }.ShowDialog(this);
    }

    private async void Cms_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        await new CmsWindow { DataContext = new CmsViewModel(viewModel) }.ShowDialog(this);
    }

    private async void Doctor_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await new DoctorWindow { DataContext = new DoctorViewModel(viewModel) }.ShowDialog(this);
        }
    }

    private async void PhpSettings_Click(object? sender, RoutedEventArgs e) => await OpenPhpSettingsAsync();

    private async void Updates_Click(object? sender, RoutedEventArgs e) => await OpenVersionsAsync();

    /// <summary>Opens the PHP window and, when it closes, clears the Xdebug notice if Xdebug was updated in it.</summary>
    /// <returns>A task that completes when the window has closed.</returns>
    internal async Task OpenPhpSettingsAsync()
    {
        if (_shell is { } shell)
        {
            await shell.NavigateAsync("php");
            return;
        }
        if (ViewModel is not { } viewModel || _isUpdateWindowOpen)
        {
            return;
        }

        _isUpdateWindowOpen = true;
        try
        {
            await new PhpSettingsWindow { DataContext = new PhpSettingsViewModel(viewModel) }.ShowDialog(this);
        }
        finally
        {
            _isUpdateWindowOpen = false;
        }
        viewModel.RefreshComponentUpdates();
    }

    /// <summary>Opens Versions scrolled to the card of a module that is not installed yet.</summary>
    /// <param name="module">The module's name, such as "nginx" or "Mailpit".</param>
    /// <returns>A task that completes as <see cref="OpenVersionsAsync"/> does.</returns>
    private async Task OpenVersionsAtAsync(string module)
    {
        UpdatesView.PendingSection = module.ToLowerInvariant();
        await OpenVersionsAsync();
    }

    /// <summary>Opens the Versions window and brings the update notices in step when it closes.</summary>
    /// <returns>A task that completes when the window has closed and the notices are current.</returns>
    internal async Task OpenVersionsAsync()
    {
        if (_shell is { } shell)
        {
            await shell.NavigateAsync("versions");
            return;
        }
        if (ViewModel is not { } viewModel || _isUpdateWindowOpen)
        {
            return;
        }

        _isUpdateWindowOpen = true;
        try
        {
            await new UpdatesWindow { DataContext = new UpdatesViewModel(viewModel) }.ShowDialog(this);
        }
        finally
        {
            _isUpdateWindowOpen = false;
        }

        // An update installed in there clears its notice at once; a switch to another PHP or MariaDB branch
        // needs the feeds asked again, about the branch that is active now.
        viewModel.RefreshComponentUpdates();
        await viewModel.CheckForComponentUpdatesAsync(isQuiet: true);
    }

    // The "↑ 8.5.13" on a module row: straight to the window that installs it.
    private async void UpdateHint_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel || (sender as Control)?.DataContext is not ModuleViewModel module)
        {
            return;
        }

        if (viewModel.ComponentUpdateFor(module.Name) is { IsInPhpWindow: true })
        {
            await OpenPhpSettingsAsync();
        }
        else
        {
            await OpenVersionsAsync();
        }
    }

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

    private async void AppUpdate_Click(object? sender, RoutedEventArgs e) => await OpenAppUpdateAsync();

    /// <summary>Opens the window that shows what a newer version of the panel brings, and installs it.</summary>
    /// <returns>A task that completes when the window is closed.</returns>
    internal async Task OpenAppUpdateAsync()
    {
        if (ViewModel is { } viewModel)
        {
            await new WhatsNewWindow { DataContext = viewModel }.ShowDialog(this);
        }
    }

    private async void About_Click(object? sender, RoutedEventArgs e) => await OpenAboutAsync();

    /// <summary>Opens the About window.</summary>
    /// <returns>A task that completes when the window is closed.</returns>
    internal async Task OpenAboutAsync()
    {
        if (ViewModel is { } viewModel)
        {
            await new AboutWindow { DataContext = viewModel }.ShowDialog(this);
        }
    }

    private void Quit_Click(object? sender, RoutedEventArgs e) => Close();

    /// <summary>Switches to the other theme and remembers it, the same as choosing it in Config.</summary>
    /// <param name="sender">The sun/moon button in the header.</param>
    /// <param name="e">Carries nothing the switch needs.</param>
    private void ThemeToggle_Click(object? sender, RoutedEventArgs e) => ToggleTheme();

    private void LayoutToggle_Click(object? sender, RoutedEventArgs e) => ToggleLayout();

    /// <summary>Switches between the Classic and the Modern layout and saves the choice.</summary>
    internal void ToggleLayout()
    {
        if (ViewModel is { } viewModel)
        {
            viewModel.SetLayout(viewModel.IsModernLayout ? AppLayout.Classic : AppLayout.Modern);
        }
    }

    /// <summary>Switches between the light and the dark theme and saves the choice.</summary>
    internal void ToggleTheme()
    {
        if (ViewModel is { } viewModel)
        {
            viewModel.SetTheme(IsDark ? AppTheme.Light : AppTheme.Dark);
        }
    }

    /// <summary>Shows the layout the button switches to, with a tooltip that says so.</summary>
    /// <param name="isModern">True when the Modern layout is showing.</param>
    private void UpdateLayoutToggle(bool isModern)
    {
        string iconKey = isModern ? "IconLayoutClassic" : "IconLayoutModern";
        if (this.TryFindResource(iconKey, ActualThemeVariant, out object? icon) && icon is Geometry geometry)
        {
            LayoutIcon.Data = geometry;
        }
        if (this.TryFindResource(iconKey + "Tint", ActualThemeVariant, out object? tint) && tint is Geometry area)
        {
            LayoutIcon.Tint = area;
        }
        ToolTip.SetTip(LayoutToggle, Loc.T(isModern ? "Modern.SwitchToClassicTip" : "Main.SwitchToModernTip"));
    }

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    /// <summary>Shows the moon in the light theme and the sun in the dark one, with a tooltip for the click.</summary>
    private void UpdateThemeToggle()
    {
        string iconKey = IsDark ? "IconSun" : "IconMoon";
        if (this.TryFindResource(iconKey, ActualThemeVariant, out object? icon) && icon is Geometry geometry)
        {
            ThemeIcon.Data = geometry;
        }
        if (this.TryFindResource(iconKey + "Tint", ActualThemeVariant, out object? tint) && tint is Geometry area)
        {
            ThemeIcon.Tint = area;
        }
        ToolTip.SetTip(ThemeToggle, IsDark ? Loc.T("Main.SwitchToTheLightTheme") : Loc.T("Main.SwitchToTheDarkTheme"));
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

    /// <summary>Puts the text on the clipboard; does nothing when it is empty or no clipboard is available.</summary>
    /// <param name="text">The log lines to copy, already joined with newlines.</param>
    /// <returns>A task that completes when the clipboard has been set or skipped.</returns>
    internal async Task CopyAsync(string text)
    {
        if (string.IsNullOrEmpty(text) || GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        await clipboard.SetTextAsync(text);
    }
}
