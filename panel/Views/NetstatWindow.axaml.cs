using Avalonia.Controls;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>The Netstat window of the Classic layout: a frame around <see cref="NetstatView"/>.</summary>
public partial class NetstatWindow : Window
{
    /// <summary>Sets the icon and ties the window's opening and closing to the view.</summary>
    public NetstatWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        ToolView.Host(this, View);
    }
}
