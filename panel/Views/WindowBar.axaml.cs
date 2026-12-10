using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>
/// The title bar the panel draws itself, in place of Windows' own: the icon, the title, and the minimize,
/// maximize and close buttons. The main window shows the product name and its own buttons in it; every other
/// window shows its title in the middle. A window that cannot be resized gets only the close button.
/// </summary>
public partial class WindowBar : UserControl
{
    /// <summary>The bar's height, which a window with a fixed height grows by.</summary>
    public const double BarHeight = 38;

    private const string AccentWord = "XAMPP";
    private const string MaximizeShape = "M0.5 0.5H10.5V10.5H0.5Z";
    private const string RestoreShape = "M2.5 2.5V0.5H10.5V8.5H8.5M0.5 2.5H8.5V10.5H0.5Z";

    private static Bitmap? _logo;
    private static bool _isLogoLoaded;

    private Window? _window;

    /// <summary>Loads the markup and shows the logo.</summary>
    public WindowBar()
    {
        InitializeComponent();
        if (!_isLogoLoaded)
        {
            _logo = AppIcon.LoadLogo();
            _isLogoLoaded = true;
        }
        if (_logo is not null)
        {
            Logo.Source = _logo;
            Logo.IsVisible = true;
            LogoFallback.IsVisible = false;
        }
    }

    /// <summary>True for the main window's bar: the product name on the left and no title in the middle.</summary>
    public bool IsMain { get; set; }

    /// <summary>What the main window shows left of the window buttons.</summary>
    public object? Extras
    {
        get => ExtrasHost.Content;
        set => ExtrasHost.Content = value;
    }

    /// <summary>Gives a window the bar: its content moves under one, and a fixed height grows by the bar's.</summary>
    /// <param name="window">A window whose markup is loaded.</param>
    public static void Attach(Window window)
    {
        object? content = window.Content;
        window.Content = null;

        var body = new Border
        {
            Padding = window.Padding,
            Child = content as Control ?? new ContentControl { Content = content },
        };
        window.Padding = default;

        var bar = new WindowBar();
        DockPanel.SetDock(bar, Dock.Top);
        var root = new DockPanel();
        root.Children.Add(bar);
        root.Children.Add(body);
        window.Content = root;

        bool sizesItsHeight = window.SizeToContent is SizeToContent.Height or SizeToContent.WidthAndHeight;
        if (!sizesItsHeight && !double.IsNaN(window.Height))
        {
            window.Height += BarHeight;
        }
        window.MinHeight += BarHeight;
        if (!double.IsInfinity(window.MaxHeight))
        {
            window.MaxHeight += BarHeight;
        }
    }

    /// <summary>Follows the window the bar sits in: its title, its state and whether it can be resized.</summary>
    /// <param name="e">Carries the visual root.</param>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window is null)
        {
            return;
        }

        _window.PropertyChanged += OnWindowPropertyChanged;
        MaximizeButton.IsVisible = _window.CanResize;
        MinimizeButton.IsVisible = _window.CanResize || IsMain;
        Wordmark.IsVisible = IsMain;
        CenterTitle.IsVisible = !IsMain;
        if (IsMain)
        {
            ShowWordmark(Loc.T("Main.ModernXAMPPControlPanel"));
        }
        CenterTitle.Text = _window.Title;
        UpdateMaximizeIcon();
    }

    /// <summary>Stops following the window.</summary>
    /// <param name="e">Carries the visual root.</param>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_window is not null)
        {
            _window.PropertyChanged -= OnWindowPropertyChanged;
            _window = null;
        }
        base.OnDetachedFromVisualTree(e);
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.TitleProperty)
        {
            CenterTitle.Text = _window?.Title;
        }
        else if (e.Property == Window.WindowStateProperty)
        {
            UpdateMaximizeIcon();
        }
    }

    /// <summary>Splits the product name around XAMPP, which is shown in the accent color.</summary>
    /// <param name="name">The product name; shown whole when it has no XAMPP in it.</param>
    private void ShowWordmark(string name)
    {
        int at = name.IndexOf(AccentWord, StringComparison.Ordinal);
        string before = at < 0 ? name : name[..at].Trim();
        string after = at < 0 ? "" : name[(at + AccentWord.Length)..].Trim();

        WordBefore.Text = before;
        WordBefore.IsVisible = before.Length > 0;
        WordAccent.Text = AccentWord;
        WordAccent.IsVisible = at >= 0;
        WordAfter.Text = after;
        WordAfter.IsVisible = after.Length > 0;
    }

    private void UpdateMaximizeIcon()
    {
        bool isMaximized = _window is { WindowState: WindowState.Maximized };
        MaximizeIcon.Data = Geometry.Parse(isMaximized ? RestoreShape : MaximizeShape);
    }

    private void Minimize_Click(object? sender, RoutedEventArgs e)
    {
        if (_window is not null)
        {
            _window.WindowState = WindowState.Minimized;
        }
    }

    private void Maximize_Click(object? sender, RoutedEventArgs e)
    {
        if (_window is not null)
        {
            _window.WindowState = _window.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => _window?.Close();
}
