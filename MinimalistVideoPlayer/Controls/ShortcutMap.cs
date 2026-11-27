using System.Collections.Generic;
using System.Windows.Input;
using MinimalistVideoPlayer.ViewModels;

namespace MinimalistVideoPlayer.Controls;

/// <summary>
/// All default keyboard shortcuts live in this one table. A future version can load a user-edited
/// table from the settings file instead of using this default one.
/// </summary>
public static class ShortcutMap
{
    static readonly Dictionary<(Key, ModifierKeys), ShortcutAction> Map = new()
    {
        { (Key.Space, ModifierKeys.None), ShortcutAction.PlayPause },
        { (Key.Right, ModifierKeys.None), ShortcutAction.SeekForward },
        { (Key.Left, ModifierKeys.None), ShortcutAction.SeekBackward },
        { (Key.Right, ModifierKeys.Shift), ShortcutAction.SeekForward30 },
        { (Key.Left, ModifierKeys.Shift), ShortcutAction.SeekBackward30 },
        { (Key.Home, ModifierKeys.None), ShortcutAction.GoToStart },
        { (Key.End, ModifierKeys.None), ShortcutAction.GoToEnd },
        { (Key.Up, ModifierKeys.None), ShortcutAction.VolumeUp5 },
        { (Key.Down, ModifierKeys.None), ShortcutAction.VolumeDown5 },
        { (Key.Up, ModifierKeys.Control), ShortcutAction.VolumeUp10 },
        { (Key.Down, ModifierKeys.Control), ShortcutAction.VolumeDown10 },
        { (Key.M, ModifierKeys.None), ShortcutAction.ToggleMute },
        { (Key.F, ModifierKeys.None), ShortcutAction.ToggleFullscreen },
        { (Key.Escape, ModifierKeys.None), ShortcutAction.ExitFullscreen },
        { (Key.OemOpenBrackets, ModifierKeys.None), ShortcutAction.SpeedDown },
        { (Key.OemCloseBrackets, ModifierKeys.None), ShortcutAction.SpeedUp },
        { (Key.D0, ModifierKeys.None), ShortcutAction.SpeedReset },
        { (Key.NumPad0, ModifierKeys.None), ShortcutAction.SpeedReset },
        { (Key.O, ModifierKeys.Control), ShortcutAction.OpenFile },
        { (Key.S, ModifierKeys.Control), ShortcutAction.Screenshot },
        { (Key.V, ModifierKeys.None), ShortcutAction.ToggleSubtitles },
        { (Key.G, ModifierKeys.None), ShortcutAction.SubtitleDelayUp },
        { (Key.H, ModifierKeys.None), ShortcutAction.SubtitleDelayDown },
        { (Key.O, ModifierKeys.None), ShortcutAction.NextSubtitleTrack },
        { (Key.L, ModifierKeys.None), ShortcutAction.ToggleLoop },
        { (Key.I, ModifierKeys.None), ShortcutAction.ShowInfo },
        { (Key.OemPeriod, ModifierKeys.None), ShortcutAction.FrameStep },
        { (Key.A, ModifierKeys.None), ShortcutAction.AbRepeat },
    };

    /// <summary>Actions that make sense to repeat while a key is held down.</summary>
    static readonly HashSet<ShortcutAction> Repeatable = new()
    {
        ShortcutAction.SeekForward, ShortcutAction.SeekBackward, ShortcutAction.SeekForward30, ShortcutAction.SeekBackward30,
        ShortcutAction.VolumeUp5, ShortcutAction.VolumeDown5, ShortcutAction.VolumeUp10, ShortcutAction.VolumeDown10,
        ShortcutAction.SubtitleDelayUp, ShortcutAction.SubtitleDelayDown, ShortcutAction.FrameStep
    };

    public static bool TryGet(Key key, ModifierKeys modifiers, out ShortcutAction action)
    {
        var m = modifiers & (ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt);
        return Map.TryGetValue((key, m), out action);
    }

    public static bool IsRepeatable(ShortcutAction action) => Repeatable.Contains(action);

    public static readonly (string Keys, string Description)[] Reference =
    {
        ("Space", "Play / Pause"),
        ("→  /  ←", "Forward / back 10 seconds"),
        ("Shift + →  /  ←", "Forward / back 30 seconds"),
        ("Home  /  End", "Go to start / end"),
        ("↑  /  ↓", "Volume up / down 5%"),
        ("Ctrl + ↑  /  ↓", "Volume up / down 10%"),
        ("M", "Mute / unmute"),
        ("F  /  Esc", "Fullscreen on-off / exit fullscreen"),
        ("Double-click", "Toggle fullscreen"),
        ("[   ]   0", "Slower / faster / normal speed"),
        ("Ctrl + O", "Open a video"),
        ("Ctrl + S", "Save a screenshot"),
        ("V", "Subtitles on / off"),
        ("G  /  H", "Subtitle delay + / −"),
        ("O", "Next subtitle track"),
        ("L", "Loop on / off"),
        ("A", "A-B repeat: set A, set B, clear"),
        (".", "Next frame"),
        ("I", "Video information"),
    };
}
