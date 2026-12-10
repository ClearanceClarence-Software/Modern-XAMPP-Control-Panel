using Avalonia.Controls;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>The CMS window of the Classic layout: a frame around <see cref="CmsView"/>.</summary>
public partial class CmsWindow : Window
{
    /// <summary>Sets the icon and ties the window's opening and closing to the view.</summary>
    public CmsWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        ToolView.Host(this, View);
    }
}
