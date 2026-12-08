using Winna.Core.Playback;
using Xunit;

namespace Winna.Core.Tests;

public sealed class TimeDisplayTests
{
    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(59.9, "00:59")]
    [InlineData(61, "01:01")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3661, "1:01:01")]
    [InlineData(-1, "--:--")]
    [InlineData(double.NaN, "--:--")]
    [InlineData(double.PositiveInfinity, "--:--")]
    [InlineData(double.MaxValue, "--:--")]
    public void Format_ReturnsExpectedValue(double seconds, string expected)
    {
        Assert.Equal(expected, TimeDisplay.Format(seconds));
    }
}
