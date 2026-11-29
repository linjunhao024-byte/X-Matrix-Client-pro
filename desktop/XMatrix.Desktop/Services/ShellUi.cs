using System.IO;
using System.Text;
using System.Text.Json;

namespace XMatrix.Desktop.Services;

/// <summary>
/// The shell's own preferences, kept out of the core's settings.json:
/// the theme variant, the accent colour and the interface language. One small
/// JSON file, written atomically, so a crash mid-write cannot leave a half file
/// that makes the next start throw. `Language` is one of zh / en / tw; the
/// shell validates it in <see cref="Loc"/>, this record only carries it.
/// </summary>
public sealed record ShellUi(bool Dark, string? Accent = null, string? Language = null)
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "com.xmatrix.client",
        "shell-ui.json");

    /// <summary>The reason the last read/save failed, or null when it worked.</summary>
    public static string? LastError { get; private set; }

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Read the file. A missing file (or a broken one) is not an error on its
    /// own: the shell still starts, with the defaults. The accent is normalised
    /// here, so a hand-edited file cannot paint an invalid colour.
    /// </summary>
    public static ShellUi Read(string? path = null)
    {
        LastError = null;
        path ??= DefaultPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            return new ShellUi(false);
        }
        try
        {
            if (!File.Exists(path))
            {
                return new ShellUi(false);
            }
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new ShellUi(false);
            }
            bool dark = document.RootElement.TryGetProperty("dark", out JsonElement darkValue)
                && darkValue.ValueKind is JsonValueKind.True or JsonValueKind.False
                && darkValue.GetBoolean();
            string? accent = document.RootElement.TryGetProperty("accent", out JsonElement accentValue)
                && accentValue.ValueKind == JsonValueKind.String
                ? accentValue.GetString()
                : null;
            string? language = document.RootElement.TryGetProperty("language", out JsonElement languageValue)
                && languageValue.ValueKind == JsonValueKind.String
                ? languageValue.GetString()?.Trim()
                : null;
            return new ShellUi(dark, AccentTheme.Normalize(accent), string.IsNullOrEmpty(language) ? null : language);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            LastError = exception.Message;
            return new ShellUi(false);
        }
    }

    /// <summary>
    /// Write the file: a temp file + move, same directory, so a concurrent read
    /// either sees the old file or the new one. A null accent omits the field
    /// entirely — that is what "reset to the default accent" looks like on disk.
    /// The language is written whenever it is a non-empty string; a null one
    /// leaves the field out (only possible for a caller that deliberately does
    /// not want to touch it).
    /// </summary>
    public static void Save(bool dark, string? accent = null, string? path = null, string? language = null)
    {
        LastError = null;
        path ??= DefaultPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            LastError = "设置文件路径为空。";
            return;
        }
        try
        {
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            var payload = new Dictionary<string, object> { ["dark"] = dark };
            if (accent is not null)
            {
                payload["accent"] = accent;
            }
            if (!string.IsNullOrWhiteSpace(language))
            {
                payload["language"] = language.Trim();
            }
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(payload), Utf8);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            LastError = exception.Message;
        }
    }
}