#if WINDOWS || LINUX
using System.Diagnostics;
using System.Text.Json.Nodes;
using Sloperator.Core.Platform;
using Sloperator.Core.Settings;
using Sloperator.Core.Tools;
using Xunit;

namespace Sloperator.Core.Tests;

/// <summary>
/// What a chat's commands leave running, on the real OS: a command starts a program in the background, its
/// result says so, the chat's list has it, and Stop ends it (a job object a chat on Windows, a systemd scope a
/// command on Linux; see ShellGroup).
/// </summary>
public class ChatProgramsTests
{
    [Fact]
    public async Task A_program_left_running_is_reported_listed_and_stopped()
    {
#if WINDOWS
        IPlatformServices platform = new Sloperator.Platform.Windows.WindowsPlatform();
        // A program of its own, hidden, that keeps running after the command: as Start-Process leaves one.
        const string command = "Start-Process ping -ArgumentList '-n','120','127.0.0.1' -WindowStyle Hidden; 'started'";
        const string name = "PING";
#else
        Assert.SkipWhen(!File.Exists("/usr/bin/systemd-run") && !File.Exists("/bin/systemd-run"), "No systemd here.");
        IPlatformServices platform = new Sloperator.Platform.Linux.LinuxPlatform();
        const string command = "setsid -f sleep 120; echo started";
        const string name = "sleep";
#endif
        var chatDirectory = Path.Combine(Path.GetTempPath(), $"test-{Guid.NewGuid():N}"[..20]);
        var ctx = new ToolContext { Platform = platform, Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath(), ChatDirectory = chatDirectory };
        var chat = ShellGroup.ChatOf(chatDirectory);
        try
        {
            var result = await new ShellTool().ExecuteAsync(new JsonObject { ["command"] = command }, ctx, CancellationToken.None);
            Assert.False(result.IsError, result.Text);
            Assert.Contains("Left running after the command (1 process", result.Text);
            Assert.Contains(name, result.Text, StringComparison.OrdinalIgnoreCase);

            var listed = platform.ChatPrograms(chat);
            var program = Assert.Single(listed);
            Assert.Equal(name, program.Name, ignoreCase: true);
            Assert.True(program.Memory > 0);

            var stopped = Stopwatch.StartNew();
            platform.StopPrograms([program.Pid]);
            Assert.Empty(platform.ChatPrograms(chat));
            Assert.True(stopped.Elapsed < TimeSpan.FromSeconds(10), $"took {stopped.Elapsed}");
        }
        finally
        {
            platform.StopPrograms(platform.ChatPrograms(chat).Select(p => p.Pid).ToList());
        }
    }
}
#endif
