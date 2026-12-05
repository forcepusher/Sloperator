using Sloperator.App.ViewModels;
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
