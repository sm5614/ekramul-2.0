using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using MinimalistVideoPlayer.Helpers;
using MinimalistVideoPlayer.Services;

namespace MinimalistVideoPlayer.ViewModels;

public sealed class PlayerViewModel : ObservableObject, IDisposable
{
    readonly PlayerService _svc;
    readonly SettingsService _settings;
    readonly Action<Action> _post;   // marshals work to the UI thread

    // ---- hooks supplied by the window (keeps this class free of UI types) ----
    public Func<string?>? PickVideoFile;
    public Func<string?>? PickSubtitleFile;
    public Func<string, string?>? PickScreenshotPath;
    public event Action<string>? ToastRequested;
    public event Action<int, bool>? VolumeHudRequested;
    public event Action? FullscreenToggleRequested;
    public event Action? FullscreenExitRequested;
    public event Action<string>? ThemeChanged;
    public event Action? ControlsRevealRequested;

    static readonly (string Label, string? Ratio)[] Aspects =
        { ("Auto", null), ("16:9", "16:9"), ("4:3", "4:3"), ("21:9", "21:9"), ("1:1", "1:1") };

    int _aspectIndex;
    int _volume = 80;
    bool _muted;
    float _speed = 1f;
    bool _scrubbing;
    long _lengthMs = -1;
    long _abA = -1, _abB = -1;
    bool _hasPlayedOnce;

    public PlayerViewModel(PlayerService svc, SettingsService settings, Action<Action> post)
    {
        _svc = svc; _settings = settings; _post = post;
        var s = settings.Current;
        _volume = s.DefaultVolume;
        _speed = (float)s.DefaultSpeed;
        _speedText = SpeedSteps.Label(_speed);
        _themeValue = s.Theme;

        _svc.StateChanged += st => _post(() => OnState(st));
        _svc.TimeChanged += t => _post(() => OnTime(t));
        _svc.LengthChanged += l => _post(() => OnLength(l));
        _svc.ErrorOccurred += m => _post(() => { ToastRequested?.Invoke(m); });
        _svc.TracksMayHaveChanged += () => _post(RefreshTracks);

        OpenCommand = new RelayCommand(OpenDialog);
        PlayPauseCommand = new RelayCommand(() => Execute(ShortcutAction.PlayPause));
        StopCommand = new RelayCommand(Stop);
        SeekBackCommand = new RelayCommand(() => Execute(ShortcutAction.SeekBackward));
        SeekForwardCommand = new RelayCommand(() => Execute(ShortcutAction.SeekForward));
        MuteCommand = new RelayCommand(() => Execute(ShortcutAction.ToggleMute));
        FullscreenCommand = new RelayCommand(() => FullscreenToggleRequested?.Invoke());
        CycleSpeedCommand = new RelayCommand(CycleSpeed);
        ScreenshotCommand = new RelayCommand(() => Execute(ShortcutAction.Screenshot));
        FrameStepCommand = new RelayCommand(() => Execute(ShortcutAction.FrameStep));
        LoopCommand = new RelayCommand(() => Execute(ShortcutAction.ToggleLoop));
        AbCommand = new RelayCommand(() => Execute(ShortcutAction.AbRepeat));
        AspectCommand = new RelayCommand(CycleAspect);
        RotateCommand = new RelayCommand(Rotate);
        LoadSubtitleCommand = new RelayCommand(LoadSubtitle);
        SubDelayUpCommand = new RelayCommand(() => Execute(ShortcutAction.SubtitleDelayUp));
        SubDelayDownCommand = new RelayCommand(() => Execute(ShortcutAction.SubtitleDelayDown));
        AudioDelayUpCommand = new RelayCommand(() => ChangeAudioDelay(+50));
        AudioDelayDownCommand = new RelayCommand(() => ChangeAudioDelay(-50));
        ToggleSubtitlesCommand = new RelayCommand(() => Execute(ShortcutAction.ToggleSubtitles));
        DefaultVolumeUpCommand = new RelayCommand(() => ChangeDefaultVolume(+5));
        DefaultVolumeDownCommand = new RelayCommand(() => ChangeDefaultVolume(-5));
        DefaultSpeedUpCommand = new RelayCommand(() => ChangeDefaultSpeed(+1));
        DefaultSpeedDownCommand = new RelayCommand(() => ChangeDefaultSpeed(-1));
        SeekIntervalCommand = new RelayCommand(CycleSeekInterval);
        HardwareToggleCommand = new RelayCommand(ToggleHardware);
        SetSubtitleSizeCommand = new RelayCommand(p => { if (p is string size) SetSubtitleSize(size); });
        UpdateDerived();
    }

