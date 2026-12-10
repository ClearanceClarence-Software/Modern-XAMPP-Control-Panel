using Avalonia.Controls;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>The Extras window of the Classic layout: a frame around <see cref="ExtrasView"/>.</summary>
public partial class ExtrasWindow : Window
{
    /// <summary>Sets the icon and ties the window's opening and closing to the view.</summary>
    public ExtrasWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        ToolView.Host(this, View);
    }
}
