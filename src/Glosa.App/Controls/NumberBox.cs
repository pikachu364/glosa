using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Glosa.App.Controls;

/// <summary>
/// A whole number that reads as text until it is clicked, and can then be typed over.
/// </summary>
/// <remarks>
/// Enter takes what was typed, and so does going elsewhere; Escape drops it, and so does
/// anything that is not a number. While it is being typed in, a value that changes underneath
/// does not touch the text.
/// </remarks>
public sealed class NumberBox : TextBox
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<NumberBox, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> MaximumProperty =
        AvaloniaProperty.Register<NumberBox, int>(nameof(Maximum), int.MaxValue);

    /// <summary>The text as it was when typing began, so that leaving it alone sets nothing.</summary>
    private string? _before;

    /// <summary>Whether typing has begun and no click has come since.</summary>
    private bool _fresh;

    public NumberBox() => ShowValue();

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>The most it takes; more is brought down to it. The least is zero.</summary>
    public int Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty && _before is null) ShowValue();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _before = Text;
        _fresh = true;
        SelectAll();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        // The click that starts it would put the caret in the number: all of it is taken
        // instead, for the first key to replace.
        // The focus has come by now, before the click itself.
        if (!_fresh) return;
        _fresh = false;
        e.Pointer.Capture(null);
        SelectAll();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        Take();
        base.OnLostFocus(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            if (e.Key == Key.Escape) Text = _before;
            Take();
            // Out of the box, so that Space plays and pauses again.
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    private void Take()
    {
        if (_before is not null && Text != _before && Read(Text) is { } typed)
            SetCurrentValue(ValueProperty, (double)Math.Min(typed, Maximum));
        _before = null;
        ShowValue();
    }

    /// <summary>The number typed, in full-width digits as well, or null.</summary>
    private static int? Read(string? text)
        => int.TryParse(text?.Normalize(NormalizationForm.FormKC), NumberStyles.AllowLeadingWhite
                        | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int number)
            ? number : null;

    private void ShowValue()
        => Text = Math.Round(Value, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
}
