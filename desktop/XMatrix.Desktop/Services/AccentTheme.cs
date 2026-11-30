using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop.Services;

/// <summary>
/// The accent presets and the custom-colour derivation ported from the Tauri
/// build (<c>src/services/accent.ts</c>), applied to this shell's own
/// <c>Accent*</c> tokens at runtime.
///
/// The tokens live in both <c>Theme.axaml</c> theme dictionaries, so a colour is
/// written for Light and Dark and the variant switch needs no second apply.
/// Hover/soft/contrast values are derived rather than authored: the light
/// variant is the colour as typed with a 6% darker hover, the dark variant is
/// brightened until it reads on <c>#0A0C12</c>, and the contrast colour is
/// whichever of white / ink wins on WCAG contrast ratio — the same rule
/// accent.ts uses (amber therefore gets ink text, not white).
/// </summary>
internal static class AccentTheme
{
    internal sealed record Variant(string Accent, string Hover);

    internal sealed record Preset(string Id, string Label, Variant Light, Variant Dark);

    internal static readonly Preset[] Presets =
    [
        new("indigo", Loc.T("settings.accent.indigo"), new("#5B5BD6", "#4A4AC4"), new("#8F8FF8", "#A5A5FF")),
        new("violet", Loc.T("settings.accent.violet"), new("#7C3AED", "#6D28D9"), new("#A78BFA", "#C4B5FD")),
        new("sky", Loc.T("settings.accent.sky"), new("#0EA5E9", "#0284C7"), new("#7DD3FC", "#BAE6FD")),
        new("emerald", Loc.T("settings.accent.emerald"), new("#10B981", "#059669"), new("#34D399", "#6EE7B7")),
        new("amber", Loc.T("settings.accent.amber"), new("#F59E0B", "#D97706"), new("#FBBF24", "#FCD34D")),
        new("red", Loc.T("settings.accent.crimson"), new("#EF4444", "#DC2626"), new("#F87171", "#FCA5A5")),
    ];

    internal static Preset Default => Presets[0];

    /// <summary>Ink used when an accent cannot carry white text (accent.ts contrastLight).</summary>
    private static readonly Color Ink = Color.Parse("#10121A");

    

    /// <summary>
    /// Normalise whatever is in <c>shell-ui.json</c>: a preset id or a
    /// <c>#rrggbb</c> stays as-is (lower-cased), anything else becomes null so
    /// the caller falls back to the default accent.
    /// </summary>
    internal static string? Normalize(string? accent)
    {
        if (string.IsNullOrWhiteSpace(accent))
        {
            return null;
        }
        string trimmed = accent.Trim();
        if (TryParseHex(trimmed, out string hex))
        {
            return hex;
        }
        foreach (Preset preset in Presets)
        {
            if (string.Equals(preset.Id, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return preset.Id;
            }
        }
        return null;
    }

    /// <summary>
    /// <c>#rrggbb</c>, <c>rrggbb</c>, <c>#rgb</c> and <c>rgb</c> all parse; the
    /// answer is always lower-case <c>#rrggbb</c> so it compares equal to the
    /// stored value.
    /// </summary>
    internal static bool TryParseHex(string? text, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        string value = text.Trim();
        if (value.StartsWith('#'))
        {
            value = value[1..];
        }
        if (value.Length == 3)
        {
            value = string.Concat(value.Select(channel => new string(channel, 2)));
        }
        if (value.Length != 6)
        {
            return false;
        }
        foreach (char character in value)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }
        normalized = "#" + value.ToLowerInvariant();
        return true;
    }

    /// <summary>The palette an accent setting resolves to, and what to call it.</summary>
    internal static (string Id, string Label, Variant Light, Variant Dark) Resolve(string? accent)
    {
        string? normalized = Normalize(accent);
        if (normalized is null)
        {
            Preset fallback = Default;
            return (fallback.Id, fallback.Label, fallback.Light, fallback.Dark);
        }
        foreach (Preset preset in Presets)
        {
            if (preset.Id == normalized)
            {
                return (preset.Id, preset.Label, preset.Light, preset.Dark);
            }
        }
        return (normalized, Loc.T("settings.accentCustom"), DeriveLight(normalized), DeriveDark(normalized));
    }

