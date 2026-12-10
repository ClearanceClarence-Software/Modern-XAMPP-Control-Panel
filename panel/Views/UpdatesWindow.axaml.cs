using Avalonia.Controls;
using XamppControl.Core;

namespace XamppControl.Views;

/// <summary>The Versions window of the Classic layout: a frame around <see cref="UpdatesView"/>.</summary>
public partial class UpdatesWindow : Window
{
    /// <summary>Sets the icon and ties the window's opening and closing to the view.</summary>
    public UpdatesWindow()
    {
        InitializeComponent();
        AppIcon.Apply(this);
        WindowBar.Attach(this);
        ToolView.Host(this, View);
    }

    /// <summary>Scrolls a section into view, for the screenshot scenes.</summary>
    /// <param name="section">"mariadb" or "tools"; anything else leaves the list at the top.</param>
    internal void ScrollToSection(string section) => View.ScrollToSection(section);
}
