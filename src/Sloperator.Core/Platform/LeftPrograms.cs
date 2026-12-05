using System.Text;

namespace Sloperator.Core.Platform;

/// <summary>
/// One run_shell command of a chat: what it starts is kept together under the chat (on Linux in a
/// systemd scope of its own, in a slice of the chat's), so what it leaves running can be found
/// again, told to the model and, out of Sloperator's own unit, can't take Sloperator down with it
/// when the kernel ends it for memory.
/// </summary>
/// <param name="Chat">The chat's id: letters, digits and underscores only (a dash in a slice's name makes a slice inside a slice).</param>
/// <param name="Run">This command's id, unique for the chat.</param>
public sealed record ShellGroup(string Chat, string Run)
{
    /// <summary>A new command's group in the chat kept in <paramref name="chatDirectory"/>, or in this Sloperator's run when there is no saved chat (the CLI).</summary>
    public static ShellGroup For(string? chatDirectory) => new(ChatOf(chatDirectory), Guid.NewGuid().ToString("N")[..10]);

    /// <summary>The id of the chat kept in <paramref name="chatDirectory"/>, as its groups have it (see <see cref="For"/>).</summary>
    public static string ChatOf(string? chatDirectory)
    {
        var chat = chatDirectory is { Length: > 0 } dir ? Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)) : "";
        return Clean(chat.Length > 0 ? chat : $"process{Environment.ProcessId}");
    }

    private static string Clean(string id)
    {
        var sb = new StringBuilder(id.Length);
        foreach (var c in id)
            sb.Append(char.IsAsciiLetterOrDigit(c) ? c : '_');
        return sb.ToString();
    }
}

/// <summary>A program a command left running after its shell ended.</summary>
/// <param name="Memory">Its resident memory in bytes.</param>
public sealed record LeftProgram(int Pid, string Name, long Memory, string CommandLine)
{
    private const int MaxListed = 8;
    private const int MaxCommandLine = 160;

    /// <summary>
    /// The lines run_shell adds to a command's result about what it left running, biggest first;
    /// null when it left nothing. The model started them, so it is the one to end them.
    /// </summary>
    public static string? Describe(IReadOnlyList<LeftProgram> programs)
    {
        if (programs.Count == 0)
            return null;
        var sb = new StringBuilder();
        var total = programs.Sum(p => p.Memory);
        sb.Append($"Left running after the command ({programs.Count} process{(programs.Count == 1 ? "" : "es")}, {Size(total)} of memory):");
        foreach (var p in programs.OrderByDescending(p => p.Memory).Take(MaxListed))
        {
            var line = p.CommandLine.Length > MaxCommandLine ? p.CommandLine[..MaxCommandLine] + "…" : p.CommandLine;
            sb.Append($"\n  pid {p.Pid} {p.Name} ({Size(p.Memory)}){(line.Length > 0 ? ": " + line : "")}");
        }
        if (programs.Count > MaxListed)
            sb.Append($"\n  and {programs.Count - MaxListed} more");
        sb.Append("\nThey keep running until ended: end them by their pid (kill <pid>) once the task no longer needs them.");
        return sb.ToString();
    }

    /// <summary>"6.0 GB", "310 MB", "512 KB": with a point whatever the PC's language (a Russian Windows wrote "6,0 GB").</summary>
    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 30):0.0} GB"),
        >= 1L << 20 => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 20):0} MB"),
        _ => $"{bytes / 1024} KB",
    };
}
