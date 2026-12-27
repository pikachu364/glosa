using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Glosa.App.Controls;

/// <summary>The colours the monitor's keyboards are drawn in.</summary>
public enum KeyboardLook
{
    /// <summary>Greys that sit back into the player's dark windows.</summary>
    Dark,

    /// <summary>White and black, as on a piano.</summary>
    Light,
}

/// <summary>
/// A part's keyboard: 88 keys, the ones that are down lit, brighter the harder they were struck.
/// </summary>
/// <remarks>
/// Drawn rather than composed from 88 child controls, because a monitor shows one of these
/// per part and there can be 32 of them redrawing several times a second.
/// </remarks>
public sealed class NoteStrip : Control
{
    private const int FirstNote = 21;    // A0, where an 88-key keyboard starts
    private const int LastNote = 108;    // C8
    private const int WhiteKeys = 52;

    /// <summary>A black key's size, as a part of a white key's width and of the height.</summary>
    private const double BlackWidth = 0.6, BlackHeight = 0.62;

    public static readonly StyledProperty<byte[]?> NotesProperty =
        AvaloniaProperty.Register<NoteStrip, byte[]?>(nameof(Notes));

    public static readonly StyledProperty<byte[]?> VelocityProperty =
        AvaloniaProperty.Register<NoteStrip, byte[]?>(nameof(Velocity));

    /// <summary>A key that is down, at full strength.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<NoteStrip, IBrush?>(nameof(Foreground));

    public static readonly StyledProperty<KeyboardLook> LookProperty =
        AvaloniaProperty.Register<NoteStrip, KeyboardLook>(nameof(Look));

    /// <summary>Bumped by the owner when the arrays have changed underneath.</summary>
    public static readonly StyledProperty<int> RevisionProperty =
        AvaloniaProperty.Register<NoteStrip, int>(nameof(Revision));

    /// <param name="Faintest">How much of the lit colour the softest note still shows.</param>
    private sealed record Palette(IBrush White, IBrush Gap, IBrush Black, double Faintest);

    private static readonly Palette Dark = new(Solid(0x56, 0x5B, 0x67), Solid(0x24, 0x27, 0x2E),
                                               Solid(0x14, 0x16, 0x1B), 0.45);

    // The lit colour stands out less on white, so a soft note keeps more of it.
    private static readonly Palette Light = new(Solid(0xEC, 0xEC, 0xE9), Solid(0x8A, 0x8D, 0x92),
                                                Solid(0x15, 0x16, 0x1A), 0.6);

    private static ImmutableSolidColorBrush Solid(byte r, byte g, byte b)
        => new(Color.FromRgb(r, g, b));

    static NoteStrip() => AffectsRender<NoteStrip>(
        NotesProperty, RevisionProperty, ForegroundProperty, LookProperty);

    public byte[]? Notes
    {
        get => GetValue(NotesProperty);
        set => SetValue(NotesProperty, value);
    }

    public byte[]? Velocity
    {
        get => GetValue(VelocityProperty);
        set => SetValue(VelocityProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public KeyboardLook Look
    {
        get => GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    public int Revision
    {
        get => GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        Size size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) return;

        // Pixels of the screen to a unit here, the monitor's own zoom included.
        double scale = 1;
        if (TopLevel.GetTopLevel(this) is { } top)
            scale = top.RenderScaling * (this.TransformToVisual(top)?.M11 ?? 1);
        Palette palette = Look == KeyboardLook.Light ? Light : Dark;

        context.FillRectangle(palette.White, new Rect(size));

        // The gaps are left out where the keys are too narrow to spare a pixel for one.
        double gap = 1 / scale;
        if (size.Width / WhiteKeys >= 3 * gap)
        {
            for (int note = FirstNote + 1; note <= LastNote; note++)
                if (!IsBlack(note))
                    context.FillRectangle(
                        palette.Gap,
                        new Rect(KeyRect(note, size, scale).X, 0, gap, size.Height));
        }

        // The black keys lie over the white, a lit white one included.
        LightKeys(context, palette, size, scale, black: false);
        for (int note = FirstNote; note <= LastNote; note++)
            if (IsBlack(note)) context.FillRectangle(palette.Black, KeyRect(note, size, scale));
        LightKeys(context, palette, size, scale, black: true);
    }

    /// <summary>Lights the keys of one colour that are down.</summary>
    private void LightKeys(DrawingContext context, Palette palette, Size size, double scale, bool black)
    {
        if (Notes is not { } notes) return;
        byte[]? velocity = Velocity;
        IBrush lit = Foreground ?? Brushes.White;
        double gap = 1 / scale;

        for (int note = FirstNote; note <= LastNote && note < notes.Length; note++)
        {
            // bit0 is the key itself; bit1 is the pedal holding it after release.
            byte state = notes[note];
            if ((state & 0x03) == 0 || IsBlack(note) != black) continue;

            byte hit = velocity is not null && note < velocity.Length ? velocity[note] : (byte)100;
            double level = palette.Faintest
                         + Math.Clamp(hit / 127.0, 0, 1) * (1 - palette.Faintest);

            // Held by the pedal rather than by a finger: same place, dimmer.
            if ((state & 0x01) == 0) level *= 0.45;

            // A lit black key stays the darker one, with its foot showing, or it would run
            // into a lit white key beside it.
            Rect key = KeyRect(note, size, scale);
            if (black)
            {
                level *= 0.8;
                key = key.WithHeight(Math.Max(gap, key.Height - gap));
            }
            else if (key.Width > 2 * gap)
            {
                key = new Rect(key.X + gap, key.Y, key.Width - gap, key.Height);
            }

            // Faded into the key rather than darkened, so the colour stays the brush's own.
            using (context.PushOpacity(level))
                context.FillRectangle(lit, key);
        }
    }

    /// <summary>
    /// Where a key goes on a keyboard of <paramref name="size"/>: the white ones side by side
    /// over the full height, the black ones shorter, astride the white keys they are between.
    /// </summary>
    /// <remarks>
    /// The sides are put on whole pixels (<paramref name="scale"/> of them to a unit): a key
    /// is only a few wide, and would blur into the next.
    /// </remarks>
    public static Rect KeyRect(int note, Size size, double scale)
    {
        double step = size.Width / WhiteKeys;
        int before = WhitesBelow(note) - WhitesBelow(FirstNote);

        double left = before * step, right = left + step, height = size.Height;
        if (IsBlack(note))
        {
            (left, right) = (left - step * BlackWidth / 2, left + step * BlackWidth / 2);
            height = Pixel(size.Height * BlackHeight, scale);
        }

        left = Pixel(left, scale);
        return new Rect(left, 0, Math.Max(1 / scale, Pixel(right, scale) - left), height);
    }

    private static double Pixel(double value, double scale) => Math.Round(value * scale) / scale;

    /// <summary>How many white keys there are under a note, counting from note 0.</summary>
    private static int WhitesBelow(int note)
        => note / 12 * 7 + (note % 12) switch
        {
            0 => 0, 1 or 2 => 1, 3 or 4 => 2, 5 => 3, 6 or 7 => 4, 8 or 9 => 5, _ => 6,
        };

    public static bool IsBlack(int note) => (note % 12) is 1 or 3 or 6 or 8 or 10;
}
