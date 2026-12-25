using Glosa.Core.Emulation;

namespace Glosa.Tests;

public class ToneNamesTests
{
    private static EmulationFilter Build(string module, bool gs = false, byte voiceMap = 1,
                                         int mapSelect = 0, bool dropLsb = false)
    {
        var settings = new EmulationSettings
        {
            MapSelect = mapSelect, DefaultBankSelectLsb = mapSelect, DisableBankSelectLsb = dropLsb,
        };
        var filter = new EmulationFilter(new CapturingSink(), settings, new PatchMapSet());
        filter.Tones.Use(ToneNames.Of(module), gs, voiceMap);
        return filter;
    }

    private static void Pick(EmulationFilter filter, int channel, int msb, int lsb, int program, int port = 0)
    {
        filter.SendShort(port, (uint)(0xB0 | channel | msb << 16));
        filter.SendShort(port, (uint)(0xB0 | channel | 0x20 << 8 | lsb << 16));
        filter.SendShort(port, (uint)(0xC0 | channel | program << 8));
    }

    private static readonly byte[] GsReset =
        [0xF0, 0x41, 0x10, 0x42, 0x12, 0x40, 0x00, 0x7F, 0x00, 0x41, 0xF7];

    private static readonly byte[] XgOn = [0xF0, 0x43, 0x10, 0x4C, 0x00, 0x00, 0x7E, 0x00, 0xF7];

    [Theory]
    [InlineData("SC-55")]
    [InlineData("SC-55mk2")]
    [InlineData("SC-33")]
    [InlineData("SC-88")]
    [InlineData("SC-88PRO")]
    [InlineData("SC-8850")]
    [InlineData("MU50")]
    [InlineData("MU80")]
    [InlineData("MU90")]
    [InlineData("MU100")]
    [InlineData("MU128")]
    [InlineData("MU1000")]
    [InlineData("MU2000")]
    public void EveryModuleNamesItsCapitalTonesAndStandardKit(string module)
    {
        foreach (bool gs in new[] { false, true })
        {
            EmulationFilter filter = Build(module, gs);
            for (int program = 0; program < 128; program++)
            {
                Pick(filter, 0, 0, 0, program);
                string name = filter.Tones.Label(0, 0)!;
                Assert.NotEmpty(name);
                Assert.NotEqual(GeneralMidi.InstrumentName(program) + " (0:0)", name);
                Assert.DoesNotContain("(0:0)", name);
            }
            Assert.NotEqual("Drum Kit", filter.Tones.Label(0, 9));
        }
    }

    [Theory]
    [InlineData("GM")]
    [InlineData("GS")]
    [InlineData("XG")]
    [InlineData("THRU")]
    [InlineData("SB32")]
    public void AModuleWithoutNamesOfItsOwnHasNoLabel(string module)
        => Assert.Null(Build(module).Tones.Label(0, 0));

    [Fact]
    public void ASoundCanvasNamesItsVariationsAndKits()
    {
        EmulationFilter filter = Build("SC-88PRO");
        Pick(filter, 0, 16, 0, 0);
        Pick(filter, 9, 0, 0, 25);

        Assert.Equal("European Pf", filter.Tones.Label(0, 0));
        Assert.Equal("TR-808", filter.Tones.Label(0, 9));
    }

    [Fact]
    public void TheMapPicksTheName()
    {
        EmulationFilter filter = Build("SC-8850");
        Pick(filter, 0, 0, 1, 61);
        string sc55 = filter.Tones.Label(0, 0)!;
        Pick(filter, 0, 0, 0, 61);

        Assert.Equal(sc55, Named("SC-8850", 1, 61));
        Assert.Equal(filter.Tones.Label(0, 0), Named("SC-8850", 4, 61));
        Assert.Equal("STANDARD 1", filter.Tones.Label(0, 9));

        static string Named(string module, int map, int program)
        {
            EmulationFilter other = Build(module);
            Pick(other, 0, 0, map, program);
            return other.Tones.Label(0, 0)!;
        }
    }

    [Fact]
    public void ASongKeptOnAnEarlierMapIsNamedFromIt()
    {
        // Kit 25 is the TR-808 on the SC-55 map, and shares with the TR-909 on the SC-88's.
        EmulationFilter sc88 = Build("SC-88PRO", mapSelect: 2);
        Pick(sc88, 9, 0, 0, 25);
        Assert.Equal("TR-808/909", sc88.Tones.Label(0, 9));

        EmulationFilter sc55 = Build("SC-88PRO", mapSelect: 1, dropLsb: true);
        Assert.Equal("STANDARD", sc55.Tones.Label(0, 9));   // before any program change
        Pick(sc55, 9, 0, 3, 25);
        Assert.Equal("TR-808", sc55.Tones.Label(0, 9));
    }

