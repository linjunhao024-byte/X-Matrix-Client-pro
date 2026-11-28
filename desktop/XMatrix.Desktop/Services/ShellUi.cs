using System.Text;
using System.Text.Json;

namespace XMatrix.Desktop.Services;

/// <summary>
/// The only file the shell writes for its own appearance. It is deliberately
/// separate from the core's `store.json`: the theme is a shell concern, and the
/// core never reads it.
/// </summary>
public sealed record ShellUi(bool Dark)
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "com.xmatrix.client",
        "shell-ui.json");

    /// <summary>Last write/read failure, for the shell log. Never thrown.</summary>
    public static string? LastError { get; private set; }

    /// <summary>No BOM: the file is a small JSON document for other tools too.</summary>
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Missing or unreadable file means light mode, not a crash.</summary>
    public static ShellUi Read(string? path = null)
    {
        LastError = null;
        path ??= DefaultPath;
        if (!File.Exists(path))
        {
            return new ShellUi(false);
        }
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("dark", out JsonElement dark)
                && dark.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return new ShellUi(dark.GetBoolean());
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            LastError = $"{path}: {error.Message}";
        }
        return new ShellUi(false);
    }

    /// <summary>
    /// Writes atomically through a sibling temp file so a crash mid-write cannot
    /// leave a truncated JSON that would silently reset the next launch to light.
    /// </summary>
    public static void Save(bool dark, string? path = null)
    {
        LastError = null;
        path ??= DefaultPath;
        try
        {
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new { dark }), Utf8);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            LastError = $"{path}: {error.Message}";
        }
    }
}