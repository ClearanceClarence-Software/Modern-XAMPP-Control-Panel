namespace XamppControl.Core;

/// <summary>The main window's two layouts, as <see cref="AppSettings.Layout"/> stores them.</summary>
public static class AppLayout
{
    /// <summary>The module table with the tool buttons beside it and the log below; tools open as windows.</summary>
    public const string Classic = "Classic";

    /// <summary>A sidebar with the tools as pages of the main window, and the modules as rows with a switch.</summary>
    public const string Modern = "Modern";

    /// <summary>A stored layout name made safe to use.</summary>
    /// <param name="layout">The value from settings.json; null, empty or unknown values mean Modern, the default.</param>
    /// <returns><see cref="Classic"/> or <see cref="Modern"/>.</returns>
    public static string Normalize(string? layout) =>
        string.Equals(layout, Classic, StringComparison.OrdinalIgnoreCase) ? Classic : Modern;
}
