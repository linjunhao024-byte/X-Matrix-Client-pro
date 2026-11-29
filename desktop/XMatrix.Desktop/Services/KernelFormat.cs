using System.Globalization;

namespace XMatrix.Desktop.Services;

/// <summary>
/// Formatting the kernel-update card needs, kept pure so it can be unit tested
/// without a window or a core: how big a download is, and whether the upstream
/// version is newer than the local one. No I/O, no state.
/// </summary>
public static class KernelFormat
{
    /// <summary>
    /// The archive size as a plain grouped integer, e.g. <c>17,500,000</c>.
    /// The card appends 「字节」 itself so the unit lives next to the number it
    /// describes. Negative, NaN or infinite values render as "0" rather than a
    /// nonsense string: a core that answers like that is broken, not huge.
    /// </summary>
    public static string ByteCount(double bytes)
    {
        if (double.IsNaN(bytes) || double.IsInfinity(bytes) || bytes < 0)
        {
            return "0";
        }
        return Math.Round(bytes).ToString("N0", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A human-readable size for the summary line, e.g. <c>16.7 MB</c>. Uses
    /// 1024-based units because that is what file managers on Windows show.
    /// </summary>
    public static string HumanSize(double bytes)
    {
        if (double.IsNaN(bytes) || double.IsInfinity(bytes) || bytes < 0)
        {
            return "0 B";
        }
        const double kb = 1024d;
        const double mb = kb * 1024d;
        if (bytes >= mb)
        {
            return (bytes / mb).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }
        if (bytes >= kb)
        {
            return (bytes / kb).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
        }
        return Math.Round(bytes).ToString("0", CultureInfo.InvariantCulture) + " B";
    }

    /// <summary>
    /// Compare two dotted version strings numerically, segment by segment.
    /// Returns 1 when <paramref name="left"/> is newer, -1 when older, 0 when
    /// equal. Segments are compared by the first run of digits they contain, so
    /// the kernel's own self-report ("Xray 26.11.9 (…)") and a plain
    /// "26.11.9" compare the same. Returns null when either side has no digit
    /// at all (an unknown spelling) — the caller then says nothing rather than
    /// inventing a verdict.
    /// </summary>
    public static int? CompareVersions(string? left, string? right)
    {
        int[]? a = ParseVersion(left);
        int[]? b = ParseVersion(right);
        if (a is null || b is null)
        {
            return null;
        }

        int length = Math.Max(a.Length, b.Length);
        for (int index = 0; index < length; index++)
        {
            int av = index < a.Length ? a[index] : 0;
            int bv = index < b.Length ? b[index] : 0;
            if (av != bv)
            {
                return av > bv ? 1 : -1;
            }
        }
        return 0;
    }

    private static int[]? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // Take the first version-looking token: a run of digits and dots that
        // starts at the first digit. Everything after it ("(go1.24)", " beta")
        // is ignored, so a kernel's raw self-report compares like its version.
        string value = text.Trim();
        int start = -1;
        for (int index = 0; index < value.Length; index++)
        {
            if (char.IsDigit(value[index]))
            {
                start = index;
                break;
            }
        }
        if (start < 0)
        {
            return null;
        }

        int end = start;
        while (end < value.Length)
        {
            char current = value[end];
            if (char.IsDigit(current))
            {
                end++;
                continue;
            }
            // A dot only belongs to the token when a digit follows it; otherwise
            // it is a sentence period ("26.11.9." ends there).
            if (current == '.' && end + 1 < value.Length && char.IsDigit(value[end + 1]))
            {
                end++;
                continue;
            }
            break;
        }

        var segments = new List<int>();
        foreach (string part in value[start..end].Split('.'))
        {
            if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
            {
                return null;
            }
            segments.Add(number);
        }
        return segments.Count == 0 ? null : segments.ToArray();
    }

    /// <summary>The first 12 hex chars of a sha256, or the whole short string.</summary>
    public static string ShortHash(string? sha256)
    {
        if (string.IsNullOrWhiteSpace(sha256))
        {
            return string.Empty;
        }
        string trimmed = sha256.Trim();
        return trimmed.Length <= 12 ? trimmed : trimmed[..12];
    }
}
