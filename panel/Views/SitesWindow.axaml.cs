using Avalonia.Controls;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>The Sites window of the Classic layout: a frame around <see cref="SitesView"/>.</summary>
public partial class SitesWindow : Window
{
    /// <summary>Sets the icon and ties the window's opening and closing to the view.</summary>
    public SitesWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        ToolView.Host(this, View);
    }
}
