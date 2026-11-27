namespace MinimalistVideoPlayer.ViewModels;

public enum ShortcutAction
{
    PlayPause, SeekForward, SeekBackward, SeekForward30, SeekBackward30, GoToStart, GoToEnd,
    VolumeUp5, VolumeDown5, VolumeUp10, VolumeDown10, ToggleMute,
    ToggleFullscreen, ExitFullscreen,
    SpeedDown, SpeedUp, SpeedReset,
    OpenFile, Screenshot,
    ToggleSubtitles, SubtitleDelayUp, SubtitleDelayDown, NextSubtitleTrack,
    ToggleLoop, ShowInfo, FrameStep, AbRepeat
}
