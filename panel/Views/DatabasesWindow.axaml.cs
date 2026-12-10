using Avalonia.Controls;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>The Databases window of the Classic layout: a frame around <see cref="DatabasesView"/>.</summary>
public partial class DatabasesWindow : Window
{
    /// <summary>Sets the icon and ties the window's opening and closing to the view.</summary>
    public DatabasesWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        ToolView.Host(this, View);
    }
}
