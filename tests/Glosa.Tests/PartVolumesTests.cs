using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Glosa.App.Controls;
using Glosa.App.ViewModels;
using Glosa.Core.Emulation;
using Glosa.Core.Playback;
using Glosa.Core.Smf;

namespace Glosa.Tests;

public class PartVolumesTests
{
    private sealed class Sink : IEventSink
    {
        public List<string> Sent { get; } = [];

        public void SendShort(int port, uint packed)
        {
            lock (Sent) Sent.Add($"{port}:{packed & 0xFF:X2} {packed >> 8 & 0xFF:X2} {packed >> 16 & 0xFF:X2}");
        }

        public void SendLong(int port, ReadOnlySpan<byte> sysEx)
        {
            lock (Sent) Sent.Add($"{port}:{Convert.ToHexString(sysEx)}");
        }

        public string[] Take()
        {
            lock (Sent)
            {
                string[] sent = [.. Sent];
                Sent.Clear();
                return sent;
            }
        }
    }

    private readonly Sink _sink = new();
    private readonly PartVolumes _volumes = new();
    private readonly EmulationFilter _filter;

    public PartVolumesTests()
        => _filter = new EmulationFilter(_sink, new EmulationSettings(), new PatchMapSet(), volumes: _volumes);

    private static uint Volume(int channel, int value) => (uint)(0xB0 | channel | 0x07 << 8 | value << 16);

    private static uint Note(int channel) => (uint)(0x90 | channel | 60 << 8 | 100 << 16);

    [Fact]
    public void TheSongsVolumeGivesWayToTheOneHeldAndIsBackWhenLetGo()
    {
        _filter.SendShort(1, Volume(2, 90));
        _volumes.Hold(1, 2, 30);
        Assert.Equal(1, _filter.WaitingPort);
        _filter.SendWaiting();
        Assert.Null(_filter.WaitingPort);

        _filter.SendShort(1, Volume(2, 80));
        _filter.SendShort(1, Volume(3, 70));
        Assert.Equal(["1:B2 07 5A", "1:B2 07 1E", "1:B2 07 1E", "1:B3 07 46"], _sink.Take());

        // To where the song has it by now, not where it was when it was taken over.
        _volumes.Hold(1, 2, null);
        _filter.SendWaiting();
        Assert.Equal(["1:B2 07 50"], _sink.Take());
    }

    [Fact]
    public void APartTheSongSetsNoVolumeForGoesBackToWhatAResetLeaves()
    {
        _volumes.Hold(0, 0, 0);
        _filter.SendWaiting();
        _volumes.Hold(0, 0, null);
        _filter.SendWaiting();
        Assert.Equal(["0:B0 07 00", "0:B0 07 64"], _sink.Take());
    }

    [Fact]
    public void AZeroTheSongSetIsAVolumeLikeAnyOther()
    {
        _filter.SendShort(0, Volume(0, 0));
        _volumes.Hold(0, 0, 50);
        _filter.SendWaiting();
        _volumes.Hold(0, 0, null);
        _filter.SendWaiting();
        Assert.Equal(["0:B0 07 00", "0:B0 07 32", "0:B0 07 00"], _sink.Take());
    }

    [Theory]
    [InlineData("F0411042124000 7F0041F7")]     // GS Reset
    [InlineData("F0411042124011190A0CF7")]      // GS part level
    [InlineData("F043104C00007E00F7")]          // XG System On
    [InlineData("F07E7F0901F7")]                // GM System On
    public void AfterAnExclusiveTheVolumeHeldGoesOutAheadOfTheNextNote(string exclusive)
    {
        _volumes.Hold(0, 0, 40);
        _filter.SendWaiting();
        _filter.SendLong(0, Convert.FromHexString(exclusive.Replace(" ", "")));
        _sink.Take();

        _filter.SendShort(0, Note(1));
        _filter.SendShort(0, Note(0));
        _filter.SendShort(0, Note(0));
        Assert.Equal(["0:91 3C 64", "0:B0 07 28", "0:90 3C 64", "0:90 3C 64"], _sink.Take());
    }

    [Fact]
    public void AnExclusiveForTheDisplayAsksForNothing()
    {
        _volumes.Hold(0, 0, 40);
        _filter.SendWaiting();
        _filter.SendLong(0, Convert.FromHexString("F04110451210000041" + "2FF7"));
        _sink.Take();
        _filter.SendShort(0, Note(0));
        Assert.Equal(["0:90 3C 64"], _sink.Take());
    }

    [Fact]
    public void TheMachineIsPutBackOnlyWhereItWasMoved()
    {
        _filter.SendShort(0, Volume(4, 80));
        _volumes.Hold(0, 5, 10);
        _volumes.Hold(0, 6, 20);
        _filter.SendWaiting();
        _volumes.Clear();

        Assert.Null(_filter.WaitingPort);
        Assert.Equal([(0, 5)], _volumes.TakeMoved());
        Assert.Empty(_volumes.TakeMoved());
        Assert.Null(_volumes.Held(0, 6));
    }