    // ---- commands ----
    public ICommand OpenCommand { get; }
    public ICommand PlayPauseCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand SeekBackCommand { get; }
    public ICommand SeekForwardCommand { get; }
    public ICommand MuteCommand { get; }
    public ICommand FullscreenCommand { get; }
    public ICommand CycleSpeedCommand { get; }
    public ICommand ScreenshotCommand { get; }
    public ICommand FrameStepCommand { get; }
    public ICommand LoopCommand { get; }
    public ICommand AbCommand { get; }
    public ICommand AspectCommand { get; }
    public ICommand RotateCommand { get; }
    public ICommand LoadSubtitleCommand { get; }
    public ICommand SubDelayUpCommand { get; }
    public ICommand SubDelayDownCommand { get; }
    public ICommand AudioDelayUpCommand { get; }
    public ICommand AudioDelayDownCommand { get; }
    public ICommand ToggleSubtitlesCommand { get; }
    public ICommand DefaultVolumeUpCommand { get; }
    public ICommand DefaultVolumeDownCommand { get; }
    public ICommand DefaultSpeedUpCommand { get; }
    public ICommand DefaultSpeedDownCommand { get; }
    public ICommand SeekIntervalCommand { get; }
    public ICommand HardwareToggleCommand { get; }
    public ICommand SetSubtitleSizeCommand { get; }

    // ---- bindable state ----
    string _title = "Minimalist Video Player";
    public string Title { get => _title; private set => SetProperty(ref _title, value); }

    bool _hasMedia;
    public bool HasMedia { get => _hasMedia; private set { if (SetProperty(ref _hasMedia, value)) Raise(nameof(ShowIdleScreen)); } }
    public bool ShowIdleScreen => !_hasMedia;

    bool _isPlaying;
    public bool IsPlaying { get => _isPlaying; private set { if (SetProperty(ref _isPlaying, value)) Raise(nameof(PlayGlyph)); } }
    public string PlayGlyph => _isPlaying ? "\uE769" : "\uE768";

    double _progress;
    public double Progress { get => _progress; private set => SetProperty(ref _progress, value); }

    string _currentTimeText = "0:00";
    public string CurrentTimeText { get => _currentTimeText; private set => SetProperty(ref _currentTimeText, value); }

    string _durationText = "--:--";
    public string DurationText { get => _durationText; private set => SetProperty(ref _durationText, value); }

    public int VolumePercent => _volume;
    public double VolumeRatio => _volume / 100.0;
    public bool IsMuted => _muted;
    public string VolumeGlyph => (_muted || _volume == 0) ? "\uE74F" : "\uE767";
    public string VolumeText => _muted ? "Muted" : _volume + "%";

    string _speedText;
    public string SpeedText { get => _speedText; private set => SetProperty(ref _speedText, value); }

    bool _isLoop;
    public bool IsLoop { get => _isLoop; private set { if (SetProperty(ref _isLoop, value)) Raise(nameof(LoopText)); } }
    public string LoopText => _isLoop ? "Loop: On" : "Loop: Off";

    string _aspectText = "Aspect: Auto";
    public string AspectText { get => _aspectText; private set => SetProperty(ref _aspectText, value); }

    string _rotationText = "Rotate: 0°";
    public string RotationText { get => _rotationText; private set => SetProperty(ref _rotationText, value); }

    string _abText = "A-B repeat: Off";
    public string AbText { get => _abText; private set => SetProperty(ref _abText, value); }

    string _subDelayText = "0 ms";
    public string SubDelayText { get => _subDelayText; private set => SetProperty(ref _subDelayText, value); }

    string _audioDelayText = "0 ms";
    public string AudioDelayText { get => _audioDelayText; private set => SetProperty(ref _audioDelayText, value); }

    bool _isFullscreen;
    public bool IsFullscreen { get => _isFullscreen; set { if (SetProperty(ref _isFullscreen, value)) Raise(nameof(FullscreenGlyph)); } }
    public string FullscreenGlyph => _isFullscreen ? "\uE73F" : "\uE740";

