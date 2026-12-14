using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>
/// XAMPP-style "Configuration of Control Panel". Edits a copy of the settings; the caller applies it on Save.
/// </summary>
public partial class SettingsWindow : Window
{
    // The theme box's items in order, as AppSettings.Theme stores them.
    private static readonly string[] _themeNames = [AppTheme.System, AppTheme.Light, AppTheme.Dark];

    // The layout box's items in order, as AppSettings.Layout stores them.
    private static readonly string[] _layoutNames = [AppLayout.Classic, AppLayout.Modern];

    // The language box's items in order, as AppSettings.Language stores them.
    private List<string> _languageCodes = [Loc.FollowWindows];

    private readonly AppSettings _settings;

    /// <summary>Opens the window on default settings and the default XAMPP folder, for the XAML previewer.</summary>
    public SettingsWindow() : this(new AppSettings(), @"C:\xampp")
    {
    }

    /// <summary>Fills the controls from the settings and starts checking the XAMPP folder as it is typed.</summary>
    /// <param name="settings">
    /// The caller's copy; Save and the sub-dialogs change it in place, and the window closes with true on Save.
    /// </param>
    /// <param name="currentRoot">The XAMPP folder in use, shown when <paramref name="settings"/> names none.</param>
    public SettingsWindow(AppSettings settings, string currentRoot)
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        _settings = settings;

        FillPaths(settings, currentRoot);
        FillAutoStart(settings);
        FillOptions(settings);

