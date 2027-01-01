using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Glosa.App.ViewModels;
using Glosa.App.Views;
using Glosa.Core.Emulation;
using Glosa.Core.Playback;

namespace Glosa.Tests;

public class PartTonesTests
{
    private sealed class Sink : IEventSink
    {
        private readonly List<string> _sent = [];

        public void SendShort(int port, uint packed)
            => _sent.Add((packed & 0xF0) == 0xC0 ? $"{port}:{packed & 0xFF:X2} {packed >> 8 & 0xFF:X2}"
                : $"{port}:{packed & 0xFF:X2} {packed >> 8 & 0xFF:X2} {packed >> 16 & 0xFF:X2}");

        public void SendLong(int port, ReadOnlySpan<byte> sysEx) { }

        public string[] Take()
        {
            string[] sent = [.. _sent];
            _sent.Clear();
            return sent;
        }
    }

    private readonly Sink _sink = new();
    private readonly PartTones _picks = new();
    private readonly EmulationFilter _filter;

    public PartTonesTests()
    {
        _filter = new EmulationFilter(_sink, new EmulationSettings(), new PatchMapSet(), tones: _picks);
        Use("SC-88PRO");
    }

    private void Use(string module) => _filter.Tones.Use(ToneNames.Of(module), false, 1, module);

    private PartRowViewModel Row(int port, int channel)
        => new(port, channel, _filter.Panel, new PartVolumes(), _filter.Tones);

    private ToneChoice Tone(string name, int channel = 0)
        => _filter.Tones.Choices(0, channel).First(tone => tone.Name == name);

    private void Short(int status, int data1, int data2 = 0)
        => _filter.SendShort(0, (uint)(status | data1 << 8 | data2 << 16));

    private string[] Waiting()
    {
        while (_filter.WaitingPort is not null) _filter.SendWaiting();
        return _sink.Take();
    }

    [Fact]
    public void ATonePickedStaysWhateverTheSongAsksForUntilItIsLetGo()
    {
        Short(0xC0, 30);
        _sink.Take();
        _filter.Tones.Pick(0, 0, Tone("Flute"));
        Assert.Equal(0, _filter.WaitingPort);
        Assert.Equal(["0:B0 00 00", "0:B0 20 03", "0:C0 49"], Waiting());

        Short(0xB0, 0, 8);
        Short(0xC0, 24);
        Short(0xC1, 5);
        Short(0xB0, 0, 16);
        Short(0xB0, 10, 64);
        Assert.Equal(["0:C1 05", "0:B0 0A 40"], _sink.Take());

        // To the song's tone as of now, and the bank it has ready for the next.
        _filter.Tones.Pick(0, 0, null);
        Assert.Equal(["0:B0 00 08", "0:B0 20 00", "0:C0 18", "0:B0 00 10", "0:B0 20 00"], Waiting());
        Short(0xC0, 1);
        Assert.Equal(["0:C0 01"], _sink.Take());
    }

    [Theory]
    [InlineData("F04110421240007F0041F7")]  // GS Reset
    [InlineData("F0411042124011014900F7")]  // GS tone number
    [InlineData("F07E7F0901F7")]            // GM System On
    public void AfterAnExclusiveThatSetsTonesItGoesOutAheadOfTheNextNote(string exclusive)
    {
        _filter.Tones.Pick(0, 0, Tone("Flute"));
        Waiting();
        _filter.SendLong(0, Convert.FromHexString(exclusive));
        Short(0x91, 60, 100);
        Short(0x90, 60, 100);
        Short(0x90, 62, 100);
        Assert.Equal(["0:91 3C 64", "0:B0 00 00", "0:B0 20 03", "0:C0 49", "0:90 3C 64", "0:90 3E 64"], _sink.Take());
    }

    [Theory]
    [InlineData("SC-55", 0)]
    [InlineData("SC-88PRO", 0)]
    [InlineData("SC-8850", 0)]
    [InlineData("MU2000", 0)]
    [InlineData("MU50", 0)]
    [InlineData("SC-88PRO", 9)]
    [InlineData("MU2000", 9)]
    [InlineData("CM-64", 1)]
    [InlineData("CM-64", 10)]
    public void EveryToneListedIsNamedTheSameOnceTheModuleIsOnIt(string module, int channel)
    {
        if (ToneNames.Of(module) is null) Assert.Fail(module);
        Use(module);
        IReadOnlyList<ToneChoice> tones = _filter.Tones.Choices(0, channel);
        Assert.True(tones.Count >= 8);
        foreach (ToneChoice tone in tones)
        {
            if (tone.BankMsb is { } bank)
            {
                Short(0xB0 | channel, 0, bank);
                Short(0xB0 | channel, 32, tone.BankLsb);
            }
            Short(0xC0 | channel, tone.Program);
            Assert.EndsWith(tone.Name, _filter.Tones.Label(0, channel));
        }
    }