    public ObservableCollection<TrackItem> AudioTracks { get; } = new();
    public ObservableCollection<TrackItem> SubtitleTracks { get; } = new();
    public ObservableCollection<InfoRow> InfoRows { get; } = new();

    public string SupportedFormats => PlayerService.SupportedExtensionsText;
    public bool IsScrubbing => _scrubbing;

    // ---- settings-facing state ----
    string _themeValue;
    public bool ThemeIsDark { get => _themeValue == "Dark"; set { if (value) SetTheme("Dark"); } }
    public bool ThemeIsLight { get => _themeValue == "Light"; set { if (value) SetTheme("Light"); } }
    public bool ThemeIsSystem { get => _themeValue == "System"; set { if (value) SetTheme("System"); } }
    public string DefaultVolumeText => _settings.Current.DefaultVolume + "%";
    public string DefaultSpeedText => SpeedSteps.Label((float)_settings.Current.DefaultSpeed);
    public string SeekIntervalText => _settings.Current.SeekSeconds + " seconds";
    public string BackLabel => "\u21BA " + _settings.Current.SeekSeconds;
    public string ForwardLabel => _settings.Current.SeekSeconds + " \u21BB";
    public bool HardwareEnabled => _settings.Current.HardwareAcceleration;
    public string HardwareStatusText => (_settings.Current.HardwareAcceleration ? "Requested: on" : "Requested: off")
        + (_settings.Current.HardwareAcceleration == _svc.HardwareRequested ? "" : " (applies next time you start the player)");
    public bool SubSizeSmall { get => _settings.Current.SubtitleSize == "Small"; set { if (value) SetSubtitleSize("Small"); } }
    public bool SubSizeNormal { get => _settings.Current.SubtitleSize == "Normal"; set { if (value) SetSubtitleSize("Normal"); } }
    public bool SubSizeLarge { get => _settings.Current.SubtitleSize == "Large"; set { if (value) SetSubtitleSize("Large"); } }

    // ---- file opening ----
    void OpenDialog()
    {
        var path = PickVideoFile?.Invoke();
        if (!string.IsNullOrEmpty(path)) OpenFile(path);
    }

    public void OpenFile(string path)
    {
        if (!_svc.Open(path, out var error))
        {
            ToastRequested?.Invoke(error ?? "This file could not be opened.");
            return;
        }
        _abA = _abB = -1; AbText = "A-B repeat: Off";
        _hasPlayedOnce = false;
        HasMedia = true;
        Title = Path.GetFileNameWithoutExtension(path);
        CurrentTimeText = "0:00"; Progress = 0; DurationText = "--:--";
        RotationText = "Rotate: " + _svc.Rotation + "°";
        RefreshInfo();
    }

    public void OpenDropped(string[] paths)
    {
        foreach (var p in paths)
        {
            if (Directory.Exists(p)) continue;
            OpenFile(p);
            return;
        }
        ToastRequested?.Invoke("Please drop a video file.");
    }

    // ---- engine events (already on UI thread) ----
    void OnState(PlaybackState st)
    {
        IsPlaying = st == PlaybackState.Playing || st == PlaybackState.Opening;
        if (st == PlaybackState.Playing)
        {
            ApplyPlayerState();
            RefreshInfo();
            RefreshTracks();
        }
        else if (st == PlaybackState.Ended || st == PlaybackState.Stopped)
        {
            Progress = st == PlaybackState.Ended ? 1 : 0;
            if (st == PlaybackState.Stopped) CurrentTimeText = "0:00";
        }
        if (st != PlaybackState.Playing) ControlsRevealRequested?.Invoke();
        if (st == PlaybackState.Error) { IsPlaying = false; }
    }

    void ApplyPlayerState()
    {
        _svc.SetVolume(_volume);
        _svc.SetMute(_muted);
        _svc.SetRate(_speed);
        _svc.SetAspect(Aspects[_aspectIndex].Ratio);
        if (!_hasPlayedOnce)
        {
            _hasPlayedOnce = true;
            if (_settings.Current.SubtitleDelayMs != 0) _svc.SubtitleDelayMs = _settings.Current.SubtitleDelayMs;
        }
        UpdateDerived();
    }

    void OnTime(long ms)
    {
        if (!_scrubbing)
        {
            CurrentTimeText = TimeFormat.Format(ms);
            if (_lengthMs > 0) Progress = Math.Clamp((double)ms / _lengthMs, 0, 1);
        }
        if (_abA >= 0 && _abB > _abA && ms >= _abB) _svc.SeekTo(_abA);
    }

