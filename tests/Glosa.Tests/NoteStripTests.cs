using Avalonia;
using Glosa.App.Controls;
using Glosa.App.Services;

namespace Glosa.Tests;

public class NoteStripTests
{
    private static readonly int[] Notes = [.. Enumerable.Range(21, 88)];

    [Theory]
    [InlineData(264, 1)]
    [InlineData(460.5, 1.25)]
    [InlineData(1000, 2)]
    public void TheWhiteKeysFillTheWidthSideBySide(double width, double scale)
    {
        Rect[] keys = [.. Notes.Where(n => !NoteStrip.IsBlack(n))
                               .Select(n => NoteStrip.KeyRect(n, new Size(width, 22), scale))];

        Assert.Equal(52, keys.Length);
        Assert.Equal(0, keys[0].X);
        Assert.Equal(width, keys[^1].Right, tolerance: 1 / scale);
        Assert.All(keys, key => Assert.Equal(22, key.Height));
        for (int i = 1; i < keys.Length; i++)
            Assert.Equal(keys[i - 1].Right, keys[i].X, precision: 6);
    }

    [Theory]
    [InlineData(264, 1)]
    [InlineData(1000, 2)]
    public void ABlackKeyIsShorterAndAstrideTheWhiteKeysBesideIt(double width, double scale)
    {
        Rect KeyOf(int note) => NoteStrip.KeyRect(note, new Size(width, 22), scale);
        int[] black = [.. Notes.Where(NoteStrip.IsBlack)];

        Assert.Equal(36, black.Length);
        foreach (int note in black)
        {
            Rect key = KeyOf(note);
            Assert.True(key.Height < 22);
            Assert.InRange(key.X, KeyOf(note - 1).X, KeyOf(note - 1).Right);
            Assert.InRange(key.Right, KeyOf(note + 1).X, KeyOf(note + 1).Right);
        }
    }

    [Fact]
    public void AKeyIsNeverTooNarrowToSee()
        => Assert.All(Notes, n => Assert.True(NoteStrip.KeyRect(n, new Size(20, 22), 1).Width >= 1));
}

[Collection(ConfigFolder.Name)]
public class KeyboardLookSettingTests : ConfigFolder
{
    [Fact]
    public void TheKeyboardIsDarkUntilChosenOtherwiseAndTheChoiceIsKept()
    {
        Assert.Equal(KeyboardLook.Dark, new AppSettings().KeyboardLook);

        new AppSettings { KeyboardLook = KeyboardLook.Light }.Save();

        Assert.Equal(KeyboardLook.Light, AppSettings.Load(out string? problem).KeyboardLook);
        Assert.Null(problem);
    }
}
