using Avalonia.Controls;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>The PHP settings window of the Classic layout: a frame around <see cref="PhpSettingsView"/>.</summary>
public partial class PhpSettingsWindow : Window
{
    /// <summary>Sets the icon and ties the window's opening and closing to the view.</summary>
    public PhpSettingsWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        ToolView.Host(this, View);
    }
}
