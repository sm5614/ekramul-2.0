using System;

namespace MinimalistVideoPlayer.Helpers;

public static class SpeedSteps
{
    public static readonly float[] Values = { 0.25f, 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 1.75f, 2.0f };

    public static int NearestIndex(float speed)
    {
        int best = 0;
        float bestDiff = float.MaxValue;
        for (int i = 0; i < Values.Length; i++)
        {
            float d = Math.Abs(Values[i] - speed);
            if (d < bestDiff) { bestDiff = d; best = i; }
        }
        return best;
    }

    /// <summary>Moves one step up (+1) or down (-1); never leaves the allowed list.</summary>
    public static float Step(float current, int direction)
    {
        int i = Math.Clamp(NearestIndex(current) + Math.Sign(direction), 0, Values.Length - 1);
        return Values[i];
    }

    public static string Label(float speed) => speed.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + "×";
}
