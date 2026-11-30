namespace XMatrix.Desktop.Services;

/// <summary>
/// The shell-side line buffer behind the log page.
///
/// The core only hands over raw bytes (`engine_log_tail` / `engine_log_delta`);
/// splitting them into lines, filtering them, and keeping the on-screen list
/// bounded is the shell's job. Doing it here — as a plain class with no control
/// or Dispatcher dependency — is what makes the behaviour testable without
/// launching the app.
///
/// Two details matter in practice:
///   * a delta can end in the middle of a line (the kernel wrote
///     "connect" now and "ion established\n" one second later), so the tail of
///     the last chunk is held as <c>_pending</c> and joined with the next one;
///   * a chunk can end with a bare "\r" while the "\n" arrives in the next
///     chunk, which is why CRLF is stripped per completed line, not per chunk.
///
/// The buffer keeps at most <see cref="MaxLines"/> logical lines (a pending
/// partial line counts as one). When more arrive the oldest are dropped and
/// <see cref="Truncated"/> turns on, so the page can say it is not showing the
/// whole file instead of silently lying about the count.
/// </summary>
public sealed class LogBuffer
{
    /// <summary>How many lines the page keeps; the rest are dropped oldest-first.</summary>
    public const int MaxLines = 3000;

    /// <summary>
    /// A wall of text with no newline (a kernel dumping a config, a binary blob)
    /// must not grow the pending line without bound. Only the tail is kept; the
    /// page's footnote says so.
    /// </summary>
    private const int MaxPendingChars = 200_000;

    private readonly List<string> _lines = [];

    private string _pending = string.Empty;

    /// <summary>True once at least one oldest line was dropped for the 3000-line cap.</summary>
    public bool Truncated { get; private set; }

    /// <summary>Logical line count: completed lines plus a not-yet-finished tail line.</summary>
    public int Total => _lines.Count + (_pending.Length > 0 ? 1 : 0);

    /// <summary>Every retained line, oldest first, with the trailing CR already gone.</summary>
    public IReadOnlyList<string> Snapshot()
    {
        if (_pending.Length == 0)
        {
            return _lines;
        }

        var all = new List<string>(_lines.Count + 1);
        all.AddRange(_lines);
        all.Add(TrimEndCr(_pending));
        return all;
    }

    /// <summary>Drop everything (new source tab, clear button, file got shorter).</summary>
    public void Reset()
    {
        _lines.Clear();
        _pending = string.Empty;
        Truncated = false;
    }

    /// <summary>Replace the buffer with a whole tail snapshot.</summary>
    public void Load(string? text)
    {
        Reset();
        Append(text);
    }

    /// <summary>
    /// Append one chunk of text. Newlines split lines; the unterminated tail is
    /// kept for the next call so a line split across two deltas is not shown as
    /// two half lines.
    /// </summary>
    public void Append(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        string combined = _pending + text;
        int start = 0;
        while (true)
        {
            int newline = combined.IndexOf('\n', start);
            if (newline < 0)
            {
                break;
            }
            _lines.Add(TrimEndCr(combined[start..newline]));
            start = newline + 1;
        }

        _pending = combined[start..];
        if (_pending.Length > MaxPendingChars)
        {
            _pending = _pending[^MaxPendingChars..];
        }

        Trim();
    }

    /// <summary>
    /// Lines visible under a filter. A blank needle means "everything"; the
    /// match is a case-insensitive substring, exactly like the old shell's
    /// <c>toLowerCase().includes()</c>.
    /// </summary>
    public IReadOnlyList<string> Filter(string? needle)
    {
        IReadOnlyList<string> all = Snapshot();
        string query = needle?.Trim() ?? string.Empty;
        if (query.Length == 0)
        {
            return all;
        }

        var matched = new List<string>();
        foreach (string line in all)
        {
            if (line.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                matched.Add(line);
            }
        }
        return matched;
    }

    /// <summary>Join what a filter returns, one line per row, for the clipboard.</summary>
    public static string JoinForCopy(IEnumerable<string> lines)
        => string.Join("\n", lines);

    private void Trim()
    {
        while (_lines.Count + (_pending.Length > 0 ? 1 : 0) > MaxLines)
        {
            if (_lines.Count == 0)
            {
                // Only the pending line is left and it alone is over the cap;
                // dropping the start of a line would corrupt the next one, so
                // the whole pending tail goes. This is unreachable in practice
                // (the cap is about lines, not one line's length).
                _pending = string.Empty;
                return;
            }
            _lines.RemoveAt(0);
            Truncated = true;
        }
    }

    private static string TrimEndCr(string line)
        => line.EndsWith('\r') ? line[..^1] : line;
}