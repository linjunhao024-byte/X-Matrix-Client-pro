using XMatrix.Desktop.Services;
using Xunit;

namespace XMatrix.Desktop.Tests;

/// <summary>
/// The log page's shell-side buffer. The core only hands over byte ranges; the
/// page decides where a line begins (a delta can stop mid-line), which lines a
/// filter keeps, and when the on-screen list has grown past its 3000-line cap.
/// All of that is in <see cref="LogBuffer"/>, so it is checked here without a
/// window or a kernel.
/// </summary>
public sealed class LogBufferTests
{
    [Fact]
    public void A_chunk_that_ends_mid_line_is_joined_with_the_next_one()
    {
        var buffer = new LogBuffer();
        buffer.Append("connect");
        Assert.Equal(1, buffer.Total);

        buffer.Append("ion established\nnext\n");

        Assert.Equal(["connection established", "next"], buffer.Snapshot());
        Assert.Equal(2, buffer.Total);
    }

    [Fact]
    public void Crlf_is_stripped_per_completed_line_even_when_split_across_chunks()
    {
        var buffer = new LogBuffer();
        buffer.Append("a\r");
        buffer.Append("\nb\r\n");

        Assert.Equal(["a", "b"], buffer.Snapshot());
    }

    [Fact]
    public void Filter_is_a_case_insensitive_substring_and_blank_means_everything()
    {
        var buffer = new LogBuffer();
        buffer.Load("CONNECTED to example.com\nread timeout\nconnected again\n");

        Assert.Equal(3, buffer.Filter(null).Count);
        Assert.Equal(3, buffer.Filter("   ").Count);
        Assert.Equal(["CONNECTED to example.com", "connected again"], buffer.Filter("connected"));
        Assert.Equal(["read timeout"], buffer.Filter("TIMEOUT"));
        Assert.Empty(buffer.Filter("no-such-line"));
    }

    [Fact]
    public void The_window_never_grows_past_3000_lines_and_says_it_dropped_old_ones()
    {
        var buffer = new LogBuffer();
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < LogBuffer.MaxLines + 25; i++)
        {
            text.Append("line ").Append(i).Append('\n');
        }

        buffer.Append(text.ToString());

        Assert.Equal(LogBuffer.MaxLines, buffer.Total);
        Assert.True(buffer.Truncated);
        Assert.Equal($"line {LogBuffer.MaxLines + 24}", buffer.Snapshot()[^1]);
        Assert.DoesNotContain("line 0", buffer.Snapshot());
        Assert.Equal($"line {25}", buffer.Snapshot()[0]);
    }

    [Fact]
    public void An_unfinished_line_counts_as_one_line_until_the_newline_arrives()
    {
        var buffer = new LogBuffer();
        buffer.Append("one\npartial");

        Assert.Equal(2, buffer.Total);
        Assert.Equal(["one", "partial"], buffer.Snapshot());

        buffer.Append(" continued\n");

        Assert.Equal(2, buffer.Total);
        Assert.Equal(["one", "partial continued"], buffer.Snapshot());
    }

    [Fact]
    public void Load_replaces_everything_including_the_truncation_flag()
    {
        var buffer = new LogBuffer();
        buffer.Append("old\n");
        buffer.Append(string.Concat(Enumerable.Repeat("x\n", LogBuffer.MaxLines + 1)));
        Assert.True(buffer.Truncated);

        buffer.Load("fresh\n");

        Assert.False(buffer.Truncated);
        Assert.Equal(["fresh"], buffer.Snapshot());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void An_empty_chunk_changes_nothing(string? chunk)
    {
        var buffer = new LogBuffer();
        buffer.Append("kept\n");
        buffer.Append(chunk);

        Assert.Equal(["kept"], buffer.Snapshot());
    }

    [Fact]
    public void Copy_joins_the_visible_lines_one_per_line()
    {
        Assert.Equal("a\nb", LogBuffer.JoinForCopy(["a", "b"]));
        Assert.Equal(string.Empty, LogBuffer.JoinForCopy([]));
    }
}