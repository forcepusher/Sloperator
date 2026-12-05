using System.Diagnostics;
using System.Runtime.InteropServices;
using Sloperator.Core.Platform;
using static Sloperator.Platform.Windows.Native;

namespace Sloperator.Platform.Windows;

/// <summary>
/// run_shell's commands on Windows, a job object a chat (Local\Sloperator-chat-&lt;chat&gt;): the command's
/// PowerShell goes into it as it starts (<see cref="Assign"/>), and so does everything it starts after,
/// Start-Process and all, so what a chat's commands left running is the job's processes. Windows has no
/// kernel that ends a program for memory and its parent with it, as systemd did on Linux (see
/// Platform.Linux/ChatScopes), so this is only for finding and stopping them. The job doesn't end its
/// processes when closed: a program the user kept running outlives Sloperator.
/// What Windows starts on a command's behalf outside it isn't in the job: a file opened in a Word that
/// was already running, a Store app, a program that breaks away from its job.
/// </summary>
internal static class ChatJobs
{
    private static readonly Dictionary<string, nint> Jobs = [];

    /// <summary>The chat's processes as each command started, so what a command left running is what is new after it (see <see cref="LeftRunning"/>).</summary>
    private static readonly Dictionary<string, HashSet<int>> Before = [];

    private static string Name(string chat) => $@"Local\Sloperator-chat-{chat}";

    /// <summary>The chat's job, made on its first command (or opened, when it is still there by its name); 0 when it can't be.</summary>
    private static nint Job(string chat, bool make)
    {
        lock (Jobs)
        {
            if (Jobs.TryGetValue(chat, out var job))
                return job;
            // Made or opened by name: a Sloperator started again finds the job its earlier run's programs are in, while they keep it.
            job = make ? CreateJobObjectW(0, Name(chat)) : OpenJobObjectW(JobQuery | JobTerminate | JobAssign, false, Name(chat));
            if (job != 0)
                Jobs[chat] = job; // kept open for the process's life; closing it ends nothing in it
            return job;
        }
    }

    public static void Assign(Process process, ShellGroup group)
    {
        var job = Job(group.Chat, make: true);
        if (job == 0)
            return;
        var before = Pids(job).ToHashSet();
        lock (Before)
            Before[group.Run] = before;
        // PowerShell takes a few hundred milliseconds to start before it runs the command: in the job before it can start anything.
        try { AssignProcessToJobObject(job, process.Handle); }
        catch (InvalidOperationException) { } // it has already ended
    }

    public static IReadOnlyList<LeftProgram> LeftRunning(ShellGroup group)
    {
        HashSet<int>? before;
        lock (Before)
        {
            Before.Remove(group.Run, out before);
        }
        if (before is null || Job(group.Chat, make: false) is not (not 0 and var job))
            return [];
        return Describe(Pids(job).Where(p => !before.Contains(p)));
    }

    public static IReadOnlyList<LeftProgram> ChatPrograms(string chat) =>
        Job(chat, make: false) is not 0 and var job ? Describe(Pids(job)) : [];

    /// <summary>WM_CLOSE to each one's windows, so it closes as it would; ended outright, with what it started, if still there after five seconds.</summary>
    public static void Stop(IReadOnlyList<int> pids)
    {
        var mine = pids.Where(p => p != Environment.ProcessId && p > 4).ToHashSet();
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (mine.Contains((int)pid) && IsWindowVisible(hwnd))
                PostMessage(hwnd, WmClose, 0, 0);
            return true;
        }, 0);
        var until = DateTime.UtcNow.AddSeconds(5);
        while (mine.Any(Alive) && DateTime.UtcNow < until)
            Thread.Sleep(100);
        foreach (var pid in mine.Where(Alive))
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                p.Kill();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }

    private static bool Alive(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    private static List<LeftProgram> Describe(IEnumerable<int> pids)
    {
        var left = new List<LeftProgram>();
        foreach (var pid in pids)
        {
            if (pid == Environment.ProcessId)
                continue;
            try
            {
                using var p = Process.GetProcessById(pid);
                // A console program's console host: it goes with the program, and listed beside each one it said nothing.
                if (p.HasExited || p.ProcessName.Equals("conhost", StringComparison.OrdinalIgnoreCase))
                    continue;
                left.Add(new LeftProgram(pid, p.ProcessName, p.WorkingSet64, ProcessCommandLine.Of(pid) ?? ""));
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        return left;
    }

    /// <summary>The ids of the processes in the job, as many as fit in a list of 4,096.</summary>
    private static int[] Pids(nint job)
    {
        const int max = 4096;
        // JOBOBJECT_BASIC_PROCESS_ID_LIST: two DWORDs, then ULONG_PTRs.
        var size = 8 + max * IntPtr.Size;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!QueryInformationJobObject(job, BasicProcessIdList, buffer, (uint)size, 0))
                return [];
            var count = Math.Min(Marshal.ReadInt32(buffer, 4), max);
            var pids = new int[count];
            for (var i = 0; i < count; i++)
                pids[i] = (int)Marshal.ReadIntPtr(buffer, 8 + i * IntPtr.Size);
            return pids;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private const int BasicProcessIdList = 3;
    private const uint JobAssign = 0x0001, JobQuery = 0x0004, JobTerminate = 0x0008;
    private const uint WmClose = 0x0010;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateJobObjectW(nint attributes, string? name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint OpenJobObjectW(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, string name);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(nint job, nint process);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(nint job, int infoClass, nint info, uint length, nint returned);
}
