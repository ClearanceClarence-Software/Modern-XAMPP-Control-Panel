using Avalonia.Controls;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>The Doctor window of the Classic layout: a frame around <see cref="DoctorView"/>.</summary>
public partial class DoctorWindow : Window
{
    /// <summary>Sets the icon and ties the window's opening and closing to the view.</summary>
    public DoctorWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        ToolView.Host(this, View);
    }
}
