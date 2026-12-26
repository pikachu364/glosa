using Glosa.Midi.Windows;

namespace Glosa.Tests;

public class WinMmPlatformTimerTests
{
    /// <summary>
    /// Windows 11 takes the request to honour the timer resolution, and to decide for itself
    /// again: a wrong structure or number would be refused, and nothing else would tell.
    /// </summary>
    [Fact]
    public void Windows11TakesTheRequestToKeepTheResolution()
    {
        Assert.SkipUnless(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000), "Windows 11 only");

        Assert.True(WinMmPlatformTimer.KeepResolution(true));
        Assert.True(WinMmPlatformTimer.KeepResolution(false));
    }
}
