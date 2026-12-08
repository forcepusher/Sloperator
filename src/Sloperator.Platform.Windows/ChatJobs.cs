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
/// Platform.Linux/ChatScopes), so this is only for finding and stopping them. Closing Sloperator's job
/// handles ends none of the processes, but Windows removes the job's name even while they are still in it.
/// A small file of process ids and start times in <paramref name="stateDirectory"/> finds them after a restart;
/// checking the start time keeps a reused pid from naming someone else's program.
/// What Windows starts on a command's behalf outside it isn't in the job: a file opened in a Word that
/// was already running, a Store app, a program that breaks away from its job.
/// </summary>
internal sealed class ChatJobs(string? stateDirectory) : IDisposable
{
    private readonly Dictionary<string, nint> Jobs = [];

    /// <summary>The chat's processes as each command started, so what a command left running is what is new after it (see <see cref="LeftRunning"/>).</summary>
    private readonly Dictionary<string, HashSet<int>> Before = [];

    private sealed record ProgramId(int Pid, long Started);
    private sealed record TrackedProgram(int Pid, long Started, LeftProgram Program);

    private static string Name(string chat) => $@"Local\Sloperator-chat-{chat}";

    /// <summary>The chat's job, made on its first command (or opened while another run still has it open); 0 when it can't be.</summary>
    private nint Job(string chat, bool make)
    {
        lock (Jobs)
        {
            if (Jobs.TryGetValue(chat, out var job))
                return job;
            job = make ? CreateJobObjectW(0, Name(chat)) : OpenJobObjectW(JobQuery | JobTerminate | JobAssign, false, Name(chat));
            if (job != 0)
                Jobs[chat] = job; // kept open for this run; closing it ends nothing in it
            return job;
        }
    }

    public void Assign(Process process, ShellGroup group)
    {
        var job = Job(group.Chat, make: true);
        if (job == 0)
            return;
        // Programs remembered from an earlier run were here before this command too.
        var before = Current(group.Chat, job).Select(p => p.Pid).ToHashSet();
        lock (Before)
            Before[group.Run] = before;
        // PowerShell takes a few hundred milliseconds to start before it runs the command: in the job before it can start anything.
        try { AssignProcessToJobObject(job, process.Handle); }
        catch (InvalidOperationException) { } // it has already ended
    }

    public IReadOnlyList<LeftProgram> LeftRunning(ShellGroup group)
    {
        HashSet<int>? before;
        lock (Before)
        {
            Before.Remove(group.Run, out before);
        }
        if (before is null || Job(group.Chat, make: false) is not (not 0 and var job))
            return [];
        return Current(group.Chat, job).Where(p => !before.Contains(p.Pid)).ToList();
    }

    public IReadOnlyList<LeftProgram> ChatPrograms(string chat) =>
        Current(chat, Job(chat, make: false) is not 0 and var job ? job : 0);

    /// <summary>Forgets a deleted chat's remembered processes; Keep running leaves the processes themselves alone.</summary>
    public void ForgetChat(string chat)
    {
        if (StateFile(chat) is not { } file)
            return;
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Stops the programs, then refreshes every saved chat so stopped pids don't outlive their list.</summary>
    public void StopAndForget(IReadOnlyList<int> pids)
    {
        Stop(pids);
        if (stateDirectory is null)
            return;
        string[] files;
        try { files = Directory.GetFiles(stateDirectory, "*.programs"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        foreach (var file in files)
            ChatPrograms(Path.GetFileNameWithoutExtension(file));
    }

    /// <summary>Lets the processes run, as ending Sloperator does, but releases this run's handles to their jobs.</summary>
    public void Dispose()
    {
        lock (Jobs)
        {
            foreach (var job in Jobs.Values)
                CloseHandle(job);
            Jobs.Clear();
        }
        lock (Before)
            Before.Clear();
    }

    /// <summary>The live job members and still-live programs remembered from earlier runs, saved for the next run.</summary>
    private IReadOnlyList<LeftProgram> Current(string chat, nint job)
    {
        IEnumerable<ProgramId> ids = job != 0 ? Pids(job).Select(pid => new ProgramId(pid, 0)) : [];
        // A job member wins over a remembered id: its start time is read afresh below either way.
        var current = Describe(ids.Concat(Remembered(chat)).GroupBy(id => id.Pid).Select(g => g.First()));
        Remember(chat, current);
        return current.Select(p => p.Program).ToList();
    }

    private string? StateFile(string chat) => stateDirectory is null ? null : Path.Combine(stateDirectory, chat + ".programs");

    private List<ProgramId> Remembered(string chat)
    {
        if (StateFile(chat) is not { } file)
            return [];
        try
        {
            var saved = new List<ProgramId>();
            foreach (var line in File.ReadLines(file))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && int.TryParse(parts[0], out var pid) && long.TryParse(parts[1], out var started) && pid > 4 && started > 0)
                    saved.Add(new ProgramId(pid, started));
            }
            return saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private void Remember(string chat, IReadOnlyList<TrackedProgram> programs)
    {
        if (StateFile(chat) is not { } file)
            return;
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (programs.Count == 0)
            {
                File.Delete(file);
                return;
            }
            Directory.CreateDirectory(stateDirectory!);
            File.WriteAllLines(temp, programs.Select(p => $"{p.Pid} {p.Started}"));
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
        }
    }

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

    private static List<TrackedProgram> Describe(IEnumerable<ProgramId> pids)
    {
        var left = new List<TrackedProgram>();
        foreach (var id in pids)
        {
            if (id.Pid == Environment.ProcessId)
                continue;
            try
            {
                using var p = Process.GetProcessById(id.Pid);
                // A console program's console host: it goes with the program, and listed beside each one it said nothing.
                if (p.HasExited || p.ProcessName.Equals("conhost", StringComparison.OrdinalIgnoreCase))
                    continue;
                var started = p.StartTime.ToUniversalTime().Ticks;
                if (id.Started != 0 && id.Started != started)
                    continue; // the pid has been reused by another program
                left.Add(new TrackedProgram(id.Pid, started, new LeftProgram(id.Pid, p.ProcessName, p.WorkingSet64, ProcessCommandLine.Of(id.Pid) ?? "")));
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
    private static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(nint job, nint process);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(nint job, int infoClass, nint info, uint length, nint returned);
}
