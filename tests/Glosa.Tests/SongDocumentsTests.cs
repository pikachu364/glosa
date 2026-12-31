using System.IO.Compression;
using Glosa.Core.Text;

namespace Glosa.Tests;

public sealed class SongDocumentsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("glosa-docs-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Put(string name, byte[] data)
    {
        string path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static string[] Names(string song) => [.. SongDocuments.Find(song).Select(p => Path.GetFileName(p)!)];

    [Fact]
    public void ItsOwnComeFirst()
    {
        string song = Put("songs/song.mid", []);
        foreach (string name in (string[])["about.doc", "song.txt", "SONG.HED", "SONG.DOC", "song.wrd"])
            Put("songs/" + name, "a"u8.ToArray());

        Assert.Equal(["SONG.DOC", "song.txt", "SONG.HED", "about.doc"], Names(song));

        string zip = Path.Combine(_folder, "all.zip");
        ZipFile.CreateFromDirectory(Path.Combine(_folder, "songs"), zip);
        string archived = Path.Combine(zip, "song.mid");
        Assert.Equal(["SONG.DOC", "song.txt", "SONG.HED", "about.doc"], Names(archived));
        Assert.Equal("a", SongDocuments.Read(SongDocuments.Find(archived)[0]));
    }

    [Fact]
    public void ACollectionsOtherDocumentsAreLeftOut()
    {
        string song = Put("song.mid", []);
        Put("song.doc", []);
        for (int i = 0; i < 21; i++) Put($"other{i}.doc", []);

        Assert.Equal(["song.doc"], Names(song));
    }

    [Fact]
    public void ReadsWhatIsForAPerson()
    {
        byte[] text = [.. "\x1B[33mla\x1B[m\r\n"u8, .. Cp932.Encoding.GetBytes("\u6B4C\u8A5E"), 0x07, 0x1A, 0, 0];

        Assert.Equal("la\r\n\u6B4C\u8A5E", SongDocuments.Read(Put("a.doc", text)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ALongDocumentIsNotCutInsideACharacter(int before)
    {
        string text = new string('a', before) + new string('\u3042', 400_000);

        string read = SongDocuments.Read(Put("a.txt", System.Text.Encoding.UTF8.GetBytes(text)));

        Assert.Equal(text[..((1024 * 1024 - before) / 3 + before)], read);
    }

    [Theory]
    [InlineData(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0 })]
    [InlineData(new byte[] { 0x50, 0x4B, 3, 4, 0, 0, 0x61 })]
    public void RefusesAWordProcessorsFile(byte[] data)
        => Assert.Throws<InvalidDataException>(() => SongDocuments.Read(Put("a.doc", data)));
}
