using System.Runtime.InteropServices;

namespace Glosa.Midi.Windows;

/// <summary>
/// Raises the Windows system timer resolution while playing. Without this,
/// <c>Thread.Sleep</c> can overshoot by more than 15 ms, which is audible.
/// </summary>
/// <remarks>
/// Windows 11 ignores the raised resolution of a process whose windows are all minimised or
/// covered and which makes no sound of its own: a player sending to another program or to a
/// module, left in the background. It is asked not to, for as long as the song plays.
/// </remarks>
public sealed partial class WinMmPlatformTimer : Core.Playback.IPlatformTimer
{
    [LibraryImport("winmm.dll")]
    private static partial uint timeBeginPeriod(uint uPeriod);

    [LibraryImport("winmm.dll")]
    private static partial uint timeEndPeriod(uint uPeriod);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(
        nint process, int informationClass, in PowerThrottling information, uint size);

    /// <summary>PROCESS_POWER_THROTTLING_STATE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottling
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    private const int ProcessPowerThrottling = 4;
    private const uint IgnoreTimerResolution = 4;

    /// <summary>
    /// Has Windows honour the timer resolution whatever the windows are doing, or decide for
    /// itself again. False where it does not know the setting: before Windows 11, which has no
    /// need of it.
    /// </summary>
    internal static bool KeepResolution(bool keep)
    {
        // Controlled but not on: never ignore it. Not controlled: up to Windows.
        var state = new PowerThrottling { Version = 1, ControlMask = keep ? IgnoreTimerResolution : 0 };
        return SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, in state,
                                     (uint)Marshal.SizeOf<PowerThrottling>());
    }

    public IDisposable BeginHighResolution() => new Scope();

    private sealed class Scope : IDisposable
    {
        private const uint Period = 1;
        private bool _active;

        public Scope()
        {
            KeepResolution(true);
            _active = timeBeginPeriod(Period) == 0;
        }

        public void Dispose()
        {
            KeepResolution(false);
            if (!_active) return;
            _active = false;
            timeEndPeriod(Period);
        }
    }
}