    void OnLength(long ms)
    {
        _lengthMs = ms;
        DurationText = TimeFormat.Format(ms, true);
    }

    // ---- scrubbing (called by the timeline control) ----
    public void BeginScrub() { _scrubbing = true; }
    public void ScrubTo(double ratio)
    {
        if (_lengthMs > 0) CurrentTimeText = TimeFormat.Format((long)(ratio * _lengthMs));
    }
    public void EndScrub(double ratio)
    {
        _scrubbing = false;
        if (_lengthMs <= 0) return;
        _svc.SeekTo((long)(Math.Clamp(ratio, 0, 1) * _lengthMs));
        Progress = Math.Clamp(ratio, 0, 1);
    }
    public string TimeAtRatio(double ratio) => _lengthMs > 0 ? TimeFormat.Format((long)(ratio * _lengthMs)) : "--:--";

    // ---- the single entry point for every shortcut ----
    public void Execute(ShortcutAction action)
    {
        int seek = _settings.Current.SeekSeconds * 1000;
        switch (action)
        {
            case ShortcutAction.PlayPause:
                if (!_hasMedia) { OpenDialog(); break; }
                _svc.TogglePlayPause();
                break;
            case ShortcutAction.SeekForward: SeekBy(+seek); break;
            case ShortcutAction.SeekBackward: SeekBy(-seek); break;
            case ShortcutAction.SeekForward30: SeekBy(+30000); break;
            case ShortcutAction.SeekBackward30: SeekBy(-30000); break;
            case ShortcutAction.GoToStart: if (_hasMedia) _svc.SeekTo(0); break;
            case ShortcutAction.GoToEnd: if (_hasMedia && _lengthMs > 0) _svc.SeekTo(_lengthMs); break;
            case ShortcutAction.VolumeUp5: ChangeVolume(+5); break;
            case ShortcutAction.VolumeDown5: ChangeVolume(-5); break;
            case ShortcutAction.VolumeUp10: ChangeVolume(+10); break;
            case ShortcutAction.VolumeDown10: ChangeVolume(-10); break;
            case ShortcutAction.ToggleMute:
                _muted = !_muted; _svc.SetMute(_muted); UpdateVolumeProps();
                VolumeHudRequested?.Invoke(_volume, _muted);
                break;
            case ShortcutAction.ToggleFullscreen: FullscreenToggleRequested?.Invoke(); break;
            case ShortcutAction.ExitFullscreen: FullscreenExitRequested?.Invoke(); break;
            case ShortcutAction.SpeedDown: SetSpeed(SpeedSteps.Step(_speed, -1)); break;
            case ShortcutAction.SpeedUp: SetSpeed(SpeedSteps.Step(_speed, +1)); break;
            case ShortcutAction.SpeedReset: SetSpeed(1.0f); break;
            case ShortcutAction.OpenFile: OpenDialog(); break;
            case ShortcutAction.Screenshot: _ = TakeScreenshotAsync(); break;
            case ShortcutAction.ToggleSubtitles:
                if (!_hasMedia) break;
                _svc.ToggleSubtitles();
                ToastRequested?.Invoke(_svc.SubtitlesOn ? "Subtitles on" : "Subtitles off");
                RefreshTracks();
                break;
            case ShortcutAction.SubtitleDelayUp: ChangeSubDelay(+100); break;
            case ShortcutAction.SubtitleDelayDown: ChangeSubDelay(-100); break;
            case ShortcutAction.NextSubtitleTrack:
                if (!_hasMedia) break;
                var name = _svc.NextSubtitleTrack();
                ToastRequested?.Invoke(name == null ? "No subtitle tracks" : "Subtitles: " + name);
                RefreshTracks();
                break;
            case ShortcutAction.ToggleLoop:
                _svc.Loop = !_svc.Loop; IsLoop = _svc.Loop;
                ToastRequested?.Invoke(LoopText);
                break;
            case ShortcutAction.ShowInfo: InfoRequested?.Invoke(); break;
            case ShortcutAction.FrameStep: if (_hasMedia) _svc.NextFrame(); break;
            case ShortcutAction.AbRepeat: CycleAb(); break;
        }
    }

    public event Action? InfoRequested;

    void SeekBy(long deltaMs)
    {
        if (!_hasMedia) return;
        if (!_svc.CanSeek) { ToastRequested?.Invoke("This video cannot be seeked."); return; }
        _svc.SeekBy(deltaMs);
    }

