using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using XMatrix.Desktop.Services;
using Xunit;
using XMatrix.Desktop.Views;

namespace XMatrix.Desktop.Tests;

[Collection("i18n-live")]
public class RuntimeProbeTests
{
    [Fact]
    public void Markup_extension_localizes_and_follows_language()
    {
        AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
        var view = new PlaceholderView();
        var texts = view.GetLogicalDescendants().OfType<TextBlock>().ToList();
        Assert.NotEmpty(texts);
        Assert.Equal(Loc.T("page.placeholder.title"), texts[0].Text);
        string before = texts[0].Text!;
        Loc.SetLanguage("en");
        Dispatcher.UIThread.RunJobs();
        Assert.True(texts[0].Text != before, $"still {before}");
        Loc.SetLanguage("zh");
    }
}
