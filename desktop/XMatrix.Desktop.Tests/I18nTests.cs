using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace XMatrix.Desktop.Tests;

/// <summary>
/// P4-S13: the three dictionaries and the XAML are checked for the two ways a
/// translated page can silently regress — a key with nothing behind it in one
/// language, and a literal sentence typed straight into a view.
/// </summary>
public sealed class I18nTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "scripts", "i18n-pairs.json")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new InvalidOperationException("could not find the repository root (scripts/i18n-pairs.json)");
    }

    public static TheoryData<string> Languages => new() { "zh", "en", "tw" };

    private static Dictionary<string, string> LoadCatalog(string language)
    {
        string path = Path.Combine(Root, "desktop", "XMatrix.Desktop", "Resources", "i18n", language + ".json");
        using var stream = File.OpenRead(path);
        var catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidOperationException($"{language}.json could not be parsed");
        return catalog;
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_key_has_a_non_empty_value(string language)
    {
        Dictionary<string, string> catalog = LoadCatalog(language);
        Assert.True(catalog.Count > 1000, $"{language}.json only has {catalog.Count} keys");

        List<string> empty = catalog
            .Where(pair => string.IsNullOrWhiteSpace(pair.Value))
            .Select(pair => pair.Key)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();
        Assert.True(empty.Count == 0, $"{language}.json has empty values: {string.Join(", ", empty.Take(20))}");

        // A value that is just its own key means the lookup fell through at
        // generation time; the page would show "settings.mixedPort" to the user.
        List<string> untranslated = catalog
            .Where(pair => pair.Value.Trim() == pair.Key)
            .Select(pair => pair.Key)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();
        Assert.True(untranslated.Count == 0,
            $"{language}.json echoes the key as its value: {string.Join(", ", untranslated.Take(20))}");
    }

    [Fact]
    public void The_three_dictionaries_hold_the_same_keys()
    {
        var zh = LoadCatalog("zh");
        var en = LoadCatalog("en");
        var tw = LoadCatalog("tw");

        Assert.Equal(zh.Count, en.Count);
        Assert.Equal(zh.Count, tw.Count);

        var missing = zh.Keys.Except(en.Keys, StringComparer.Ordinal).ToList();
        missing.AddRange(zh.Keys.Except(tw.Keys, StringComparer.Ordinal));
        Assert.True(missing.Count == 0, "keys missing from en/tw: " + string.Join(", ", missing.Take(20)));

        var extra = en.Keys.Except(zh.Keys, StringComparer.Ordinal).ToList();
        extra.AddRange(tw.Keys.Except(zh.Keys, StringComparer.Ordinal));
        Assert.True(extra.Count == 0, "keys that exist only in en/tw: " + string.Join(", ", extra.Take(20)));
    }

    [Fact]
    public void The_simplified_and_traditional_values_are_not_byte_identical_for_every_key()
    {
        // Language names are self-named on purpose ("简体中文" / "繁體中文"), so a
        // handful may be equal; the whole catalog may not.
        var zh = LoadCatalog("zh");
        var tw = LoadCatalog("tw");
        int same = zh.Count(pair => tw.TryGetValue(pair.Key, out string? value) && value == pair.Value);
        Assert.True(same < zh.Count / 4, $"{same} of {zh.Count} traditional values are byte-identical to simplified");
    }

    /// <summary>
    /// Every user-facing string in a view is a keyed lookup now. This scans the
    /// attribute values of all <c>*.axaml</c> files, after dropping XML comments
    /// (the section banners are allowed to stay Chinese), and fails on any CJK
    /// sentence still typed inline.
    /// </summary>
    [Fact]
    public void Xaml_carries_no_hard_coded_chinese()
    {
        string views = Path.Combine(Root, "desktop", "XMatrix.Desktop");
        string[] files = Directory.GetFiles(views, "*.axaml", SearchOption.AllDirectories);
        Assert.NotEmpty(files);

        var comment = new Regex("<!--.*?-->", RegexOptions.Singleline);
        var attribute = new Regex("(?<name>[A-Za-z_][\\w.:-]*)\\s*=\\s*\"(?<value>[^\"]*)\"", RegexOptions.Singleline);
        var cjk = new Regex("[\\u3000-\\u303f\\u3400-\\u9fff\\uff00-\\uffef]");

        var offenders = new List<string>();
        foreach (string file in files)
        {
            string text = comment.Replace(File.ReadAllText(file), string.Empty);
            foreach (Match match in attribute.Matches(text))
            {
                if (!cjk.IsMatch(match.Groups["value"].Value))
                {
                    continue;
                }
                int line = text.AsSpan(0, match.Index).Count('\n') + 1;
                offenders.Add($"{Path.GetFileName(file)}:{line} {match.Groups["name"].Value}=\"{match.Groups["value"].Value}\"");
            }
        }

        Assert.True(offenders.Count == 0,
            "XAML attributes still contain Chinese: " + string.Join(" | ", offenders.Take(20)));
    }
}