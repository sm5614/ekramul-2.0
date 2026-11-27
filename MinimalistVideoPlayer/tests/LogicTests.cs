using MinimalistVideoPlayer.Helpers;
using MinimalistVideoPlayer.Services;
using Xunit;

public class LogicTests
{
    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65000, "1:05")]
    [InlineData(3725000, "1:02:05")]
    public void TimeFormat_Works(long ms, string expected) => Assert.Equal(expected, TimeFormat.Format(ms));

    [Fact] public void TimeFormat_UnknownLength() => Assert.Equal("--:--", TimeFormat.Format(-1, true));

    [Fact] public void Speed_StepsStayInAllowedList()
    {
        Assert.Equal(1.25f, SpeedSteps.Step(1.0f, +1));
        Assert.Equal(2.0f, SpeedSteps.Step(2.0f, +1));
        Assert.Equal(0.25f, SpeedSteps.Step(0.25f, -1));
        Assert.Equal(1.25f, SpeedSteps.Step(1.1f, +1));
    }

    [Fact] public void Settings_AreRepaired()
    {
        var s = new AppSettings { Theme = "Neon", DefaultVolume = 500, SeekSeconds = 7, DefaultSpeed = 3 };
        s.Sanitize();
        Assert.Equal("Dark", s.Theme);
        Assert.Equal(100, s.DefaultVolume);
        Assert.Equal(10, s.SeekSeconds);
        Assert.Equal(1.0, s.DefaultSpeed);
    }
}
