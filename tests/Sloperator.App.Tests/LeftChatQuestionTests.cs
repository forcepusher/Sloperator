using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Sloperator.App.ViewModels;
using Sloperator.App.Views;
using Sloperator.Core.Platform;
using Xunit;

namespace Sloperator.App.Tests;

/// <summary>The question over the box when a chat is left with programs its commands started still running (the user, 2026-12-05).</summary>
public sealed class LeftChatQuestionTests
{
    private static readonly LeftProgram[] Left =
    [
        new(10, "kate", 210L << 20, "kate notes.txt"),
        new(731177, "qemu-system-x86", 6L << 30, "qemu-system-x86_64 -name debian-lab"),
        new(736175, "qemu-system-x86", 3277L << 20, "qemu-system-x86_64 -name win10"),
    ];

    [Fact]
    public void It_names_the_chat_the_kinds_biggest_first_and_the_memory()
    {
        var question = new LeftChatQuestion("Debian lab", Left, _ => Task.CompletedTask);
        Assert.Equal("\"Debian lab\" left 3 programs running (2 × qemu-system-x86, kate), 9.4 GB of memory. Stop them, or keep them running?", question.Text);
        Assert.Equal("Stop them", question.StopText);
        var one = new LeftChatQuestion(null, [Left[0]], _ => Task.CompletedTask);
        Assert.Equal("The chat you left left 1 program running (kate), 210 MB of memory. Stop it, or keep it running?", one.Text);
        Assert.Equal("Stop it", one.StopText);
    }

    [Fact]
    public async Task Stop_them_gives_every_pid_and_keep_gives_none()
    {
        IReadOnlyList<int>? stopped = [-1];
        await new LeftChatQuestion("x", Left, pids => { stopped = pids; return Task.CompletedTask; }).StopThemCommand.ExecuteAsync(null);
        Assert.Equal([10, 731177, 736175], stopped);

        await new LeftChatQuestion("x", Left, pids => { stopped = pids; return Task.CompletedTask; }).KeepCommand.ExecuteAsync(null);
        Assert.Null(stopped);
    }

    [Fact]
    public void Many_program_rows_scroll_and_leave_the_message_box_in_the_window()
    {
        HeadlessApp.Run(() =>
        {
            var main = new MainWindow();
            var scroll = main.FindControl<ScrollViewer>("ProgramsScroll")!;
            var items = main.FindControl<ItemsControl>("ProgramsItems")!;
            items.ItemsSource = Enumerable.Range(1, 20)
                .Select(pid => new RunningProgramRow(new LeftProgram(pid, "PING", 4L << 20, "ping -n 600 127.0.0.1"), _ => { }))
                .ToArray();
            var input = main.FindControl<Border>("InputRow")!;
            var inputStack = (StackPanel)input.Child!;
            Control programPanel = scroll;
            while (programPanel.Parent != inputStack)
                programPanel = (Control)programPanel.Parent!;
            var composer = inputStack.Children.Last();
            foreach (var child in inputStack.Children)
                child.IsVisible = child == programPanel || child == composer;
            for (var parent = scroll.Parent as Control; parent is not null && parent != input; parent = parent.Parent as Control)
                parent.IsVisible = true;
            ((Panel)input.Parent!).Children.Remove(input);
            var window = new Window { Width = 900, Height = 793, Content = input };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.True(scroll.Extent.Height > scroll.Viewport.Height, $"Extent {scroll.Extent.Height}, viewport {scroll.Viewport.Height}");
            Assert.True(scroll.Viewport.Height <= 320, $"The list took {scroll.Viewport.Height} DIP");
            Assert.True(input.IsEffectivelyVisible && input.Bounds.Height > 0, "The message box was pushed out of the window");
            Assert.True(input.Bounds.Bottom <= window.ClientSize.Height, $"The message box ended at {input.Bounds.Bottom} in a {window.ClientSize.Height} DIP window; scroll bounds {scroll.Bounds}; input {input.Bounds}");

            scroll.Offset = new Vector(0, scroll.Extent.Height);
            window.UpdateLayout();
            Assert.True(scroll.Offset.Y > 0, "The later program rows could not be scrolled into view");
            window.Close();
            return true;
        });
    }

    [Fact]
    public void A_row_says_its_program_and_follows_its_memory()
    {
        RunningProgramRow? asked = null;
        var row = new RunningProgramRow(Left[1], r => asked = r);
        Assert.Equal(("qemu-system-x86 · pid 731177", "6.0 GB"), (row.Title, row.Size));
        row.Program = Left[1] with { Memory = 7L << 30 };
        Assert.Equal("7.0 GB", row.Size);
        row.StopCommand.Execute(null);
        Assert.Same(row, asked);
    }
}
