using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;

namespace MinimalistVideoPlayer.Services;

public enum PlaybackState { Idle, Opening, Playing, Paused, Stopped, Ended, Error }

public sealed record TrackEntry(int Id, string Name, bool IsSelected);

public sealed class MediaInfoData
{
    public string FileName = "";
    public string Location = "";
    public long FileSizeBytes;
    public int Width, Height;
    public double FrameRate;
    public string VideoCodec = "";
    public string AudioCodec = "";
    public int AudioChannels;
    public int AudioSampleRate;
    public string AspectRatio = "";
    public long DurationMs;
}

/// <summary>
/// Thin wrapper around LibVLC. Contains no UI types. Events are raised on LibVLC's own threads,
/// so the caller must marshal to the UI thread.
/// </summary>
public sealed class PlayerService : IDisposable
{
    public static readonly string[] SupportedExtensions =
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".mpeg", ".mpg",
        ".m4v", ".3gp", ".ts", ".mts", ".m2ts", ".vob"
    };

    public static readonly string[] SubtitleExtensions = { ".srt", ".ass", ".ssa", ".sub", ".idx", ".vtt" };

    LibVLC? _lib;
    MediaPlayer? _player;
    Media? _media;
    long _pendingSeekMs;
    int _rotation;
    bool _disposed;
    int _lastSpuBeforeOff = -1;

    public MediaPlayer? Player => _player;
    public string? CurrentPath { get; private set; }
    public bool Loop { get; set; }
    public int Rotation => _rotation;
    public PlaybackState State { get; private set; } = PlaybackState.Idle;
    public bool HardwareRequested { get; }

    public event Action<PlaybackState>? StateChanged;
    public event Action<long>? TimeChanged;
    public event Action<long>? LengthChanged;
    public event Action<string>? ErrorOccurred;
    public event Action? TracksMayHaveChanged;

    public PlayerService(bool hardwareAcceleration, string subtitleSize)
    {
        HardwareRequested = hardwareAcceleration;
        Core.Initialize();   // loads the bundled libvlc from the "libvlc" folder next to the .exe

        string fontSize = subtitleSize switch { "Small" => "20", "Large" => "12", _ => "16" };
        string[] full =
        {
            "--no-video-title-show", "--no-snapshot-preview", "--no-stats", "--no-osd",
            "--snapshot-format=png", "--no-metadata-network-access",
            "--freetype-rel-fontsize=" + fontSize,
            hardwareAcceleration ? "--avcodec-hw=any" : "--avcodec-hw=none"
        };
        try
        {
            _lib = new LibVLC(full);
        }
        catch (Exception ex)
        {
            // An option may not exist in this LibVLC build: retry with the bare minimum.
            Log.Error("LibVLC rejected the option set, retrying with minimal options", ex);
            _lib = new LibVLC("--no-video-title-show", hardwareAcceleration ? "--avcodec-hw=any" : "--avcodec-hw=none");
        }

        _player = new MediaPlayer(_lib);
        _player.Playing += (_, _) => OnPlaying();
        _player.Paused += (_, _) => SetState(PlaybackState.Paused);
        _player.Stopped += (_, _) => { if (State != PlaybackState.Opening) SetState(PlaybackState.Stopped); };
        _player.EndReached += (_, _) => ThreadPool.QueueUserWorkItem(_ => HandleEnded());
        _player.EncounteredError += (_, _) => RaiseError(
            "This video could not be played. The file may be damaged or use a format that is not supported.");
        _player.TimeChanged += (_, e) => TimeChanged?.Invoke(e.Time);
        _player.LengthChanged += (_, e) => LengthChanged?.Invoke(e.Length);
        _player.ESAdded += (_, _) => TracksMayHaveChanged?.Invoke();
        _player.ESSelected += (_, _) => TracksMayHaveChanged?.Invoke();
    }

    public static bool IsSupported(string path) =>
        Array.IndexOf(SupportedExtensions, Path.GetExtension(path).ToLowerInvariant()) >= 0;

    public static string SupportedExtensionsText =>
        string.Join(", ", Array.ConvertAll(SupportedExtensions, e => e.TrimStart('.').ToUpperInvariant()));

    void SetState(PlaybackState s)
    {
        State = s;
        StateChanged?.Invoke(s);
    }

    void RaiseError(string message)
    {
        State = PlaybackState.Error;
        Log.Error("Playback engine error");
        ErrorOccurred?.Invoke(message);
        StateChanged?.Invoke(PlaybackState.Error);
    }

    void OnPlaying()
    {
        long pending = Interlocked.Exchange(ref _pendingSeekMs, 0);
        if (pending > 0)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { if (_player != null && !_disposed) _player.Time = pending; } catch { }
            });
        }
        SetState(PlaybackState.Playing);
        TracksMayHaveChanged?.Invoke();
    }

    void HandleEnded()
    {
        if (_disposed || _player == null || _media == null) return;
        try
        {
            if (Loop)
            {
                _player.Stop();
                _player.Play(_media);
            }
            else
            {
                SetState(PlaybackState.Ended);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Loop restart failed", ex);
        }
    }

    /// <summary>Opens and starts a video. Returns false with a friendly message when it cannot.</summary>
    public bool Open(string path, out string? error, int rotation = 0, long startMs = 0)
    {
        error = null;
        if (_disposed || _player == null || _lib == null) { error = "The player is not ready."; return false; }
        try
        {
            if (!File.Exists(path)) { error = "This file could not be found. It may have been moved or deleted."; return false; }
            if (!IsSupported(path))
            {
                error = "This file type is not supported. Supported types: " + SupportedExtensionsText + ".";
                return false;
            }
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { }

            string[] options = rotation switch
            {
                90 => new[] { ":video-filter=transform", ":transform-type=90" },
                180 => new[] { ":video-filter=transform", ":transform-type=180" },
                270 => new[] { ":video-filter=transform", ":transform-type=270" },
                _ => Array.Empty<string>()
            };

            var old = _media;
            _media = new Media(_lib, path, FromType.FromPath, options);
            CurrentPath = path;
            _rotation = rotation;
            Interlocked.Exchange(ref _pendingSeekMs, startMs);
            SetState(PlaybackState.Opening);
            if (!_player.Play(_media))
            {
                error = "The video engine could not start this file.";
                SetState(PlaybackState.Error);
                return false;
            }
            old?.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            error = "This file cannot be opened because access is denied.";
            return false;
        }
        catch (IOException)
        {
            error = "This file cannot be opened. It may be in use by another program.";
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("Open failed", ex);
            error = "Something went wrong while opening this video.";
            return false;
        }
    }

    public void Reopen(int rotation)
    {
        if (CurrentPath == null || _player == null) return;
        long t = Math.Max(0, _player.Time);
        Open(CurrentPath, out _, rotation, t);
    }

    public void Play()
    {
        if (_player == null || _media == null) return;
        if (State == PlaybackState.Ended || State == PlaybackState.Stopped) _player.Play(_media);
        else _player.SetPause(false);
    }

    public void Pause() { if (_player != null && _player.IsPlaying) _player.SetPause(true); }

    public void TogglePlayPause()
    {
        if (_player == null || _media == null) return;
        if (State == PlaybackState.Playing) Pause(); else Play();
    }

    public void Stop()
    {
        var p = _player;
        if (p == null || _media == null) return;
        Task.Run(() => { try { p.Stop(); } catch (Exception ex) { Log.Error("Stop failed", ex); } });
    }

    public long Length => _player?.Length ?? -1;
    public long Time => _player?.Time ?? -1;
    public bool CanSeek => _player != null && _player.IsSeekable;

    public void SeekTo(long ms)
    {
        if (_player == null || !CanSeek) return;
        long len = _player.Length;
        _player.Time = len > 0 ? Math.Clamp(ms, 0, Math.Max(0, len - 300)) : Math.Max(0, ms);
    }

    public void SeekBy(long deltaMs) => SeekTo(Time + deltaMs);
    public void SetRate(float rate) { _player?.SetRate(rate); }
    public void SetVolume(int percent) { if (_player != null) _player.Volume = Math.Clamp(percent, 0, 100); }
    public void SetMute(bool mute) { if (_player != null) _player.Mute = mute; }
    public void SetAspect(string? ratio) { if (_player != null) _player.AspectRatio = ratio; }
    public void NextFrame() { if (_player != null && _media != null) { if (State == PlaybackState.Playing) Pause(); _player.NextFrame(); } }

    // ---- tracks ----
    public List<TrackEntry> GetAudioTracks()
    {
        var list = new List<TrackEntry>();
        if (_player == null) return list;
        int cur = _player.AudioTrack;
        foreach (var t in _player.AudioTrackDescription) list.Add(new TrackEntry(t.Id, t.Name, t.Id == cur));
        return list;
    }

    public List<TrackEntry> GetSubtitleTracks()
    {
        var list = new List<TrackEntry>();
        if (_player == null) return list;
        int cur = _player.Spu;
        foreach (var t in _player.SpuDescription) list.Add(new TrackEntry(t.Id, t.Name, t.Id == cur));
        return list;
    }

    public void SelectAudio(int id) { _player?.SetAudioTrack(id); }
    public void SelectSubtitle(int id) { _player?.SetSpu(id); }

    public bool SubtitlesOn => _player != null && _player.Spu >= 0;

    public void ToggleSubtitles()
    {
        if (_player == null) return;
        if (_player.Spu >= 0)
        {
            _lastSpuBeforeOff = _player.Spu;
            _player.SetSpu(-1);
            return;
        }
        var tracks = _player.SpuDescription;
        int target = -1;
        foreach (var t in tracks) if (t.Id == _lastSpuBeforeOff) target = t.Id;
        if (target < 0) foreach (var t in tracks) if (t.Id >= 0) { target = t.Id; break; }
        if (target >= 0) _player.SetSpu(target);
    }

    /// <summary>Selects the next real subtitle track (skipping "Disable"), wrapping around.</summary>
    public string? NextSubtitleTrack()
    {
        if (_player == null) return null;
        var tracks = new List<TrackDescription>();
        foreach (var t in _player.SpuDescription) if (t.Id >= 0) tracks.Add(t);
        if (tracks.Count == 0) return null;
        int cur = _player.Spu, idx = tracks.FindIndex(t => t.Id == cur);
        var next = tracks[(idx + 1) % tracks.Count];
        _player.SetSpu(next.Id);
        return next.Name;
    }

    public bool LoadSubtitleFile(string path)
    {
        if (_player == null || _media == null || !File.Exists(path)) return false;
        try { return _player.AddSlave(MediaSlaveType.Subtitle, new Uri(path).AbsoluteUri, true); }
        catch (Exception ex) { Log.Error("Subtitle load failed", ex); return false; }
    }

    /// <summary>Subtitle delay in milliseconds (positive = subtitles appear later).</summary>
    public long SubtitleDelayMs
    {
        get => _player == null ? 0 : _player.SpuDelay / 1000;
        set { _player?.SetSpuDelay(value * 1000); }
    }

    public long AudioDelayMs
    {
        get => _player == null ? 0 : _player.AudioDelay / 1000;
        set { _player?.SetAudioDelay(value * 1000); }
    }

    // ---- screenshots ----
    public async Task<bool> SnapshotAsync(string pngPath)
    {
        var p = _player;
        if (p == null || _media == null) return false;
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<MediaPlayerSnapshotTakenEventArgs> handler = (_, _) => tcs.TrySetResult(true);
        p.SnapshotTaken += handler;
        try
        {
            if (!p.TakeSnapshot(0, pngPath, 0, 0)) return false;
            var finished = await Task.WhenAny(tcs.Task, Task.Delay(4000));
            return finished == tcs.Task && File.Exists(pngPath);
        }
        catch (Exception ex)
        {
            Log.Error("Snapshot failed", ex);
            return false;
        }
        finally
        {
            p.SnapshotTaken -= handler;
        }
    }

    // ---- information ----
    public MediaInfoData? ReadInfo()
    {
        var m = _media;
        var path = CurrentPath;
        if (m == null || path == null) return null;
        var info = new MediaInfoData { FileName = Path.GetFileName(path), Location = Path.GetDirectoryName(path) ?? "" };
        try { info.FileSizeBytes = new FileInfo(path).Length; } catch { }
        info.DurationMs = _player?.Length ?? -1;
        try
        {
            foreach (var t in m.Tracks)
            {
                if (t.TrackType == TrackType.Video && info.Width == 0)
                {
                    info.Width = (int)t.Data.Video.Width;
                    info.Height = (int)t.Data.Video.Height;
                    if (t.Data.Video.FrameRateDen > 0) info.FrameRate = (double)t.Data.Video.FrameRateNum / t.Data.Video.FrameRateDen;
                    info.VideoCodec = FriendlyCodec(t.Codec, true);
                    uint sn = t.Data.Video.SarNum == 0 ? 1u : t.Data.Video.SarNum;
                    uint sd = t.Data.Video.SarDen == 0 ? 1u : t.Data.Video.SarDen;
                    if (info.Height > 0) info.AspectRatio = AspectText((double)info.Width * sn / ((double)info.Height * sd));
                }
                else if (t.TrackType == TrackType.Audio && info.AudioCodec.Length == 0)
                {
                    info.AudioCodec = FriendlyCodec(t.Codec, false);
                    info.AudioChannels = (int)t.Data.Audio.Channels;
                    info.AudioSampleRate = (int)t.Data.Audio.Rate;
                }
            }
        }
        catch (Exception ex) { Log.Error("Reading track info failed", ex); }
        return info;
    }

    public static string AspectText(double ratio)
    {
        (string, double)[] common = { ("16:9", 16.0 / 9), ("4:3", 4.0 / 3), ("21:9", 21.0 / 9), ("1:1", 1.0), ("3:2", 1.5), ("9:16", 9.0 / 16), ("2.39:1", 2.39), ("1.85:1", 1.85) };
        foreach (var (name, r) in common) if (Math.Abs(ratio - r) < 0.02) return name;
        return ratio.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ":1";
    }

    public static string ChannelsText(int channels) => channels switch
    {
        1 => "Mono", 2 => "Stereo", 6 => "5.1 surround", 8 => "7.1 surround", > 0 => channels + " channels", _ => ""
    };

    static string FriendlyCodec(uint fourcc, bool video)
    {
        string code = Encoding.ASCII.GetString(BitConverter.GetBytes(fourcc)).Trim('\0', ' ').ToLowerInvariant();
        return code switch
        {
            "h264" or "avc1" => "H.264 / AVC",
            "hevc" or "hev1" or "hvc1" => "H.265 / HEVC",
            "av01" => "AV1",
            "vp80" => "VP8",
            "vp90" => "VP9",
            "mpgv" or "mp2v" => "MPEG-2 video",
            "mp4v" => "MPEG-4 video",
            "wmv3" or "wmv2" or "wmv1" => "Windows Media Video",
            "mp4a" => "AAC",
            "mpga" or "mp3 " or "mp3" => "MP3",
            "a52" or "ac-3" => "AC-3",
            "dts" or "dtsh" => "DTS",
            "opus" => "Opus",
            "vorb" => "Vorbis",
            "flac" => "FLAC",
            "wma2" or "wma1" => "Windows Media Audio",
            "" => "",
            _ => code.ToUpperInvariant()
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _player?.Stop(); } catch { }
        try { _player?.Dispose(); } catch { }
        try { _media?.Dispose(); } catch { }
        try { _lib?.Dispose(); } catch { }
        _player = null; _media = null; _lib = null;
    }
}