    [Fact]
    public void AModuleWithNoNamesHasThoseOfGeneralMidiAndACm64RhythmPartNone()
    {
        Use("GM");
        Assert.Equal(128, _filter.Tones.Choices(0, 0).Count);
        // A bank of 0 would make an XG rhythm part a melodic one.
        Assert.All(_filter.Tones.Choices(0, 9), kit => Assert.Null(kit.BankMsb));
        Use("CM-64");
        Assert.Empty(_filter.Tones.Choices(0, 9));
    }

    [Fact]
    public void AnXgRhythmPartGoesBackToADrumBank()
    {
        Use("MU2000");
        _filter.Tones.Pick(0, 9, _filter.Tones.Choices(0, 9)[1]);
        Waiting();
        _filter.Tones.Pick(0, 9, null);
        Assert.Equal(["0:B9 00 7F", "0:B9 20 00", "0:C9 00"], Waiting());
    }

    [Fact]
    public void AnotherSongOrModuleLetsGoAndOnlyWhatWasMovedIsPutBack()
    {
        _filter.Tones.Pick(0, 0, Tone("Flute"));
        Waiting();
        _filter.Tones.Pick(0, 1, Tone("Flute"));
        Use("SC-88PRO");
        Assert.NotNull(_filter.Tones.Picked(0, 0));
        Use("SC-55");
        Assert.Null(_filter.Tones.Picked(0, 0));
        Assert.Null(_filter.WaitingPort);
        Assert.Equal([0], _picks.TakeMoved().Select(moved => moved.Channel));
        Assert.Empty(_picks.TakeMoved());
    }

    [Fact]
    public void TheListIsNarrowedByNameOrNumberAndSteppedThrough()
    {
        Short(0xC0, 73);
        PartRowViewModel row = Row(0, 0);
        var picker = new TonePickerViewModel(row);
        Assert.Null(picker.Marked);
        Assert.Equal("Flute", picker.InSight?.Name);

        // On from the song's own tone.
        picker.Step(1);
        ToneChoice next = picker.Marked!;
        Assert.Equal(_filter.Tones.Choices(0, 0).ToList().IndexOf(Tone("Flute")) + 1,
                     _filter.Tones.Choices(0, 0).ToList().IndexOf(next));
        Assert.Equal((next.Name, true), (row.Instrument, row.ToneHeld));

        picker.Find = "３１";
        Assert.All(picker.Shown, tone => Assert.True(tone.Program == 30 || tone.Name.Contains("31")));
        // Narrowing picks nothing.
        Assert.Equal(next, row.PickedTone);
        picker.Find = "flute";
        Assert.Contains(picker.Shown, tone => tone.Name == "Flute");

        picker.FollowSong();
        Assert.Equal(("Flute", false), (row.Instrument, row.ToneHeld));
        picker.Find = "no such tone";
        picker.Step(1);
        Assert.Null(row.PickedTone);
    }

    [Fact]
    public void TheListGoesOnWithTheArrowsFromTheBoxAndStaysOpen() => Headless.Run(() =>
    {
        PartRowViewModel row = Row(0, 0);
        var view = new TonePickerView { DataContext = new TonePickerViewModel(row) };
        var window = new Window { Content = view, Width = 300, Height = 420 };
        bool done = false;
        view.Done += () => done = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(view.GetVisualDescendants().OfType<TextBox>().First().IsFocused);

        ToneChoice[] tones = [.. row.Tones];
        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Assert.Equal(tones[2], row.PickedTone);
        window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        Assert.Equal(tones[1], row.PickedTone);

        ListBoxItem line = view.GetVisualDescendants().OfType<ListBoxItem>().First(item => Equals(item.DataContext, tones[3]));
        Point at = line.TranslatePoint(new(60, 5), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Assert.Equal(tones[3], row.PickedTone);
        Assert.False(done);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.True(done);
        window.Close();
    });
}
