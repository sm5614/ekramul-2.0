using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using MinimalistVideoPlayer.Controls;
using MinimalistVideoPlayer.Helpers;
using MinimalistVideoPlayer.Services;
using MinimalistVideoPlayer.ViewModels;

namespace MinimalistVideoPlayer;

public partial class MainWindow : Window
{
    public sealed record ShortcutRow(string Keys, string Description);

    readonly PlayerViewModel _vm;
    readonly PlayerService _svc;

    // One timer each, started only when needed (no continuous polling).
    readonly DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromMilliseconds(2500) };
    readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(1900) };
    readonly DispatcherTimer _hudTimer = new() { Interval = TimeSpan.FromMilliseconds(1300) };

    bool _controlsVisible = true;
    bool _panelOpen;
    string _panelTab = "Options";
    bool _tabSync;
    bool _overlayHooked;
    bool _fullscreen;
    Rect _restoreBounds;
    WindowState _restoreState = WindowState.Normal;
    Point _lastMouse;

    public string? StartupFile { get; set; }

    public MainWindow(PlayerViewModel vm, PlayerService svc)
    {
        InitializeComponent();
        _vm = vm;
        _svc = svc;

        // The overlay is hosted in its own transparent window, so give it its data explicitly.
        DataContext = vm;
        Overlay.DataContext = vm;
        VideoView.MediaPlayer = svc.Player;

        ShortcutList.ItemsSource = ShortcutMap.Reference.Select(r => new ShortcutRow(r.Keys, r.Description)).ToList();

        WireViewModel();
        WireControls();

        PreviewKeyDown += OnPreviewKeyDown;
        Drop += OnDrop;
        DragOver += OnDragOver;
        Overlay.Loaded += (_, _) => HookOverlayWindow();
        ContentRendered += OnContentRendered;
        StateChanged += OnWindowStateChanged;
        Activated += (_, _) => RestartHideTimer();
        Deactivated += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            // Focus moving between the main window and the video overlay window is not "leaving the app".
            if (!AppIsActive) { _hideTimer.Stop(); ShowControls(); }
        }));
        Closing += (_, _) => { _hideTimer.Stop(); _toastTimer.Stop(); _hudTimer.Stop(); };
        Closed += OnClosed;

        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (CanAutoHide()) HideControls();
        };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Fade(Toast, 0, 260); };
        _hudTimer.Tick += (_, _) => { _hudTimer.Stop(); Fade(VolumeHud, 0, 260); };
    }

    // ------------------------------------------------------------------ setup

    void WireViewModel()
    {
        _vm.ToastRequested += ShowToast;
        _vm.VolumeHudRequested += ShowVolumeHud;
        _vm.FullscreenToggleRequested += ToggleFullscreen;
        _vm.FullscreenExitRequested += ExitFullscreen;
        _vm.InfoRequested += () => TogglePanel("Info");
        _vm.ControlsRevealRequested += RevealControls;
        _vm.ThemeChanged += theme =>
        {
            App.ApplyTheme(theme);
            Fade(RootGrid, 1, 260, 0.55);
            Fade(Overlay, 1, 260, 0.55);
        };
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(PlayerViewModel.IsPlaying)) return;
            if (_vm.IsPlaying) RestartHideTimer(); else RevealControls();
        };

        _vm.PickVideoFile = () =>
        {
            var filter = "Video files|" + string.Join(";", PlayerService.SupportedExtensions.Select(e => "*" + e)) + "|All files|*.*";
            var dlg = new OpenFileDialog { Title = "Open video", Filter = filter, CheckFileExists = true, Multiselect = false };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        };
        _vm.PickSubtitleFile = () =>
        {
            var filter = "Subtitle files|" + string.Join(";", PlayerService.SubtitleExtensions.Select(e => "*" + e)) + "|All files|*.*";
            var dlg = new OpenFileDialog { Title = "Load subtitle file", Filter = filter, CheckFileExists = true };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        };
        _vm.PickScreenshotPath = suggested =>
        {
            var dlg = new SaveFileDialog
            {
                Title = "Save screenshot",
                Filter = "PNG image|*.png|JPEG image|*.jpg",
                FileName = suggested,
                DefaultExt = ".png",
                AddExtension = true,
                OverwritePrompt = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
            };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        };
    }

    void WireControls()
    {
        // Title-bar buttons
        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxButton.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        CloseButton.Click += (_, _) => Close();
        SettingsButton.Click += (_, _) => TogglePanel("Settings");
        MoreButton.Click += (_, _) => TogglePanel("Options");
        BarMoreButton.Click += (_, _) => TogglePanel("Options");
        PanelCloseButton.Click += (_, _) => ClosePanel();

        // Panel tabs
        foreach (var rb in new[] { TabOptions, TabSettings, TabShortcuts, TabInfo })
            rb.Checked += (s, _) => { if (!_tabSync && s is RadioButton r && r.Tag is string t) ShowTab(t); };
        ShowTab("Options");

        // Timeline + volume
        Timeline.DragStarted += () => _vm.BeginScrub();
        Timeline.ValueChangedByUser += r => _vm.ScrubTo(r);
        Timeline.DragCompleted += r => _vm.EndScrub(r);
        Timeline.HoverChanged += OnTimelineHover;
        VolumeSlider.ValueChangedByUser += r => _vm.SetVolumeRatio(r);

        // Mouse on the video area
        Overlay.MouseMove += OnOverlayMouseMove;
        Overlay.MouseLeftButtonDown += OnOverlayMouseDown;
        Overlay.MouseWheel += (_, e) =>
        {
            _vm.Execute(e.Delta > 0 ? ShortcutAction.VolumeUp5 : ShortcutAction.VolumeDown5);
            e.Handled = true;
        };
    }

    void OnContentRendered(object? sender, EventArgs e)
    {
        // Window opening animation
        Fade(RootGrid, 1, 320);
        Fade(Overlay, 1, 320);
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(HookOverlayWindow));
        Focus();
    }

    /// <summary>The overlay lives in its own window; it needs the same keyboard and drag-and-drop handling.</summary>
    void HookOverlayWindow()
    {
        if (_overlayHooked) return;
        var fw = GetWindow(Overlay);
        if (fw == null || ReferenceEquals(fw, this)) return;
        _overlayHooked = true;
        fw.PreviewKeyDown += OnPreviewKeyDown;
        fw.AllowDrop = true;
        fw.DragOver += OnDragOver;
        fw.Drop += OnDrop;

        if (StartupFile != null)
        {
            var path = StartupFile;
            StartupFile = null;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _vm.OpenFile(path)));
        }
    }

    void OnClosed(object? sender, EventArgs e)
    {
        try
        {
            VideoView.MediaPlayer = null;
            VideoView.Dispose();
        }
        catch (Exception ex) { Log.Error("Closing video view failed", ex); }
    }

    // ------------------------------------------------------------------ keyboard

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        if (Keyboard.FocusedElement is TextBox) return;               // never steal typing
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) return;     // leave Alt+F4 etc. alone
        if (!ShortcutMap.TryGet(e.Key, Keyboard.Modifiers, out var action)) return;

        if (e.IsRepeat && !ShortcutMap.IsRepeatable(action)) { e.Handled = true; return; }

        if (action == ShortcutAction.ExitFullscreen && !_fullscreen)
        {
            if (_panelOpen) { ClosePanel(); e.Handled = true; }
            return;
        }

        e.Handled = true;
        _vm.Execute(action);
        if (action != ShortcutAction.ToggleFullscreen && action != ShortcutAction.ExitFullscreen) RevealControls();
    }

    // ------------------------------------------------------------------ drag & drop

    void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0) _vm.OpenDropped(files);
        e.Handled = true;
    }

    // ------------------------------------------------------------------ mouse

    void OnOverlayMouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(Overlay);
        if (Math.Abs(p.X - _lastMouse.X) + Math.Abs(p.Y - _lastMouse.Y) < 2) return;   // ignore jitter
        _lastMouse = p;
        RevealControls();
    }

    void OnOverlayMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (SidePanel.IsMouseOver || ControlBar.IsMouseOver) return;
        if (e.ClickCount == 2)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }
        if (_panelOpen) ClosePanel();
    }

    void OnTimelineHover(double ratio, bool inside)
    {
        if (!inside) { Fade(HoverTip, 0, 120); return; }
        HoverTipText.Text = _vm.TimeAtRatio(ratio);
        HoverTip.UpdateLayout();
        var origin = Timeline.TranslatePoint(new Point(6 + ratio * Math.Max(0, Timeline.ActualWidth - 12), 0), Overlay);
        double x = Math.Clamp(origin.X - HoverTip.ActualWidth / 2, 8, Math.Max(8, Overlay.ActualWidth - HoverTip.ActualWidth - 8));
        HoverTip.Margin = new Thickness(x, 0, 0, ControlBar.ActualHeight + 24 + 8);
        Fade(HoverTip, 1, 90);
    }

    // ------------------------------------------------------------------ auto-hide controls

    static bool AppIsActive => Application.Current.Windows.OfType<Window>().Any(w => w.IsActive);

    bool CanAutoHide() => _vm.IsPlaying && !_panelOpen && !ControlBar.IsMouseOver;

    void RestartHideTimer()
    {
        _hideTimer.Stop();
        if (_vm.IsPlaying && !_panelOpen) _hideTimer.Start();
    }

    void RevealControls()
    {
        ShowControls();
        RestartHideTimer();
    }

    void ShowControls()
    {
        if (Overlay.Cursor != null) { Overlay.Cursor = null; Mouse.UpdateCursor(); }
        if (_controlsVisible) return;
        _controlsVisible = true;
        ControlBar.IsHitTestVisible = true;
        Fade(ControlBar, 1, 180);
        Slide(BarShift, TranslateTransform.YProperty, 0, 200);
    }

    void HideControls()
    {
        if (!_controlsVisible) return;
        _controlsVisible = false;
        ControlBar.IsHitTestVisible = false;
        Fade(ControlBar, 0, 240);
        Slide(BarShift, TranslateTransform.YProperty, 16, 240);
        Fade(HoverTip, 0, 100);
        if (_fullscreen) { Overlay.Cursor = Cursors.None; Mouse.UpdateCursor(); }
    }

    // ------------------------------------------------------------------ toast + volume HUD

    void ShowToast(string text)
    {
        ToastText.Text = text;
        Fade(Toast, 1, 140);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    void ShowVolumeHud(int volume, bool muted)
    {
        HudGlyph.Text = (muted || volume == 0) ? "\uE74F" : "\uE767";
        HudText.Text = muted ? "Muted" : volume + "%";
        HudFill.Width = muted ? 0 : volume * 1.2;
        Fade(VolumeHud, 1, 120);
        _hudTimer.Stop();
        _hudTimer.Start();
    }

    // ------------------------------------------------------------------ side panel

    void ShowTab(string tab)
    {
        _panelTab = tab;
        OptionsSection.Visibility = tab == "Options" ? Visibility.Visible : Visibility.Collapsed;
        SettingsSection.Visibility = tab == "Settings" ? Visibility.Visible : Visibility.Collapsed;
        ShortcutsSection.Visibility = tab == "Shortcuts" ? Visibility.Visible : Visibility.Collapsed;
        InfoSection.Visibility = tab == "Info" ? Visibility.Visible : Visibility.Collapsed;
        _tabSync = true;
        TabOptions.IsChecked = tab == "Options";
        TabSettings.IsChecked = tab == "Settings";
        TabShortcuts.IsChecked = tab == "Shortcuts";
        TabInfo.IsChecked = tab == "Info";
        _tabSync = false;
        PanelScroll.ScrollToTop();
    }

    void OpenPanel(string tab)
    {
        ShowTab(tab);
        _vm.RefreshTracks();
        _vm.RefreshInfo();
        _panelOpen = true;
        SidePanel.IsHitTestVisible = true;
        _hideTimer.Stop();
        ShowControls();
        Fade(SidePanel, 1, 180);
        Slide(PanelShift, TranslateTransform.XProperty, 0, 240);
    }

    void ClosePanel()
    {
        _panelOpen = false;
        SidePanel.IsHitTestVisible = false;
        Fade(SidePanel, 0, 160);
        Slide(PanelShift, TranslateTransform.XProperty, 380, 220);
        RestartHideTimer();
    }

    void TogglePanel(string tab)
    {
        if (_panelOpen && _panelTab == tab) ClosePanel(); else OpenPanel(tab);
    }

    // ------------------------------------------------------------------ window state / fullscreen

    void OnWindowStateChanged(object? sender, EventArgs e)
    {
        MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        MaxButton.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
        // A maximized chrome-less window extends past the screen edge by the resize border; pull it back in.
        RootGrid.Margin = (WindowState == WindowState.Maximized && !_fullscreen)
            ? SystemParameters.WindowResizeBorderThickness
            : new Thickness(0);
    }

    void ToggleFullscreen()
    {
        if (_fullscreen) ExitFullscreen(); else EnterFullscreen();
    }

    void EnterFullscreen()
    {
        if (_fullscreen) return;
        _restoreState = WindowState;
        _restoreBounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        var bounds = NativeMethods.GetMonitorBounds(this);   // measured before leaving the maximized state

        _fullscreen = true;
        _vm.IsFullscreen = true;

        var chrome = WindowChrome.GetWindowChrome(this);
        chrome.CaptionHeight = 0;
        chrome.ResizeBorderThickness = new Thickness(0);
        TitleBar.Visibility = Visibility.Collapsed;
        RootGrid.Margin = new Thickness(0);

        WindowState = WindowState.Normal;
        Left = bounds.Left; Top = bounds.Top; Width = bounds.Width; Height = bounds.Height;
        Topmost = true;
        RevealControls();
    }

    void ExitFullscreen()
    {
        if (!_fullscreen) return;
        _fullscreen = false;
        _vm.IsFullscreen = false;
        Topmost = false;

        var chrome = WindowChrome.GetWindowChrome(this);
        chrome.CaptionHeight = 40;
        chrome.ResizeBorderThickness = new Thickness(6);
        TitleBar.Visibility = Visibility.Visible;

        Left = _restoreBounds.Left; Top = _restoreBounds.Top;
        Width = _restoreBounds.Width; Height = _restoreBounds.Height;
        if (_restoreState == WindowState.Maximized) WindowState = WindowState.Maximized;
        OnWindowStateChanged(null, EventArgs.Empty);
        RevealControls();
    }

    // ------------------------------------------------------------------ animation helpers

    /// <summary>Honours the Windows "show animations" setting: when off, changes are instant.</summary>
    static TimeSpan Dur(int ms) => TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? ms : 0);

    static void Fade(UIElement element, double to, int ms, double? from = null)
    {
        var anim = new DoubleAnimation(to, Dur(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (from.HasValue) anim.From = from.Value;
        element.BeginAnimation(UIElement.OpacityProperty, anim);
    }

    static void Slide(TranslateTransform transform, DependencyProperty property, double to, int ms)
    {
        var anim = new DoubleAnimation(to, Dur(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        transform.BeginAnimation(property, anim);
    }
}
