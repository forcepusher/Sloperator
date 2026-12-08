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

#if WINDOWS
    [Fact]
    public async Task A_kept_program_is_found_again_after_the_platform_restarts()
    {
        var stateDirectory = Path.Combine(Path.GetTempPath(), $"sloperator-programs-{Guid.NewGuid():N}");
        var chatDirectory = Path.Combine(Path.GetTempPath(), $"test-{Guid.NewGuid():N}"[..20]);
        var chat = ShellGroup.ChatOf(chatDirectory);
        var pid = 0;
        var first = new Sloperator.Platform.Windows.WindowsPlatform(stateDirectory);
        try
        {
            var ctx = new ToolContext { Platform = first, Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath(), ChatDirectory = chatDirectory };
            var result = await new ShellTool().ExecuteAsync(new JsonObject
            {
                ["command"] = "Start-Process ping -ArgumentList '-n','120','127.0.0.1' -WindowStyle Hidden; 'started'",
            }, ctx, CancellationToken.None);
            Assert.False(result.IsError, result.Text);
            pid = Assert.Single(first.ChatPrograms(chat)).Pid;
        }
        finally
        {
            first.Dispose(); // the last job handle goes, as it does when Sloperator exits; the ping stays
        }

        try
        {
            using (var alive = Process.GetProcessById(pid))
                Assert.False(alive.HasExited);
            using var restarted = new Sloperator.Platform.Windows.WindowsPlatform(stateDirectory);
            var program = Assert.Single(restarted.ChatPrograms(chat));
            Assert.Equal(pid, program.Pid);
            Assert.Equal("PING", program.Name, ignoreCase: true);
            restarted.StopPrograms([pid]);
            Assert.False(File.Exists(Path.Combine(stateDirectory, chat + ".programs")));
            Assert.Empty(restarted.ChatPrograms(chat));
        }
        finally
        {
            try
            {
                using var left = Process.GetProcessById(pid);
                if (!left.HasExited)
                    left.Kill();
            }
            catch (ArgumentException) { }
            if (Directory.Exists(stateDirectory))
                Directory.Delete(stateDirectory, recursive: true);
        }
    }

    [Fact]
    public void Deleting_a_chat_forgets_its_programs_without_stopping_them()
    {
        var stateDirectory = Path.Combine(Path.GetTempPath(), $"sloperator-programs-{Guid.NewGuid():N}");
        var chat = $"test_{Guid.NewGuid():N}";
        Directory.CreateDirectory(stateDirectory);
        using var ping = Process.Start(new ProcessStartInfo("ping")
        {
            ArgumentList = { "-n", "120", "127.0.0.1" },
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        try
        {
            var file = Path.Combine(stateDirectory, chat + ".programs");
            File.WriteAllText(file, $"{ping.Id} {ping.StartTime.ToUniversalTime().Ticks}{Environment.NewLine}");
            using var platform = new Sloperator.Platform.Windows.WindowsPlatform(stateDirectory);
            Assert.Single(platform.ChatPrograms(chat));
            platform.ForgetChatPrograms(chat);
            Assert.False(File.Exists(file));
            Assert.False(ping.HasExited);
        }
        finally
        {
            if (!ping.HasExited)
                ping.Kill();
            Directory.Delete(stateDirectory, recursive: true);
        }
    }

    [Fact]
    public void A_remembered_pid_with_another_start_time_is_not_listed()
    {
        var stateDirectory = Path.Combine(Path.GetTempPath(), $"sloperator-programs-{Guid.NewGuid():N}");
        var chat = $"test_{Guid.NewGuid():N}";
        Directory.CreateDirectory(stateDirectory);
        using var ping = Process.Start(new ProcessStartInfo("ping")
        {
            ArgumentList = { "-n", "120", "127.0.0.1" },
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        try
        {
            File.WriteAllText(Path.Combine(stateDirectory, chat + ".programs"), $"{ping.Id} 1{Environment.NewLine}");
            using var platform = new Sloperator.Platform.Windows.WindowsPlatform(stateDirectory);
            Assert.Empty(platform.ChatPrograms(chat));
        }
        finally
        {
            if (!ping.HasExited)
                ping.Kill();
            Directory.Delete(stateDirectory, recursive: true);
        }
    }
#endif
}
#endif