    [Fact]
    public void ThePartLevelOfAnExclusiveIsShown()
    {
        _filter.SendLong(0, Convert.FromHexString("F0411042124011190A0CF7"));
        _filter.SendLong(0, Convert.FromHexString("F043104C08120B21F7"));
        Assert.Equal(10, _filter.Panel.Part(0, 0).VolumeInForce);
        Assert.Equal(33, _filter.Panel.Part(1, 2).VolumeInForce);
        Assert.Equal(100, _filter.Panel.Part(0, 1).VolumeInForce);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AVolumeSetWhileASongIsOnGoesOutAtOnceAndNotIntoAnOpenExclusive(bool open)
    {
        var track = new TrackBuilder();
        track.Short(0, 0x90, 60, 100);
        if (open) track.SysEx(0, [0x41, 0x10, 0x42]);
        track.Short(480 * 60, 0x80, 60, 0);
        track.End(0);
        using var player = new Sequencer(_filter);
        player.Load(SmfReader.Read(new SmfBuilder(480).Track(track).Build()));
        player.Play();
        Assert.True(SpinWait.SpinUntil(() => { lock (_sink.Sent) return _sink.Sent.Count == (open ? 2 : 1); }, 5000));

        _volumes.Hold(0, 0, 25);
        bool sent = SpinWait.SpinUntil(() => { lock (_sink.Sent) return _sink.Sent.Contains("0:B0 07 19"); },
                                       open ? 300 : 5000);
        Assert.Equal(!open, sent);

        if (open) return;
        player.Pause();
        _volumes.Hold(0, 0, 26);
        Assert.True(SpinWait.SpinUntil(() => { lock (_sink.Sent) return _sink.Sent.Contains("0:B0 07 1A"); }, 5000));
    }

    [Fact]
    public async Task AVolumeIsKeptForTheSameSongAndNotForAnother()
    {
        string folder = Directory.CreateTempSubdirectory("glosa-volumes-").FullName;
        try
        {
            var list = new Playlist();
            foreach (string name in (string[])["a.mid", "b.mid"])
            {
                string path = Path.Combine(folder, name);
                File.WriteAllBytes(path, new SmfBuilder(480)
                    .Track(t => t.Short(0, 0x90, 60, 100).Short(480 * 60, 0x80, 60, 0).End(0)).Build());
                list.Items.Add(new PlaylistItem { Path = path });
            }

            using var player = new Glosa.App.Services.PlayerService();
            player.Controller.SetPlaylist(list);
            await player.Controller.Play(0);
            player.Volumes.Hold(0, 0, 10);
            await player.Controller.Stop();
            await player.Controller.Play(0);
            Assert.Equal(10, player.Volumes.Held(0, 0));

            await player.Controller.Next();
            Assert.Null(player.Volumes.Held(0, 0));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private PartRowViewModel Row(int port, int channel)
        => new(port, channel, _filter.Panel, _volumes, _filter.Tones);

    [Fact]
    public void ARowShowsTheSongsVolumeUntilItIsSetByHand()
    {
        PartRowViewModel row = Row(0, 0);
        Assert.Equal((100, false), (row.Volume, row.VolumeHeld));

        _filter.SendShort(0, Volume(0, 90));
        row.Refresh();
        Assert.Equal((90, false), (row.Volume, row.VolumeHeld));
        Assert.Null(_volumes.Held(0, 0));

        row.Volume = 40.4;
        _filter.SendShort(0, Volume(0, 80));
        row.Refresh();
        Assert.Equal((40.4, true), (row.Volume, row.VolumeHeld));
        Assert.Equal(40, _volumes.Held(0, 0));

        row.FollowSong();
        Assert.Equal((80, false), (row.Volume, row.VolumeHeld));
    }

    [Fact]
    public void APartListeningToAnotherChannelIsSetThere()
    {
        _filter.Panel.PartReceive[17] = 3;
        _filter.Panel.PartReceive[18] = 0x7F;
        PartRowViewModel moved = Row(1, 1), deaf = Row(1, 2);
        moved.Volume = 20;
        deaf.Volume = 20;
        Assert.Equal(20, _volumes.Held(0, 3));
        Assert.Null(_volumes.Held(1, 1));
        Assert.Null(_volumes.Held(1, 2));

        deaf.Refresh();
        Assert.Equal((100, false), (deaf.Volume, deaf.VolumeHeld));
    }

    [Theory]
    [InlineData("64", PhysicalKey.Enter, 64)]
    [InlineData("１２", PhysicalKey.Enter, 12)]
    [InlineData("500", PhysicalKey.Enter, 127)]
    [InlineData("abc", PhysicalKey.Enter, 90)]
    [InlineData("", PhysicalKey.Enter, 90)]
    [InlineData("64", PhysicalKey.Escape, 90)]
    public void AClickedNumberIsTypedOver(string typed, PhysicalKey end, double expected) => Headless.Run(() =>
    {
        var box = new NumberBox { Value = 90, Maximum = 127, Width = 60 };
        var window = new Window { Content = box, Width = 200, Height = 100 };
        window.Show();
        window.MouseDown(new(100, 50), MouseButton.Left);
        window.MouseUp(new(100, 50), MouseButton.Left);
        Assert.True(box.IsFocused);
        Assert.Equal("90", box.SelectedText);

        if (typed.Length > 0) window.KeyTextInput(typed);
        else window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        // The song moving on does not take the number from under the typing.
        if (end == PhysicalKey.Enter && typed == "64") box.Value = 91;
        if (typed.Length > 0) Assert.Equal(typed, box.Text);

        window.KeyPressQwerty(end, RawInputModifiers.None);
        Assert.False(box.IsFocused);
        Assert.Equal(expected, box.Value);
        Assert.Equal($"{expected}", box.Text);
        window.Close();
    });
}
