using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using MinimalistVideoPlayer.Services;
using MinimalistVideoPlayer.ViewModels;

namespace MinimalistVideoPlayer;

public partial class App : Application
{
    SettingsService? _settings;
    PlayerService? _player;
    PlayerViewModel? _vm;
    static string _themeSetting = "Dark";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI error", args.Exception);
            args.Handled = true;
            MessageBox.Show("Something unexpected happened, but the player is still running.\n\nIf this keeps happening, please close and reopen the player.",
                "Minimalist Video Player", MessageBoxButton.OK, MessageBoxImage.Information);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("Fatal error", args.ExceptionObject as Exception);

        _settings = new SettingsService();
        _settings.Load();
        ApplyTheme(_settings.Current.Theme);
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;

        try
        {
            _player = new PlayerService(_settings.Current.HardwareAcceleration, _settings.Current.SubtitleSize);
        }
        catch (Exception ex)
        {
            Log.Error("Video engine failed to start", ex);
            MessageBox.Show("The video engine could not start.\n\nPlease reinstall Minimalist Video Player. If the problem continues, make sure the 'libvlc' folder next to the program was not deleted by antivirus software.",
                "Minimalist Video Player", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        _vm = new PlayerViewModel(_player, _settings, action =>
        {
            if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(DispatcherPriority.Normal, action);
        });

        var window = new MainWindow(_vm, _player);
        if (e.Args.Length > 0 && File.Exists(e.Args[0])) window.StartupFile = e.Args[0];
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        try { _vm?.Dispose(); } catch { }
        try { _player?.Dispose(); } catch (Exception ex) { Log.Error("Engine shutdown error", ex); }
        base.OnExit(e);
    }

    void OnSystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (_themeSetting != "System" || e.Category != UserPreferenceCategory.General) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => ApplyTheme("System")));
    }

    /// <summary>Dark, Light, or System (follows the Windows app-mode setting).</summary>
    public static void ApplyTheme(string setting)
    {
        _themeSetting = setting;
        bool light = setting == "Light" || (setting == "System" && SystemUsesLightTheme());
        var dict = new ResourceDictionary
        {
            Source = new Uri(light ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative)
        };
        Current.Resources.MergedDictionaries[0] = dict;
    }

    static bool SystemUsesLightTheme()
    {
        try
        {
            var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1);
            return v is int i && i == 1;
        }
        catch { return false; }
    }
}
