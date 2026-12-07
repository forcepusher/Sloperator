using Sloperator.App.ViewModels;
using Sloperator.Core.Chats;
using Xunit;

namespace Sloperator.App.Tests;

/// <summary>The chat on screen stays small during a long run without losing prompts from its saved copy.</summary>
public sealed class ChatPersistenceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sloperator-chat-persistence-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void A_long_tool_run_saves_and_reopens_the_first_and_later_prompts_exactly_once()
    {
        const string original = "Investigate why the game fails to load on iOS.";
        const string later = "Compare the iPad results with iPhone too.";

        var (visible, loaded) = HeadlessApp.Run(() =>
        {
            List<ChatItemViewModel> items = [new UserMessageItem(original)];
            for (var i = 0; i < 405; i++)
            {
                if (i == 200) items.Add(new UserMessageItem(later));
                items.Add(new ToolCallItem($"call-{i}", "read_file", $"Read file {i}") { State = ToolItemState.Done });
            }
            items.Add(new AssistantMessageItem { Text = "Investigation complete.", IsStreaming = false });

            MainWindowViewModel.TrimItems(items);
            var store = new ChatStore(_dir);
            store.Save(new SavedChat
            {
                Id = "long-run",
                Title = original,
                Entries = items.Select(MainWindowViewModel.ToEntry).ToList(),
            });
            return (items.Count, store.Load("long-run")!.Entries);
        });

        Assert.Equal(400, visible);
        Assert.Equal(400, loaded.Count);
        Assert.Equal(ChatEntryKind.User, loaded[0].Kind);
        Assert.Equal(original, loaded[0].Text);
        Assert.Equal([original, later], loaded.Where(e => e.Kind == ChatEntryKind.User).Select(e => e.Text!).ToArray());
        Assert.Contains(loaded, e => e.Kind == ChatEntryKind.Assistant && e.Text == "Investigation complete.");
    }
}
