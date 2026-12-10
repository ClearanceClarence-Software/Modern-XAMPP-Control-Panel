using Avalonia.Controls;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>The Logs window of the Classic layout: a frame around <see cref="LogViewerView"/>.</summary>
public partial class LogViewerWindow : Window
{
    /// <summary>Sets the icon and ties the window's opening and closing to the view.</summary>
    public LogViewerWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        ToolView.Host(this, View);
    }
}