    /// <summary>A one-line description for the settings card and <c>shell.log</c>.</summary>
    internal static string Describe(string? accent)
    {
        (string id, string label, Variant light, _) = Resolve(accent);
        string resolved = id == Default.Id ? Loc.F("settings.accent.valueDefault", label, light.Accent) : $"{label} {light.Accent}";
        return resolved;
    }

    /// <summary>
    /// Write the accent into both theme variants. Returns null on success, or a
    /// sentence naming the tokens that were missing — the caller puts that in
    /// <c>shell.log</c> rather than pretending the colour took effect.
    /// </summary>
    internal static string? Apply(Application app, string? accent)
    {
        (_, _, Variant light, Variant dark) = Resolve(accent);
        var missing = new List<string>();
        ApplyVariant(app, ThemeVariant.Light, "Light", light, light.Accent, missing);
        ApplyVariant(app, ThemeVariant.Dark, "Dark", dark, light.Accent, missing);
        return missing.Count == 0 ? null : "主题缺少 token：" + string.Join("、", missing.Distinct());
    }

    private static void ApplyVariant(
        Application app,
        ThemeVariant variant,
        string variantName,
        Variant palette,
        string lightAccent,
        List<string> missing)
    {
        string accent = palette.Accent;
        string soft = "#" + (variantName == "Dark" ? "29" : "1F") + accent.TrimStart('#');

        SetColour(app, variant, variantName, "Accent", accent, missing);
        SetColour(app, variant, variantName, "AccentHover", palette.Hover, missing);
        SetColour(app, variant, variantName, "AccentSoft", soft, missing);
        SetColour(app, variant, variantName, "AccentContrast", ContrastFor(accent), missing);
        SetGlow(app, variant, variantName, accent, lightAccent, missing);
    }

    private static void SetColour(
        Application app,
        ThemeVariant variant,
        string variantName,
        string key,
        string hex,
        List<string> missing)
    {
        if (!app.TryGetResource(key, variant, out object? value))
        {
            missing.Add($"{key}/{variantName}");
            return;
        }
        if (value is not SolidColorBrush brush)
        {
            missing.Add($"{key}/{variantName}");
            return;
        }
        if (!Color.TryParse(hex, out Color parsed))
        {
            missing.Add($"{key}/{variantName} (bad colour '{hex}')");
            return;
        }
        brush.Color = parsed;
    }

    private static Color ParseOr(string hex, Color fallback)
    {
        return Color.TryParse(hex, out Color colour) ? colour : fallback;
    }

    /// <summary>
    /// BgGlow is a single linear approximation of tokens.css bg-glow (Avalonia
    /// cannot stack radial gradients) and it carries the accent, so it has to
    /// follow or the halo stays indigo behind a green button.
    /// </summary>
    private static void SetGlow(
        Application app,
        ThemeVariant variant,
        string variantName,
        string accent,
        string lightAccent,
        List<string> missing)
    {
        if (!app.TryGetResource("BgGlow", variant, out object? value))
        {
            missing.Add($"BgGlow/{variantName}");
            return;
        }
        if (value is not LinearGradientBrush glow || glow.GradientStops.Count < 3)
        {
            missing.Add($"BgGlow/{variantName}");
            return;
        }
        bool dark = variantName == "Dark";
        string accentHex = accent.TrimStart('#');
        glow.GradientStops[0].Color = ParseOr((dark ? "#33" : "#1F") + accentHex, glow.GradientStops[0].Color);
        glow.GradientStops[1].Color = ParseOr("#00" + accentHex, glow.GradientStops[1].Color);
        // tokens.css: the light tail is slate, the dark tail is the light accent.
        glow.GradientStops[2].Color = ParseOr(dark ? "#1A" + lightAccent.TrimStart('#') : "#0D0F172A", glow.GradientStops[2].Color);
    }

