// Android and iOS: there are no windows, only one view. The windows of the application (Débogueur Z80,
// Réglages, messages...) derive from Avalonia's Window on the PC; on the phones, "Window" is this class instead
// (GlobalUsings.cs of the Android and iOS projects: global using Window = ...MobileWindow): a view that the main view shows
// in a tab below the screen of the CPC (portrait) or at its right (landscape). It keeps the members of Window that
// the windows use (Title, Show, ShowDialog, Close, Opened, Closing, Closed...), so their code stays the same.
#if MOBILE
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace CapriceForever.Desktop.Mobile;

/// <summary>Where the windows go: the main view (Views/MainWindow.Mobile.cs).</summary>
public interface IMobileWindowHost
{
    void ShowWindow(MobileWindow window);
    void ActivateWindow(MobileWindow window);
    void RemoveWindow(MobileWindow window);
    void TitleChanged(MobileWindow window);
}

/// <summary>Like WindowClosingEventArgs (whose constructor is not public).</summary>
public class MobileWindowClosingEventArgs : CancelEventArgs
{
    public bool IsProgrammatic { get; init; } = true;
}

public class MobileWindow : UserControl
{
    /// <summary>The main view, which shows the other windows.</summary>
    public static IMobileWindowHost Host { get; set; }

    /// <summary>Quits the application (the platform puts it: Activity.Finish on Android; none on iOS).</summary>
    public static Action ExitApplication { get; set; }

    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<MobileWindow, string>(nameof(Title), "");

    public string Title
    {
        get => GetValue(TitleProperty); set => SetValue(TitleProperty, value);
    }

    // members of Window without effect here (no frame, no position: the view takes the place that it is given)
    public object Icon { get; set; }
    public SizeToContent SizeToContent { get; set; }
    public bool CanResize { get; set; } = true;
    public bool ShowInTaskbar { get; set; } = true;
    public bool Topmost { get; set; }
    public WindowStartupLocation WindowStartupLocation { get; set; }
    public SystemDecorations SystemDecorations { get; set; } = SystemDecorations.Full;
    public PixelPoint Position { get; set; }
#pragma warning disable CS0067
    public event EventHandler<PixelPointEventArgs> PositionChanged;
#pragma warning restore CS0067

    /// <summary>The main view is always in full screen (the Back key shows the menu: Views/MainWindow.Mobile.cs).</summary>
    public WindowState WindowState { get; set; } = WindowState.FullScreen;

    public MobileWindow Owner { get; private set; }
    public bool IsActive { get; internal set; }
    /// <summary>True for the main view (shown by the platform, not in a tab).</summary>
    public bool IsMainView { get; protected set; }
    /// <summary>Opened (with Show or ShowDialog) and not closed.</summary>
    public bool IsOpen { get; private set; }

    public event EventHandler Opened;
    public event EventHandler<MobileWindowClosingEventArgs> Closing;
    public event EventHandler Closed;
    public event EventHandler Activated;
    public event EventHandler Deactivated;

    TaskCompletionSource<object> _dialog;
    bool _openedRaised;

    public MobileWindow()
    {
        // like a window not shown yet (the code tests IsVisible before Show)
        IsVisible = false;
        // the sizes given for the PC are not for the phone: the view takes the place of its tab
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WidthProperty || e.Property == HeightProperty || e.Property == MinWidthProperty ||
                e.Property == MinHeightProperty || e.Property == MaxWidthProperty || e.Property == MaxHeightProperty)
                Dispatcher.UIThread.Post(ClearSizes);
        };
    }

    void ClearSizes()
    {
        ClearValue(WidthProperty);
        ClearValue(HeightProperty);
        ClearValue(MinWidthProperty);
        ClearValue(MinHeightProperty);
        ClearValue(MaxWidthProperty);
        ClearValue(MaxHeightProperty);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ClearSizes();
        if (!_openedRaised && (IsMainView || IsOpen))
        {
            _openedRaised = true;
            // like Window.Opened: once the view is in place
            Dispatcher.UIThread.Post(() => OnOpened(EventArgs.Empty), DispatcherPriority.Loaded);
        }
    }

    protected virtual void OnOpened(EventArgs e) => Opened?.Invoke(this, e);
    protected virtual void OnClosing(MobileWindowClosingEventArgs e) => Closing?.Invoke(this, e);
    protected virtual void OnClosed(EventArgs e) => Closed?.Invoke(this, e);

    // ------------------------------------------------------------------ services of the TopLevel
    public IStorageProvider StorageProvider => TopLevel.GetTopLevel(this)?.StorageProvider ?? TopLevel.GetTopLevel(Host as Visual)?.StorageProvider;
    public IClipboard Clipboard => TopLevel.GetTopLevel(this)?.Clipboard ?? TopLevel.GetTopLevel(Host as Visual)?.Clipboard;
    public Screens Screens => TopLevel.GetTopLevel(this)?.Screens;
    public IFocusManager FocusManager => TopLevel.GetTopLevel(this)?.FocusManager;
    public ILauncher Launcher => TopLevel.GetTopLevel(this)?.Launcher;
    public double RenderScaling => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
    public IPlatformHandle TryGetPlatformHandle() => null;

    // ------------------------------------------------------------------ show, close
    public void Show() => Show(null);

    public void Show(MobileWindow owner)
    {
        if (IsMainView)
            return;
        if (IsOpen)
        {
            Activate();
            return;
        }
        Owner = owner;
        IsOpen = true;
        IsVisible = true;
        if (Host == null)
            throw new InvalidOperationException(Lang.T("Mobile.NoMainViewShowWindow"));
        Host.ShowWindow(this);
        if (!_openedRaised && VisualRoot != null)
        {
            _openedRaised = true;
            Dispatcher.UIThread.Post(() => OnOpened(EventArgs.Empty), DispatcherPriority.Loaded);
        }
    }

    public Task ShowDialog(MobileWindow owner) => ShowDialog<object>(owner);

    public async Task<T> ShowDialog<T>(MobileWindow owner)
    {
        _dialog = new TaskCompletionSource<object>();
        Show(owner);
        object result = await _dialog.Task;
        return result is T t ? t : default;
    }

    public void Activate()
    {
        if (IsOpen && !IsMainView)
            Host?.ActivateWindow(this);
    }

    public void Hide() => Close();

    public void Close() => Close(null);

    public void Close(object dialogResult)
    {
        if (!IsOpen && !IsMainView)
            return;
        MobileWindowClosingEventArgs args = new();
        OnClosing(args);
        if (args.Cancel)
            return;
        if (IsMainView)
        {
            OnClosed(EventArgs.Empty);
            ExitApplication?.Invoke();
            return;
        }
        IsOpen = false;
        IsVisible = false;
        Host?.RemoveWindow(this);
        OnClosed(EventArgs.Empty);
        TaskCompletionSource<object> dialog = _dialog;
        _dialog = null;
        dialog?.TrySetResult(dialogResult);
    }

    /// <summary>The tab of the view is shown (true) or another one (false).</summary>
    internal void SetActive(bool active)
    {
        if (IsActive == active)
            return;
        IsActive = active;
        (active ? Activated : Deactivated)?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The application goes in the background (false) or comes back (true): for the main view.</summary>
    public void RaiseAppActivation(bool active) => SetActive(active);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TitleProperty && IsOpen)
            Host?.TitleChanged(this);
    }
}
#endif
