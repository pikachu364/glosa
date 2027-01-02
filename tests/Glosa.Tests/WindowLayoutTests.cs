using Avalonia.Controls;
using Avalonia.LogicalTree;
using Glosa.App.Controls;
using Glosa.App.Services;
using Glosa.App.ViewModels;
using Glosa.App.Views;
using Glosa.Core.Emulation;
using Glosa.Core.Smf;
using Glosa.Core.Wrd;

namespace Glosa.Tests;

[Collection(Name)]
public class WindowLayoutTests : ConfigFolder
{
    public WindowLayoutTests()
        => File.WriteAllText(AppSettings.SettingsPath, "version: 1\nportMaps:\n- title: Default\n");

    [Fact]
    public void TheLayoutIsStandardUntilChosenOtherwiseAndTheChoiceIsKept()
    {
        Assert.Equal(WindowLayout.Standard, new AppSettings().WindowLayout);

        new AppSettings { WindowLayout = WindowLayout.Classic, MainPane = MainPane.Karaoke }.Save();

        AppSettings read = AppSettings.Load(out string? problem);
        Assert.Null(problem);
        Assert.Equal((WindowLayout.Classic, MainPane.Karaoke), (read.WindowLayout, read.MainPane));
    }

    [Fact]
    public void TheClassicLayoutShowsOnePaneAtATimeAndTheStandardOneThePlaylists() => Headless.Run(() =>
    {
        using var model = new MainViewModel();
        var window = new MainWindow { DataContext = model };
        Assert.Equal([typeof(PlaylistView)], Shown(window));

        // Chosen under the standard layout, it waits for the classic one.
        model.ShowsMonitor = true;
        Assert.Equal([typeof(PlaylistView)], Shown(window));

        model.WindowLayout = WindowLayout.Classic;
        Assert.Equal([typeof(MonitorView)], Shown(window));

        model.ShowsScore = true;
        Assert.Equal([typeof(ScoreView)], Shown(window));
        model.ShowsKaraoke = true;
        Assert.Equal([typeof(WrdView)], Shown(window));
        model.ShowsDocument = true;
        Assert.Equal([typeof(DocumentView)], Shown(window));
        model.ShowsList = true;
        Assert.Equal([typeof(PlaylistView)], Shown(window));

        // The button let go of as another is pressed chooses nothing.
        model.ShowsMonitor = false;
        Assert.Equal(MainPane.List, model.MainPane);

        model.ShowsMonitor = true;
        model.WindowLayout = WindowLayout.Standard;
        Assert.Equal([typeof(PlaylistView)], Shown(window));
    });

    private static IEnumerable<Type> Shown(MainWindow window)
        => window.GetLogicalDescendants().OfType<Panel>().Single(p => p.Name == "Centre")
                 .Children.Where(c => c.IsVisible).Select(c => c.GetType());

    [Fact]
    public void ThePlaceFollowsTheTempoAndTheTimeSignature()
    {
        // A bar of 3/4 at 120, then 6/8 at 60 quarter notes a minute.
        var bars = new BarMap(SmfReader.Read(new SmfBuilder(480).Track(t => t
            .Meta(0, MetaType.TimeSignature, [3, 2, 24, 8])
            .Meta(1440, MetaType.TimeSignature, [6, 3, 24, 8])
            .Meta(0, MetaType.Tempo, [0x0F, 0x42, 0x40])
            .End(1440 * 2)).Build()));

        Assert.Equal(3, bars.Bars);
        Assert.Equal(new SongPlace(120, 1, 1, 3), bars.PlaceAt(0));
        Assert.Equal(new SongPlace(120, 1, 3, 3), bars.PlaceAt(1_499_000));
        Assert.Equal(new SongPlace(60, 2, 1, 6), bars.PlaceAt(1_500_000));
        Assert.Equal(new SongPlace(60, 2, 2, 6), bars.PlaceAt(2_000_000));
        Assert.Equal(new SongPlace(60, 3, 6, 6), bars.PlaceAt(7_499_000));
    }