    [Fact]
    public void AMissingVariationIsNamedAfterTheToneItVaries()
    {
        EmulationFilter filter = Build("SC-88PRO");
        Pick(filter, 0, 0, 0, 0);
        string capital = filter.Tones.Label(0, 0)!;
        Pick(filter, 0, 7, 0, 0);

        Assert.Equal($"{capital} (7:0)", filter.Tones.Label(0, 0));
    }

    [Fact]
    public void ABankWaitsForItsProgramChange()
    {
        EmulationFilter filter = Build("SC-88PRO");
        Pick(filter, 0, 0, 0, 0);
        filter.SendShort(0, 0x1000B0);
        Assert.Equal("Piano 1", filter.Tones.Label(0, 0));
        filter.SendShort(0, 0x0000C0);
        Assert.Equal("European Pf", filter.Tones.Label(0, 0));
    }

    [Fact]
    public void ExclusivesPickTonesAndRhythmPartsToo()
    {
        EmulationFilter filter = Build("SC-88PRO");
        // TONE NUMBER of block 1 (channel 1), bank 16 program 0; block 2 becomes a rhythm part.
        filter.SendLong(0, [0xF0, 0x41, 0x10, 0x42, 0x12, 0x40, 0x11, 0x00, 0x10, 0x00, 0x1F, 0xF7]);
        filter.SendLong(0, [0xF0, 0x41, 0x10, 0x42, 0x12, 0x40, 0x12, 0x15, 0x02, 0x17, 0xF7]);

        Assert.Equal("European Pf", filter.Tones.Label(0, 0));
        Assert.Equal("STANDARD 1", filter.Tones.Label(0, 1));

        filter.SendLong(0, GsReset);
        Assert.Equal("Piano 1", filter.Tones.Label(0, 0));
        Assert.Equal("Piano 1", filter.Tones.Label(0, 1));
    }

    [Fact]
    public void AnMuPicksItsVoicesByTheLsbAndKitsByTheMsb()
    {
        EmulationFilter filter = Build("MU100");
        Pick(filter, 0, 0, 18, 0);
        Pick(filter, 1, 127, 0, 25);
        Pick(filter, 2, 64, 0, 0);
        Pick(filter, 3, 126, 0, 0);
        Pick(filter, 4, 0, 5, 0);

        Assert.Equal("MelloGrP", filter.Tones.Label(0, 0));
        Assert.Equal("AnalgKit", filter.Tones.Label(0, 1));
        Assert.Equal("CuttngNz", filter.Tones.Label(0, 2));
        Assert.Equal("SFXKit 1", filter.Tones.Label(0, 3));
        Assert.Equal("GrandP # (0:5)", filter.Tones.Label(0, 4));
    }

    [Fact]
    public void AnMuFollowsItsVoiceMap()
    {
        Assert.Equal("GrandP #", Build("MU100", voiceMap: 1).Tones.Label(0, 0));

        EmulationFilter filter = Build("MU100", voiceMap: 0);
        Assert.Equal("GrandPno", filter.Tones.Label(0, 0));
        filter.SendLong(0, [0xF0, 0x43, 0x10, 0x49, 0x00, 0x00, 0x12, 0x01, 0xF7]);
        Assert.Equal("GrandP #", filter.Tones.Label(0, 0));
    }

    [Fact]
    public void AGsResetPutsAnMuInTg300BMode()
    {
        EmulationFilter filter = Build("MU100");
        filter.SendLong(0, GsReset);
        Pick(filter, 0, 16, 0, 0);
        Assert.Equal("MelloGrP", filter.Tones.Label(0, 0));

        filter.SendLong(0, XgOn);
        Assert.Equal("GrandP #", filter.Tones.Label(0, 0));
    }

    [Fact]
    public void TheCm64HasAnLaHalfAndAPcmHalf()
    {
        EmulationFilter filter = Build("CM-64");
        Assert.Equal("-", filter.Tones.Label(0, 1));
        Pick(filter, 1, 0, 0, 68);
        Pick(filter, 10, 0, 0, 15);
        Pick(filter, 11, 0, 0, 100);
        filter.SendLong(0, GsReset);          // not the CM-64's

        Assert.Equal("Slap Bass1", filter.Tones.Label(0, 1));
        Assert.Equal("Drum Kit", filter.Tones.Label(0, 9));
        Assert.Equal("PCM: Slap Bass 1", filter.Tones.Label(0, 10));
        Assert.Equal("PCM: 101", filter.Tones.Label(0, 11));
    }

    [Fact]
    public void PortsAreFollowedApart()
    {
        EmulationFilter filter = Build("SC-88PRO");
        Pick(filter, 0, 16, 0, 0, port: 1);
        Pick(filter, 0, 8, 0, 0, port: 2);

        Assert.Equal("Piano 1", filter.Tones.Label(0, 0));
        Assert.Equal("European Pf", filter.Tones.Label(1, 0));
        Assert.Equal("Piano 1w", filter.Tones.Label(2, 0));

        filter.Reset();
        Assert.Equal("Piano 1", filter.Tones.Label(1, 0));
    }
}