    void Stop()
    {
        if (!_hasMedia) return;
        _svc.Stop();
    }

    void ChangeVolume(int delta)
    {
        _volume = Math.Clamp(_volume + delta, 0, 100);
        if (_muted && delta > 0) _muted = false;
        _svc.SetVolume(_volume); _svc.SetMute(_muted);
        UpdateVolumeProps();
        VolumeHudRequested?.Invoke(_volume, _muted);
    }

    /// <summary>Called by the volume slider (ratio 0..1).</summary>
    public void SetVolumeRatio(double ratio)
    {
        _volume = (int)Math.Round(Math.Clamp(ratio, 0, 1) * 100);
        if (_muted && _volume > 0) _muted = false;
        _svc.SetVolume(_volume); _svc.SetMute(_muted);
        UpdateVolumeProps();
    }

    void UpdateVolumeProps()
    {
        Raise(nameof(VolumePercent)); Raise(nameof(VolumeRatio)); Raise(nameof(IsMuted));
        Raise(nameof(VolumeGlyph)); Raise(nameof(VolumeText));
    }

    void SetSpeed(float speed)
    {
        _speed = speed;
        _svc.SetRate(speed);
        SpeedText = SpeedSteps.Label(speed);
        ToastRequested?.Invoke("Speed " + SpeedText);
    }

    void CycleSpeed()
    {
        int i = SpeedSteps.NearestIndex(_speed);
        SetSpeed(SpeedSteps.Values[(i + 1) % SpeedSteps.Values.Length]);
    }

    void CycleAspect()
    {
        _aspectIndex = (_aspectIndex + 1) % Aspects.Length;
        _svc.SetAspect(Aspects[_aspectIndex].Ratio);
        AspectText = "Aspect: " + Aspects[_aspectIndex].Label;
        ToastRequested?.Invoke(AspectText);
    }

    void Rotate()
    {
        if (!_hasMedia) return;
        int next = (_svc.Rotation + 90) % 360;
        _svc.Reopen(next);
        RotationText = "Rotate: " + next + "°";
        ToastRequested?.Invoke(RotationText);
    }

    void CycleAb()
    {
        if (!_hasMedia) return;
        long now = _svc.Time;
        if (_abA < 0) { _abA = now; AbText = "A-B repeat: A set (" + TimeFormat.Format(now) + ")"; }
        else if (_abB < 0)
        {
            if (now <= _abA + 500) { ToastRequested?.Invoke("Point B must be after point A."); return; }
            _abB = now; AbText = "A-B repeat: " + TimeFormat.Format(_abA) + " – " + TimeFormat.Format(_abB);
        }
        else { _abA = _abB = -1; AbText = "A-B repeat: Off"; }
        ToastRequested?.Invoke(AbText);
    }

    void ChangeSubDelay(int deltaMs)
    {
        if (!_hasMedia) return;
        _svc.SubtitleDelayMs += deltaMs;
        UpdateDerived();
        ToastRequested?.Invoke("Subtitle delay " + SubDelayText);
    }

    void ChangeAudioDelay(int deltaMs)
    {
        if (!_hasMedia) return;
        _svc.AudioDelayMs += deltaMs;
        UpdateDerived();
        ToastRequested?.Invoke("Audio delay " + AudioDelayText);
    }

    void UpdateDerived()
    {
        long sd = _svc.SubtitleDelayMs, ad = _svc.AudioDelayMs;
        SubDelayText = (sd > 0 ? "+" : "") + sd + " ms";
        AudioDelayText = (ad > 0 ? "+" : "") + ad + " ms";
        SpeedText = SpeedSteps.Label(_speed);
    }

    void LoadSubtitle()
    {
        if (!_hasMedia) { ToastRequested?.Invoke("Open a video first."); return; }
        var path = PickSubtitleFile?.Invoke();
        if (string.IsNullOrEmpty(path)) return;
        if (_svc.LoadSubtitleFile(path)) ToastRequested?.Invoke("Subtitle loaded");
        else ToastRequested?.Invoke("This subtitle file could not be loaded.");
        RefreshTracks();
    }

