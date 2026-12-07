using Avalonia.Controls;
using Avalonia.LogicalTree;
using Sloperator.App.Views;
using Xunit;

namespace Sloperator.App.Tests;

/// <summary>The everyday update controls lead General; text recognition is Advanced's last section.</summary>
public sealed class SettingsLayoutTests
{
    [Fact]
    public void Updates_lead_General_and_text_recognition_ends_Advanced()
    {
        HeadlessApp.Run(() =>
        {
            var window = new SettingsWindow();
            var tabs = window.FindControl<TabControl>("Tabs")!;
            var general = Page(tabs, 0);
            var advanced = Page(tabs, 1);

            Assert.Equal("Updates", Heading(general.Children[0]));
            Assert.DoesNotContain(general.GetLogicalDescendants().OfType<StackPanel>(),
                panel => panel.Children.FirstOrDefault() is TextBlock { Text: "Text recognition" });

            Assert.Equal("Screenshots", Heading(advanced.Children[0]));
            Assert.DoesNotContain(advanced.Children.OfType<TextBlock>(), text => text.Text == "Updates");
            var recognition = Assert.IsType<StackPanel>(advanced.Children[^1]);
            Assert.Equal("Text recognition", Heading(recognition.Children[0]));
            return true;
        });
    }

    private static StackPanel Page(TabControl tabs, int index)
    {
        var page = Assert.IsType<TabItem>(tabs.Items[index]);
        var scroll = Assert.IsType<ScrollViewer>(page.Content);
        return Assert.IsType<StackPanel>(scroll.Content);
    }

    private static string? Heading(Control control) => Assert.IsType<TextBlock>(control).Text;
}
