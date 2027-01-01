using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Glosa.App.Controls;
using Glosa.App.Services;
using Glosa.App.ViewModels;
using Glosa.App.Views;
using Glosa.Core.Emulation;

namespace Glosa.Tests;

public class NeedleMeterTests
{
    private const int Tick = 33;

    private static double Run(NeedleMotion motion, double held, int ms)
    {
        double needle = 0;
        for (int t = 0; t < ms; t += Tick) needle = motion.Move(0, held, Tick);
        return needle;
    }

    [Fact]
    public void TheNeedleJumpsUpAndStaysWhileTheNoteIsHeld()
    {
        var motion = new NeedleMotion();
        double first = motion.Move(100, 100, Tick);
        double peak = Run(motion, 100, 100);

        Assert.InRange(first, 40, 100);
        Assert.InRange(peak, 85, 100);
        Assert.Equal(100, Run(motion, 100, 5000), 0.5);
        // A softer one left of two.
        Assert.Equal(40, Run(motion, 40, 1000), 0.5);
    }

    [Fact]
    public void LetGoItFallsSmoothlyAllTheWayToRest()
    {
        var motion = new NeedleMotion();
        // Struck and let go between two looks, as a drum is.
        motion.Move(100, 0, Tick);
        double before = motion.Move(0, 0, Tick);
        Assert.InRange(before, 50, 100);
        for (int t = 0; t < 3000; t += Tick)
        {
            double now = motion.Move(0, 0, Tick);
            Assert.InRange(before - now, 0, 20);
            before = now;
        }
        Assert.Equal(0, before);
    }

    [Fact]
    public void ItIsDownAgainBetweenTwoDrumBeats()
    {
        var motion = new NeedleMotion();
        motion.Move(100, 0, Tick);
        Assert.InRange(Run(motion, 0, 350), 0, 10);
    }

    [Fact]
    public void ThePartThatCanBeHeardAtAllMovesIt()
    {
        Assert.Equal(NeedleMotion.Least, Run(new NeedleMotion(), 0.5, 2000), 0.5);
        Assert.Equal(0, Run(new NeedleMotion(), 0, 2000));
    }

    [Fact]
    public void ASofterNoteDoesNotPullItDownAndAHarderOneLiftsIt()
    {
        var motion = new NeedleMotion();
        motion.Move(100, 0, Tick);
        double before = motion.Move(0, 0, Tick);
        Assert.InRange(motion.Move(20, 0, Tick), before - 15, 100);
        Run(motion, 0, 500);
        Assert.InRange(motion.Move(100, 0, 200), 90, 100);
    }

    [Fact]
    public void ZeroIsAtTheLeftEndAndTheTopAtTheRight()
    {
        Assert.Equal(47, NeedleMeter.At(63.5, 40).X, 6);
        Assert.Equal(26, NeedleMeter.At(63.5, 40).Y, 6);
        Assert.Equal(94, NeedleMeter.At(0, 40).X + NeedleMeter.At(127, 40).X, 6);
        Assert.Equal(NeedleMeter.At(127, 40), NeedleMeter.At(500, 40));
        Assert.True(NeedleMeter.At(0, 40).X < NeedleMeter.At(1, 40).X);
    }

    [Fact]
    public void AStrikeIsKeptUntilItIsAskedForAtItsOwnLoudness()
    {
        var panel = new PanelState();
        DisplayPart part = panel.Part(0, 0);
        panel.Track(0, 0x7F07B0);
        panel.Track(0, 0x7F3C90);
        int loud = part.Level;
        panel.Track(0, 0x003C90);

        Assert.Equal(0, part.Level);
        Assert.Equal(loud, part.TakeStruck());
        Assert.Equal(0, part.TakeStruck());

        // A soft note over a loud one held is a soft strike.
        panel.Track(0, 0x7F3C90);
        part.TakeStruck();
        panel.Track(0, 0x204090);
        Assert.InRange(part.TakeStruck(), 1, loud / 4);
    }

    [Fact]
    public void TheNeedleGoesByTheVolumeSetByHand()
    {
        var panel = new PanelState();
        var volumes = new PartVolumes();
        var row = new PartRowViewModel(0, 0, panel, volumes,
                                       new ToneTracker(new CapturingSink(), panel, 0));
        panel.Track(0, 0x6407B0);
        panel.Track(0, 0x7F3C90);
        row.Refresh();
        for (int i = 0; i < 200; i++) row.MoveNeedle(Tick);
        double song = row.Needle;
        Assert.InRange(song, 10, 127);

        row.Volume = 50;
        for (int i = 0; i < 200; i++) row.MoveNeedle(Tick);
        Assert.Equal(song / 4, row.Needle, 0.5);

        row.FollowSong();
        panel.Track(0, 0x0007B0);
        row.Refresh();
        for (int i = 0; i < 200; i++) row.MoveNeedle(Tick);
        Assert.Equal(0, row.Needle);

        // Brought up by hand, a part the song has silent is heard.
        row.Volume = 100;
        for (int i = 0; i < 200; i++) row.MoveNeedle(Tick);
        Assert.Equal(song, row.Needle, 1.0);
    }

    [Theory]
    [InlineData(442, 2, 217)]
    [InlineData(100, 2, 200)]
    [InlineData(5000, 2, 300)]
    [InlineData(860, 2, 300)]
    [InlineData(860, 4, 211)]
    [InlineData(700, 4, 229)]
    public void WholeLinesOfMetersFillTheHeight(double height, int lines, double each)
        => Assert.Equal(each, MonitorView.MeterHeightFor(height, lines));

    [Fact]
    public void AnUprightSliderIsDraggedFinelyToo()
    {
        var values = new List<double>();
        double perPixel = 0;
        Headless.Run(() =>
        {
            var slider = new Slider
            {
                Height = 140, Maximum = 127, Value = 60, Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            };
            FineDrag.SetEnabled(slider, true);
            var window = new Window { Width = 100, Height = 300, Content = slider };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Track track = slider.FindDescendantOfType<Track>()!;
            perPixel = slider.Maximum / (track.Bounds.Height - track.Thumb!.Bounds.Height);
            Point at = track.Thumb.TranslatePoint(new Point(track.Thumb.Bounds.Width / 2, track.Thumb.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            foreach (int up in (int[])[0, 20])
            {
                at -= new Point(0, up);
                window.MouseMove(at, RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
                Dispatcher.UIThread.RunJobs();
                values.Add(slider.Value);
            }
            window.MouseUp(at, MouseButton.Left);
            window.Close();
        });

        Assert.Equal(60, values[0], 1.0);
        Assert.Equal(20 * perPixel * FineDrag.Fine, values[1] - values[0], 0.01);
    }
}

[Collection(ConfigFolder.Name)]
public class MonitorLookSettingTests : ConfigFolder
{
    [Fact]
    public void TheMonitorShowsKeyboardsUntilChosenOtherwiseAndTheChoiceIsKept()
    {
        Assert.Equal(MonitorLook.Keyboards, new AppSettings().MonitorLook);

        new AppSettings { MonitorLook = MonitorLook.Meters }.Save();

        Assert.Equal(MonitorLook.Meters, AppSettings.Load(out string? problem).MonitorLook);
        Assert.Null(problem);
    }
}
