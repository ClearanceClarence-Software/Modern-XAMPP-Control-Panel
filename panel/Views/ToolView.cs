using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace XamppControl.Views;

/// <summary>
/// The content of a tool (Sites, Databases, Logs...) without a frame of its own. The Classic layout shows it in
/// a window (<see cref="Host"/>), the Modern layout as a page of the main window, so both share one view.
/// </summary>
public class ToolView : UserControl
{
    // A view's own Close button carries this name; a page has no window to close, so it is hidden there.
    private const string CloseButtonName = "CloseButton";

    /// <summary>
    /// True while the view is in the middle of something that must not be cut off; its window then refuses to
    /// close and the Modern layout refuses to leave the page.
    /// </summary>
    public virtual bool IsBusy => false;

    /// <summary>Loads what the view shows; called when its window opens or its page is chosen.</summary>
    /// <returns>A task that completes when the first load is done.</returns>
    public virtual Task OnShownAsync() => Task.CompletedTask;

    /// <summary>Stops what the view keeps running (timers, file watchers); called when it is closed or left.</summary>
    public virtual void OnHidden()
    {
    }

    /// <summary>The window the view is shown in: its own tool window, or the main window for a page.</summary>
    /// <exception cref="InvalidOperationException">The view is not on screen.</exception>
    protected Window Owner => TopLevel.GetTopLevel(this) as Window
        ?? throw new InvalidOperationException("The view is not shown in a window.");

    /// <summary>The file and folder pickers of the window the view is shown in.</summary>
    protected IStorageProvider StorageProvider => Owner.StorageProvider;

    /// <summary>The clipboard; null when the view is not on screen.</summary>
    protected IClipboard? Clipboard => TopLevel.GetTopLevel(this)?.Clipboard;

    /// <summary>True when the view is a page of the main window and not in a window of its own.</summary>
    protected bool IsPage => TopLevel.GetTopLevel(this) is MainWindow;

    /// <summary>Wires a tool window to the view it frames: load on open, stay open while busy, stop on close.</summary>
    /// <param name="window">The tool window.</param>
    /// <param name="view">The view it shows.</param>
    public static void Host(Window window, ToolView view)
    {
        window.Opened += async (_, _) => await view.OnShownAsync();
        window.Closing += (_, closingArgs) =>
        {
            if (view.IsBusy)
            {
                closingArgs.Cancel = true;
            }
        };
        window.Closed += (_, _) => view.OnHidden();
    }

    /// <summary>Closes the view's own window; does nothing for a page.</summary>
    protected void Close()
    {
        if (!IsPage)
        {
            Owner.Close();
        }
    }

    /// <summary>Hides the view's Close button when it is shown as a page.</summary>
    /// <param name="e">Carries the visual root.</param>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (this.FindControl<Button>(CloseButtonName) is { } closeButton)
        {
            closeButton.IsVisible = !IsPage;
        }
    }
}