    // ---- tracks and info ----
    public void RefreshTracks()
    {
        AudioTracks.Clear();
        foreach (var t in _svc.GetAudioTracks()) AudioTracks.Add(new TrackItem(t.Id, t.Name, t.IsSelected, id => { _svc.SelectAudio(id); RefreshTracks(); }));
        SubtitleTracks.Clear();
        foreach (var t in _svc.GetSubtitleTracks()) SubtitleTracks.Add(new TrackItem(t.Id, t.Name, t.IsSelected, id => { _svc.SelectSubtitle(id); RefreshTracks(); }));
    }

    public void RefreshInfo()
    {
        InfoRows.Clear();
        var i = _svc.ReadInfo();
        if (i == null) return;
        void Add(string l, string v) { if (!string.IsNullOrWhiteSpace(v)) InfoRows.Add(new InfoRow(l, v)); }
        Add("File name", i.FileName);
        Add("Location", i.Location);
        if (i.FileSizeBytes > 0) Add("File size", FormatSize(i.FileSizeBytes));
        if (i.Width > 0) Add("Resolution", i.Width + " × " + i.Height);
        if (i.FrameRate > 0) Add("Frame rate", i.FrameRate.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " fps");
        Add("Video codec", i.VideoCodec);
        Add("Audio codec", i.AudioCodec);
        Add("Audio channels", PlayerService.ChannelsText(i.AudioChannels));
        Add("Aspect ratio", i.AspectRatio);
        if (i.DurationMs > 0) Add("Duration", TimeFormat.Format(i.DurationMs));
    }

    public static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes; int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return v.ToString(u == 0 ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + units[u];
    }

    // ---- screenshot ----
    async Task TakeScreenshotAsync()
    {
        if (!_hasMedia) { ToastRequested?.Invoke("Open a video first."); return; }
        string tmp = Path.Combine(Path.GetTempPath(), "mvp_" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            bool ok = await _svc.SnapshotAsync(tmp);   // grabs the decoded frame right now
            if (!ok) { ToastRequested?.Invoke("Screenshot failed. Please try again."); return; }
            string name = Path.GetFileNameWithoutExtension(_svc.CurrentPath ?? "video") + "_" + TimeFormat.ForFile(_svc.Time) + ".png";
            var dest = PickScreenshotPath?.Invoke(name);
            if (string.IsNullOrEmpty(dest)) return;
            ImageSaver.Save(tmp, dest);
            ToastRequested?.Invoke("Screenshot saved");
        }
        catch (Exception ex)
        {
            Log.Error("Screenshot save failed", ex);
            ToastRequested?.Invoke("The screenshot could not be saved.");
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    // ---- settings actions ----
    void SetTheme(string theme)
    {
        _themeValue = theme;
        _settings.Current.Theme = theme; _settings.Save();
        Raise(nameof(ThemeIsDark)); Raise(nameof(ThemeIsLight)); Raise(nameof(ThemeIsSystem));
        ThemeChanged?.Invoke(theme);
    }

    void ChangeDefaultVolume(int delta)
    {
        _settings.Current.DefaultVolume = Math.Clamp(_settings.Current.DefaultVolume + delta, 0, 100);
        _settings.Save(); Raise(nameof(DefaultVolumeText));
    }

    void ChangeDefaultSpeed(int dir)
    {
        _settings.Current.DefaultSpeed = SpeedSteps.Step((float)_settings.Current.DefaultSpeed, dir);
        _settings.Save(); Raise(nameof(DefaultSpeedText));
    }

    void CycleSeekInterval()
    {
        int i = Array.IndexOf(AppSettings.SeekChoices, _settings.Current.SeekSeconds);
        _settings.Current.SeekSeconds = AppSettings.SeekChoices[(i + 1) % AppSettings.SeekChoices.Length];
        _settings.Save(); Raise(nameof(SeekIntervalText)); Raise(nameof(BackLabel)); Raise(nameof(ForwardLabel));
    }

    void ToggleHardware()
    {
        _settings.Current.HardwareAcceleration = !_settings.Current.HardwareAcceleration;
        _settings.Save(); Raise(nameof(HardwareEnabled)); Raise(nameof(HardwareStatusText));
    }

    void SetSubtitleSize(string size)
    {
        _settings.Current.SubtitleSize = size; _settings.Save();
        Raise(nameof(SubSizeSmall)); Raise(nameof(SubSizeNormal)); Raise(nameof(SubSizeLarge));
        ToastRequested?.Invoke("Subtitle size applies next time you start the player");
    }

    public void Dispose() { /* PlayerService is owned and disposed by App */ }
}
