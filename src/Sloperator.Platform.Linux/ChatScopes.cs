using System.Diagnostics;
using Sloperator.Core.Platform;

namespace Sloperator.Platform.Linux;

/// <summary>
/// run_shell's commands in systemd scopes of their own, out of Sloperator's unit: one scope a
/// command, in a slice a chat (sloperator-chats-&lt;chat&gt;.slice, under sloperator.slice). Started
/// from Sloperator's unit, a program the agent left running (four QEMU machines, 2026-12-05) was
/// part of Sloperator for systemd, and when the kernel ended one for want of memory systemd stopped
/// the whole unit, Sloperator with it. In its own scope, with OOMPolicy=continue, the kernel ends the
/// program and nothing else; and what a command left running is found again by its scope's cgroup.
/// Where there is no systemd user manager, the plain shell, and its programs are found by
/// <see cref="RunVariable"/> in their environment instead.
/// </summary>
internal static class ChatScopes
{
    /// <summary>Set in every command's environment to its group's run id, and inherited by all it starts.</summary>
    public const string RunVariable = "SLOPERATOR_RUN";
    public const string ChatVariable = "SLOPERATOR_CHAT";

    /// <summary>Whether systemd-run can start a scope in the user's manager here: tried once, a scope that runs true.</summary>
    private static readonly Lazy<bool> Available = new(() =>
    {
        if (!LinuxPlatform.OnPath("systemd-run") || !LinuxPlatform.OnPath("systemctl"))
            return false;
        try
        {
            using var probe = Process.Start(new ProcessStartInfo("systemd-run")
            {
                ArgumentList = { "--user", "--scope", "--quiet", "--collect", "--", "true" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            if (probe is null)
                return false;
            if (!probe.WaitForExit(5000))
            {
                try { probe.Kill(); }
                catch (InvalidOperationException) { }
                return false;
            }
            return probe.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    });

    public static string Slice(ShellGroup g) => $"sloperator-chats-{g.Chat}.slice";
    public static string Scope(ShellGroup g) => $"sloperator-{g.Chat}-{g.Run}.scope";

    /// <param name="shell">The shell and its arguments that run the command.</param>
    public static ProcessStartInfo StartInfo(string shell, string command, ShellGroup group)
    {
        ProcessStartInfo psi;
        if (Available.Value)
        {
            // systemd-run execs the shell in the scope: the same pid, output and exit code.
            psi = new ProcessStartInfo("systemd-run")
            {
                ArgumentList =
                {
                    "--user", "--scope", "--quiet", "--collect",
                    $"--slice={Slice(group)}", $"--unit={Scope(group)}",
                    // A program of it the kernel ends for memory ends alone, the rest of the scope going on.
                    "--property=OOMPolicy=continue",
                    "--", shell, "-c", command,
                },
            };
        }
        else
        {
            psi = new ProcessStartInfo(shell) { ArgumentList = { "-c", command } };
        }
        psi.Environment[ChatVariable] = group.Chat;
        psi.Environment[RunVariable] = group.Run;
        return psi;
    }

    public static IReadOnlyList<LeftProgram> LeftRunning(ShellGroup group) =>
        Programs(Available.Value && SliceFolder(group.Chat) is { } slice ? Pids(Path.Combine(slice, Scope(group))) : null, $"{RunVariable}={group.Run}");

    public static IReadOnlyList<LeftProgram> ChatPrograms(string chat) =>
        Programs(Available.Value && SliceFolder(chat) is { } slice ? Pids(slice) : null, $"{ChatVariable}={chat}");

    /// <summary>SIGTERM, then SIGKILL for those still there after five seconds.</summary>
    public static void Stop(IReadOnlyList<int> pids)
    {
        const int sigterm = 15, sigkill = 9;
        var mine = pids.Where(p => p != Environment.ProcessId && p > 1).ToList();
        foreach (var pid in mine)
            Libc.Kill(pid, sigterm);
        var until = DateTime.UtcNow.AddSeconds(5);
        while (mine.Any(Alive) && DateTime.UtcNow < until)
            Thread.Sleep(100);
        foreach (var pid in mine.Where(Alive))
            Libc.Kill(pid, sigkill);
    }

    private static bool Alive(int pid) => Describe(pid) is not null;

    /// <param name="pids">From the cgroup; null to find them by <paramref name="tag"/> in their environment.</param>
    private static List<LeftProgram> Programs(List<int>? pids, string tag)
    {
        pids ??= TaggedPids(tag + "\0");
        var left = new List<LeftProgram>();
        foreach (var pid in pids)
        {
            if (pid == Environment.ProcessId || Describe(pid) is not { } p)
                continue;
            left.Add(p);
        }
        return left;
    }

    /// <summary>
    /// The user manager's own cgroup (/user.slice/user-1000.slice/user@1000.service), asked once: a slice's
    /// cgroup is under it by the slice's name, there or not yet, so no systemctl a command or a look.
    /// </summary>
    private static readonly Lazy<string?> ManagerCgroup = new(() =>
    {
        try
        {
            using var show = Process.Start(new ProcessStartInfo("systemctl")
            {
                ArgumentList = { "--user", "show", "--property=ControlGroup", "--value", "--", "-.slice" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            if (show is null)
                return null;
            var cgroup = show.StandardOutput.ReadToEnd().Trim();
            return show.WaitForExit(5000) && cgroup.StartsWith('/') ? cgroup : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    });

    /// <summary>The folder of the chat's slice under /sys/fs/cgroup, there or not; null when the manager's cgroup isn't known.</summary>
    private static string? SliceFolder(string chat) =>
        ManagerCgroup.Value is { } root ? $"/sys/fs/cgroup{root}/sloperator.slice/sloperator-chats.slice/sloperator-chats-{chat}.slice" : null;

    /// <summary>The processes in a cgroup and the cgroups under it; empty when it isn't there (a scope ends with its last process), null when it can't be read.</summary>
    private static List<int>? Pids(string folder)
    {
        var pids = new List<int>();
        try
        {
            if (!Directory.Exists(folder))
                return pids;
            foreach (var file in Directory.EnumerateFiles(folder, "cgroup.procs", SearchOption.AllDirectories))
                foreach (var line in File.ReadLines(file))
                    if (int.TryParse(line, out var pid))
                        pids.Add(pid);
        }
        catch (DirectoryNotFoundException) { } // it ended while being read
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        return pids;
    }

    /// <summary>The user's processes with <paramref name="tag"/> (VARIABLE=value and a NUL) in their environment (a program that cleared its environment is missed).</summary>
    private static List<int> TaggedPids(string tag)
    {
        var pids = new List<int>();
        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories("/proc"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return pids; }
        foreach (var dir in dirs)
        {
            if (!int.TryParse(Path.GetFileName(dir), out var pid))
                continue;
            try
            {
                if (File.ReadAllText(Path.Combine(dir, "environ")).Contains(tag, StringComparison.Ordinal))
                    pids.Add(pid);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return pids;
    }

    /// <summary>A process's name, memory and command line from /proc; null when it has ended (or is a zombie, with nothing left of it).</summary>
    private static LeftProgram? Describe(int pid)
    {
        try
        {
            var statm = File.ReadAllText($"/proc/{pid}/statm").Split(' ');
            var resident = statm.Length > 1 && long.TryParse(statm[1], out var pages) ? pages * Environment.SystemPageSize : 0;
            var commandLine = File.ReadAllText($"/proc/{pid}/cmdline").Replace('\0', ' ').Trim();
            if (commandLine.Length == 0 && resident == 0)
                return null; // a zombie
            var name = File.ReadAllText($"/proc/{pid}/comm").Trim();
            return new LeftProgram(pid, name, resident, commandLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
