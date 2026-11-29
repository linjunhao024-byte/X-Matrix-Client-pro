using XMatrix.Desktop.Services;
using Xunit;

namespace XMatrix.Desktop.Tests;

/// <summary>
/// P4-S9: the pure formatting behind the kernel-update card. The card shows the
/// archive's byte count and decides whether to say "可以更新" / "已是最新"; both
/// are plain functions so they can be checked without a window or a core.
/// </summary>
public sealed class KernelFormatTests
{
    [Fact]
    public void Byte_count_is_a_grouped_integer()
    {
        Assert.Equal("17,500,000", KernelFormat.ByteCount(17_500_000));
        Assert.Equal("0", KernelFormat.ByteCount(0));
        Assert.Equal("1,024", KernelFormat.ByteCount(1024));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Byte_count_of_a_broken_value_is_zero_not_nonsense(double bytes)
    {
        Assert.Equal("0", KernelFormat.ByteCount(bytes));
    }

    [Fact]
    public void Human_size_uses_1024_based_units()
    {
        Assert.Equal("16.7 MB", KernelFormat.HumanSize(17_500_000));
        Assert.Equal("1.5 KB", KernelFormat.HumanSize(1536));
        Assert.Equal("512 B", KernelFormat.HumanSize(512));
        Assert.Equal("0 B", KernelFormat.HumanSize(-3));
    }

    [Theory]
    [InlineData("26.11.9", "26.10.31", 1)]
    [InlineData("26.10.31", "26.11.9", -1)]
    [InlineData("1.14.4", "1.14.4", 0)]
    [InlineData("v1.14.4", "1.14.4", 0)]
    [InlineData("1.14", "1.14.4", -1)]
    [InlineData("1.14.4", "1.14", 1)]
    [InlineData("26.11.9", "26.11", 1)]
    public void Versions_compare_segment_by_segment(string left, string right, int expected)
    {
        Assert.Equal(expected, KernelFormat.CompareVersions(left, right));
    }

    [Fact]
    public void A_kernel_self_report_compares_like_its_version()
    {
        // The core normalises `xray version` with version_from_self_report, but
        // when it cannot, the raw sentence reaches the card. It must still
        // compare sensibly instead of throwing.
        Assert.Equal(0, KernelFormat.CompareVersions("Xray 26.11.9 (go1.24)", "26.11.9"));
    }

    [Theory]
    [InlineData(null, "1.0")]
    [InlineData("1.0", null)]
    [InlineData("", "1.0")]
    [InlineData("nope", "1.0")]
    public void An_unknown_spelling_has_no_verdict(string? left, string? right)
    {
        Assert.Null(KernelFormat.CompareVersions(left, right));
    }

    [Fact]
    public void Short_hash_is_twelve_hex_chars_or_the_whole_string()
    {
        Assert.Equal("a1b2c3d4e5f6", KernelFormat.ShortHash("a1b2c3d4e5f6a7b8c9d0"));
        Assert.Equal("abc", KernelFormat.ShortHash("abc"));
        Assert.Equal(string.Empty, KernelFormat.ShortHash(null));
    }
}