    [Fact]
    public void ABeatThatFallsBetweenTwoMicrosecondsIsNotCountedLate()
    {
        // 700,001 microseconds a quarter note, on a division it does not go into.
        MidiSequence song = SmfReader.Read(new SmfBuilder(96).Track(t =>
        {
            t.Meta(0, MetaType.Tempo, [0x0A, 0xAE, 0x61]);
            for (int i = 0; i < 400; i++) t.Short(32, 0x90, 60, 100);
            t.End(0);
        }).Build());
        var bars = new BarMap(song);

        foreach (MidiEvent e in song.Events.Where(e => e.Ticks % 96 == 0))
        {
            SongPlace place = bars.PlaceAt(e.TimeUs)!.Value;
            Assert.Equal(e.Ticks / 96, (place.Bar - 1) * 4 + place.Beat - 1);
        }
    }

    [Fact]
    public void ASongInSmpteTimeHasNoBars()
    {
        var bars = new BarMap(SmfReader.Read(new SmfBuilder(0xE728).Track(t => t.End(1000)).Build()));

        Assert.Null(bars.PlaceAt(0));
        Assert.Equal(0, bars.Bars);
    }

    [Theory]
    [InlineData("MU50", "XG", "XG")]
    [InlineData("MU2000", "XG", "XG")]
    [InlineData("SC-55", "GS", "GS")]
    [InlineData("SC-88", "SC88", "88")]
    [InlineData("SC-88Pro", "SC88", "88PRO")]
    [InlineData("SC-8850", "SC88", "8850")]
    [InlineData("My Canvas", "sc88", "88")]
    [InlineData("GM", "GM", "GM")]
    [InlineData("GM", "GM", "GM2", 2)]
    [InlineData("THRU", null, "")]
    [InlineData("THRU", null, "GM", 1)]
    [InlineData("THRU", null, "GM2", 2)]
    [InlineData("MU2000", "XG", "XG", 1)]
    [InlineData("SC-8850", "SC88", "8850", 2)]
    [InlineData("CM-64", "MT32", "", 1)]
    public void OneLampAtMostSaysWhatTheSongWasWrittenFor(string module, string? type, string lamp, int gmLevel = 0) => Headless.Run(() =>
    {
        using var model = new MainViewModel { Target = MainViewModel.KindOf(module, type, gmLevel) };

        (string Lamp, bool Lit)[] lamps =
            [("XG", model.IsXg), ("GS", model.IsGs), ("88", model.Is88), ("88PRO", model.Is88Pro),
             ("8850", model.Is8850), ("GM", model.IsGm), ("GM2", model.IsGm2)];
        Assert.Equal(lamp, string.Concat(lamps.Where(l => l.Lit).Select(l => l.Lamp)));
    });

    [Theory]
    [InlineData(0)]
    [InlineData(0, 0x02)]
    [InlineData(1, 0x01)]
    [InlineData(2, 0x03)]
    [InlineData(2, 0x01, 0x03)]
    [InlineData(2, 0x03, 0x01)]
    public void TheLevelOfGeneralMidiIsTheHighestTheSongTurnsOn(int level, params int[] said)
    {
        MidiSequence song = SmfReader.Read(new SmfBuilder(480).Track(t =>
        {
            foreach (int what in said) t.SysEx(0, [0x7E, 0x7F, 0x09, (byte)what, 0xF7]);
            t.End(0);
        }).Build());

        Assert.Equal(level, GmLevel.Of(song));
    }

    [Theory]
    [InlineData(693, 495, 1)]
    [InlineData(400, 300, 1)]
    [InlineData(1920, 500, 1)]
    [InlineData(1920, 900, 1.8)]
    [InlineData(1400, 3000, 2)]
    public void TheMonitorGrowsWithItsRoomAndNeverShrinks(double width, double height, double zoom)
        => Assert.Equal(zoom, MonitorView.ZoomFor(new Avalonia.Size(width, height)), 3);

    [Theory]
    [InlineData("a.mid", 0, "SMF 0")]
    [InlineData("a.rmi", 1, "SMF 1")]
    [InlineData("a.rcp", 1, "RCP")]
    [InlineData("a.SNG", 1, "SNG")]
    [InlineData("a.mm2", 1, "MM2")]
    public void TheFormatIsTheKindOfFile(string path, int format, string said)
        => Assert.Equal(said, MainViewModel.FormatOf(path, format));
}
