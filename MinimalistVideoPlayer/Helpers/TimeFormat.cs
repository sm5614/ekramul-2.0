using System;

namespace MinimalistVideoPlayer.Helpers;

public static class TimeFormat
{
    /// <summary>Formats milliseconds as m:ss or h:mm:ss. Unknown (negative) values show as "--:--".</summary>
    public static string Format(long ms, bool unknownIfNegative = false)
    {
        if (ms < 0) return unknownIfNegative ? "--:--" : "0:00";
        var t = TimeSpan.FromMilliseconds(ms);
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>File-name friendly time, e.g. 01-02-03.</summary>
    public static string ForFile(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return $"{(int)t.TotalHours:00}-{t.Minutes:00}-{t.Seconds:00}";
    }

    public static long Clamp(long value, long min, long max) => value < min ? min : (value > max ? max : value);
}
