using System.Text.Json.Nodes;
using Sloperator.Core.Platform;
using Sloperator.Core.Settings;
using Sloperator.Core.Tools;
using Xunit;

namespace Sloperator.Core.Tests;

public sealed class LeftProgramsTests
{
    [Fact]
    public void GroupIsNamedAfterTheChatFolderWithoutDashes()
    {
        // A dash in a slice's name makes a slice inside a slice.
        var g = ShellGroup.For("/home/u/SloperatorData/chats/20261129-202133-1f6165/");
        Assert.Equal("20261129_202133_1f6165", g.Chat);
        Assert.Matches("^[0-9a-f]{10}$", g.Run);
        Assert.NotEqual(g.Run, ShellGroup.For("/x/20261129-202133-1f6165").Run);
    }

    [Fact]
    public void GroupWithoutAChatIsThisProcesss()
    {
        Assert.Equal($"process{Environment.ProcessId}", ShellGroup.For(null).Chat);
    }

    [Fact]
    public void NothingLeftSaysNothing()
    {
        Assert.Null(LeftProgram.Describe([]));
    }

    [Fact]
    public void LeftProgramsAreListedBiggestFirst()
    {
        var text = LeftProgram.Describe([
            new LeftProgram(10, "sleep", 2L << 20, "sleep 300"),
            new LeftProgram(731177, "qemu-system-x86", 6L << 30, "qemu-system-x86_64 -name win10 -m 6G"),
        ])!;
        Assert.StartsWith("Left running after the command (2 processes, 6.0 GB of memory):", text);
        Assert.True(text.IndexOf("pid 731177", StringComparison.Ordinal) < text.IndexOf("pid 10 ", StringComparison.Ordinal));
        Assert.Contains("kill <pid>", text);
    }

    [Fact]
    public async Task ShellResultCarriesWhatThePlatformFoundLeft()
    {
        var platform = new LeftOverPlatform();
        var ctx = new ToolContext { Platform = platform, Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath(), ChatDirectory = "/c/20261205-1" };
        var result = await new ShellTool().ExecuteAsync(new JsonObject { ["command"] = OperatingSystem.IsWindows() ? "Write-Output hi" : "echo hi" }, ctx, CancellationToken.None);
        Assert.Contains("pid 42 qemu", result.Text);
        Assert.Equal("20261205_1", platform.Asked!.Chat);
    }

    private sealed class LeftOverPlatform : IPlatformServices
    {
        private readonly FakePlatform _inner = new();
        public ShellGroup? Asked;
        public string Name => _inner.Name;
        public IScreenCapture Screen => _inner;
        public IInputController Input => _inner;
        public IStopKey StopKey => _inner.StopKey;
        public IHostWindow HostWindow => _inner.HostWindow;
        public IInputOverlay InputOverlay => _inner.InputOverlay;
        public System.Diagnostics.ProcessStartInfo CreateShellStartInfo(string command) =>
            OperatingSystem.IsWindows() ? _inner.CreateShellStartInfo(command) : new("/bin/sh") { ArgumentList = { "-c", command } };
        public IReadOnlyList<LeftProgram> LeftRunning(ShellGroup group)
        {
            Asked = group;
            return [new LeftProgram(42, "qemu", 1L << 30, "qemu-system-x86_64")];
        }
    }
}
