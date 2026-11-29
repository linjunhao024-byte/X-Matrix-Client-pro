using System.Globalization;
using Avalonia.Data.Converters;

namespace XMatrix.Desktop.Converters;

/// <summary>
/// Caps a card's designed width to the width the page actually has.
///
/// The 520-DIP window (837×720 physical at 150%) leaves 260 DIP inside the
/// page margins; a card with a hard `Width="308"` was therefore laid out wider
/// than its own viewport and both edges were cut off (issue I-06). This binds
/// the card to its container instead of to a constant.
///
/// ConverterParameter is `"max,reserve"`: `max` is the width the card was
/// designed for, `reserve` is the gap it must leave beside itself (outer
/// margin plus the wrapping gap in a WrapPanel).
/// </summary>
public sealed class ClampWidthConverter : IValueConverter
{
    public static readonly ClampWidthConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double max = 320;
        double reserve = 24;
        if (parameter is string text)
        {
            var parts = text.Split(',');
            if (parts.Length == 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedMax)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedReserve))
            {
                max = parsedMax;
                reserve = parsedReserve;
            }
        }

        // Before the first layout pass the container reports NaN/0; answering
        // `max` keeps the card at its designed size instead of collapsing it to
        // the 120 floor and then jumping.
        if (value is not double available || !double.IsFinite(available) || available <= 0)
        {
            return max;
        }

        return Math.Max(120, Math.Min(max, available - reserve));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}