        RootBox.TextChanged += (_, _) => UpdateRootHint();
        UpdateRootHint();
    }

    /// <summary>The auto-start check boxes with their module names, in the order they are saved.</summary>
    /// <returns>One pair per module, named as <see cref="AppSettings.AutoStart"/> stores it.</returns>
    private (CheckBox Box, string Module)[] AutoStartBoxes() =>
    [
        (AutoApache, "Apache"),
        (AutoMySql, "MySQL"),
        (AutoFileZilla, "FileZilla"),
        (AutoMercury, "Mercury"),
        (AutoTomcat, "Tomcat"),
        (AutoMailpit, "Mailpit"),
    ];

    /// <summary>Pairs each hide check box with the module it leaves out of the module list.</summary>
    /// <returns>One pair per module that can be hidden, named as <see cref="AppSettings.HiddenModules"/> stores it.</returns>
    private (CheckBox Box, string Module)[] HideBoxes() =>
    [
        (HideMercury, "Mercury"),
        (HideTomcat, "Tomcat"),
        (HideFileZilla, "FileZilla"),
        (HideNginx, Modules.NginxDriver.Name),
    ];

    /// <summary>Shows the editor, browser and XAMPP folder.</summary>
    /// <param name="settings">The settings being edited.</param>
    /// <param name="currentRoot">Shown when the settings name no XAMPP folder.</param>
    private void FillPaths(AppSettings settings, string currentRoot)
    {
        EditorBox.Text = settings.Editor;
        BrowserBox.Text = settings.Browser;
        TerminalBox.SelectedIndex = settings.UsePowerShell ? 1 : 0;
        RootBox.Text = MockMachine.Pretty(settings.XamppRoot ?? currentRoot);
    }

    /// <summary>Checks the box of every module that starts with the panel.</summary>
    /// <param name="settings">The settings being edited.</param>
    private void FillAutoStart(AppSettings settings)
    {
        foreach ((CheckBox box, string module) in AutoStartBoxes())
        {
            box.IsChecked = settings.IsAutoStart(module);
        }
        foreach ((CheckBox box, string module) in HideBoxes())
        {
            box.IsChecked = settings.IsHidden(module);
        }
    }

    /// <summary>Shows the general on/off options.</summary>
    /// <param name="settings">The settings being edited.</param>
    private void FillOptions(AppSettings settings)
    {
        ThemeBox.SelectedIndex = Math.Max(Array.IndexOf(_themeNames, settings.Theme), 0);
        LayoutBox.SelectedIndex = Math.Max(Array.IndexOf(_layoutNames, settings.Layout), 0);

        // First entry follows Windows; the rest are the language files, shown by their own names.
        List<Language> languages = Loc.Languages();
        _languageCodes = [Loc.FollowWindows, .. languages.Select(language => language.Code)];
        List<string> languageNames = [Loc.T("Settings.SameAsWindows"), .. languages.Select(language => language.Name)];
        LanguageBox.ItemsSource = languageNames;
        LanguageBox.SelectedIndex = Math.Max(
            _languageCodes.FindIndex(code => string.Equals(code, settings.Language, StringComparison.OrdinalIgnoreCase)),
            0);
        StartMinimizedBox.IsChecked = settings.StartMinimized;
        QuitBox.SelectedIndex = Math.Max(0, Array.IndexOf(QuitChoice.All, settings.OnQuit));
        MinimizeToTrayBox.IsChecked = settings.MinimizeToTray;
        DuotoneIconsBox.IsChecked = settings.DuotoneIcons;
        CheckUpdatesBox.IsChecked = settings.CheckForAppUpdates;

        // The file is the truth: a shortcut the user deleted by hand shows as off.
        StartMenuBox.IsChecked = StartMenu.Exists;
        TomcatWindowBox.IsChecked = settings.TomcatOutputWindow;
        CheckPortsBox.IsChecked = settings.CheckPortsOnStartup;
        DebugBox.IsChecked = settings.ShowDebug;
    }

    /// <summary>For the screenshot scene: opens the Language list.</summary>
    internal void OpenLanguageList()
    {
        ShowTab("appearance");
        LanguageBox.IsDropDownOpen = true;
    }

    /// <summary>Shows one tab's settings and marks its entry in the list on the left.</summary>
    /// <param name="name">"general", "appearance", "modules" or "advanced".</param>
    internal void ShowTab(string name)
    {
        GeneralTab.IsVisible = name == "general";
        AppearanceTab.IsVisible = name == "appearance";
        ModulesTab.IsVisible = name == "modules";
        AdvancedTab.IsVisible = name == "advanced";
        foreach (Button entry in TabList.Children.OfType<Button>())
        {
            entry.Classes.Set("sel", entry.Tag is string tab && tab == name);
        }
    }

    private void Tab_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name })
        {
            ShowTab(name);
        }
    }

    /// <summary>Says under the folder box whether it holds a XAMPP installation, in red when it does not.</summary>
    private void UpdateRootHint()
    {
        string path = RootBox.Text?.Trim() ?? "";
        bool isEmpty = path.Length == 0;
        bool isRootAccepted = isEmpty || XamppPaths.IsXampp(MockMachine.Real(path));

        if (isEmpty)
        {
            RootHint.Text = Loc.T("Settings.EmptyLooksNextToProgram");
        }
        else if (isRootAccepted)
        {
            RootHint.Text = Loc.T("Settings.XamppInstallationFound");
        }
        else
        {
            RootHint.Text = Loc.T("Settings.NoApacheOrMysqlFolder");
        }

        RootHint.Classes.Set("error", !isRootAccepted);
    }

    // ── browse buttons ───────────────────────────────────────

    private async void BrowseEditor_Click(object? sender, RoutedEventArgs e)
    {
        if (await PickExeAsync(Loc.T("Settings.ChooseAnEditor")) is { } path)
        {
            EditorBox.Text = path;
        }
    }

    private async void BrowseBrowser_Click(object? sender, RoutedEventArgs e)
    {
        if (await PickExeAsync(Loc.T("Settings.ChooseABrowser")) is { } path)
        {
            BrowserBox.Text = path;
        }
    }

    private async void BrowseRoot_Click(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Loc.T("Settings.ChooseYourXamppFolder"),
            AllowMultiple = false,
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            RootBox.Text = path;
        }
    }

    /// <summary>Asks for one program file.</summary>
    /// <param name="title">The picker's title bar text.</param>
    /// <returns>The chosen .exe's local path; null when the picker is canceled or the file has no local path.</returns>
    private async Task<string?> PickExeAsync(string title)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Loc.T("Settings.Programs")) { Patterns = ["*.exe"] }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    // ── sub-dialogs (edit the same copy) ─────────────────────

    private async void UserFiles_Click(object? sender, RoutedEventArgs e) =>
        await new UserFilesWindow(_settings).ShowDialog<bool>(this);

    private async void ServicePorts_Click(object? sender, RoutedEventArgs e) =>
        await new ServicePortsWindow(_settings).ShowDialog<bool>(this);

    private async void LogOptions_Click(object? sender, RoutedEventArgs e) =>
        await new LogOptionsWindow(_settings).ShowDialog<bool>(this);

    // ── abort / save ─────────────────────────────────────────

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        string root = RootBox.Text?.Trim() ?? "";
        if (root.Length > 0 && !XamppPaths.IsXampp(MockMachine.Real(root)))
        {
            // The folder is on the first tab; show it, so the reason for not saving is in view.
            ShowTab("general");
            UpdateRootHint();
            RootBox.Focus();
            return;
        }

        SavePaths();
        SaveAutoStart();
        SaveOptions();
        Close(true);
    }

    private void Abort_Click(object? sender, RoutedEventArgs e) => Close(false);

    /// <summary>Writes the editor, browser and XAMPP folder back; an empty box stores null (use the default).</summary>
    private void SavePaths()
    {
        _settings.Editor = NullIfEmpty(EditorBox.Text);
        _settings.Browser = NullIfEmpty(BrowserBox.Text);
        _settings.UsePowerShell = TerminalBox.SelectedIndex == 1;
        _settings.XamppRoot = NullIfEmpty(RootBox.Text);
    }

    /// <summary>Replaces the auto-start list with the checked modules, in <see cref="AutoStartBoxes"/> order.</summary>
    private void SaveAutoStart()
    {
        _settings.AutoStart = [];
        foreach ((CheckBox box, string module) in AutoStartBoxes())
        {
            if (box.IsChecked == true)
            {
                _settings.AutoStart.Add(module);
            }
        }

        // A hidden module has no row to start from, so it does not start with the panel either.
        _settings.HiddenModules = [];
        foreach ((CheckBox box, string module) in HideBoxes())
        {
            if (box.IsChecked == true)
            {
                _settings.HiddenModules.Add(module);
                _settings.AutoStart.RemoveAll(listed => string.Equals(listed, module, StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    /// <summary>Writes the general on/off options back.</summary>
    private void SaveOptions()
    {
        _settings.Theme = _themeNames[Math.Clamp(ThemeBox.SelectedIndex, 0, _themeNames.Length - 1)];
        _settings.Layout = _layoutNames[Math.Clamp(LayoutBox.SelectedIndex, 0, _layoutNames.Length - 1)];
        _settings.Language = _languageCodes[Math.Clamp(LanguageBox.SelectedIndex, 0, _languageCodes.Count - 1)];
        _settings.StartMinimized = StartMinimizedBox.IsChecked == true;
        _settings.OnQuit = QuitChoice.All[Math.Clamp(QuitBox.SelectedIndex, 0, QuitChoice.All.Length - 1)];
        _settings.MinimizeToTray = MinimizeToTrayBox.IsChecked == true;
        _settings.DuotoneIcons = DuotoneIconsBox.IsChecked == true;
        _settings.CheckForAppUpdates = CheckUpdatesBox.IsChecked == true;
        _settings.StartMenuShortcut = StartMenuBox.IsChecked == true;
        _settings.TomcatOutputWindow = TomcatWindowBox.IsChecked == true;
        _settings.CheckPortsOnStartup = CheckPortsBox.IsChecked == true;
        _settings.ShowDebug = DebugBox.IsChecked == true;
    }

    /// <summary>Turns a text box's text into a setting value.</summary>
    /// <param name="value">The box's text; null, empty and white space all count as empty.</param>
    /// <returns>The trimmed text, or null when it is empty.</returns>
    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