    /// <summary>White or ink, whichever is more readable on this accent (WCAG 2.1).</summary>
    private static string ContrastFor(string hex)
    {
        Color colour = Color.Parse(hex);
        double luminance = RelativeLuminance(colour);
        double withWhite = 1.05 / (luminance + 0.05);
        double inkLuminance = RelativeLuminance(Ink);
        double withInk = (Math.Max(luminance, inkLuminance) + 0.05)
                         / (Math.Min(luminance, inkLuminance) + 0.05);
        return withWhite >= withInk ? "#FFFFFF" : "#10121A";
    }

    private static double RelativeLuminance(Color colour)
    {
        static double Channel(byte value)
        {
            double channel = value / 255.0;
            return channel <= 0.03928
                ? channel / 12.92
                : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
        return (0.2126 * Channel(colour.R)) + (0.7152 * Channel(colour.G)) + (0.0722 * Channel(colour.B));
    }

    private static Variant DeriveLight(string hex)
    {
        (double hue, double saturation, double lightness) = ToHsl(Color.Parse(hex));
        return new Variant(hex, FromHsl(hue, saturation, Math.Clamp(lightness - 0.06, 0.04, 0.92)));
    }

    private static Variant DeriveDark(string hex)
    {
        (double hue, double saturation, double lightness) = ToHsl(Color.Parse(hex));
        if (lightness >= 0.66)
        {
            return new Variant(hex, FromHsl(hue, saturation, Math.Clamp(lightness + 0.07, 0.1, 0.92)));
        }
        double brightened = Math.Clamp(lightness + 0.17, 0.1, 0.82);
        double richer = Math.Clamp(saturation + 0.2, 0, 1);
        return new Variant(
            FromHsl(hue, richer, brightened),
            FromHsl(hue, richer, Math.Clamp(brightened + 0.07, 0.1, 0.92)));
    }

    private static (double Hue, double Saturation, double Lightness) ToHsl(Color colour)
    {
        double red = colour.R / 255.0;
        double green = colour.G / 255.0;
        double blue = colour.B / 255.0;
        double max = Math.Max(red, Math.Max(green, blue));
        double min = Math.Min(red, Math.Min(green, blue));
        double lightness = (max + min) / 2;
        if (max == min)
        {
            return (0, 0, lightness);
        }
        double delta = max - min;
        double saturation = lightness > 0.5 ? delta / (2 - max - min) : delta / (max + min);
        double hue;
        if (max == red)
        {
            hue = ((green - blue) / delta) + (green < blue ? 6 : 0);
        }
        else if (max == green)
        {
            hue = ((blue - red) / delta) + 2;
        }
        else
        {
            hue = ((red - green) / delta) + 4;
        }
        return (hue * 60, saturation, lightness);
    }

    private static string FromHsl(double hue, double saturation, double lightness)
    {
        hue = ((hue % 360) + 360) % 360;
        double chroma = (1 - Math.Abs((2 * lightness) - 1)) * saturation;
        double second = chroma * (1 - Math.Abs(((hue / 60) % 2) - 1));
        double offset = lightness - (chroma / 2);
        (double red, double green, double blue) = hue switch
        {
            < 60 => (chroma, second, 0.0),
            < 120 => (second, chroma, 0.0),
            < 180 => (0.0, chroma, second),
            < 240 => (0.0, second, chroma),
            < 300 => (second, 0.0, chroma),
            _ => (chroma, 0.0, second),
        };
        return $"#{ToByte(red + offset):X2}{ToByte(green + offset):X2}{ToByte(blue + offset):X2}";
    }

    private static int ToByte(double channel) => (int)Math.Clamp(Math.Round(channel * 255), 0, 255);
}