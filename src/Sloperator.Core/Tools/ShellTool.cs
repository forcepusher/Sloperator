using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace Sloperator.Core.Tools;

public sealed partial class ShellTool : Tool
{
    private const int MaxOutput = 30_000;

    public override string Name => "run_shell";
    public override string Description => OperatingSystem.IsWindows() ? WindowsDescription : UnixDescription;

    private const string UnixDescription =
        "Run a shell command with bash and return its output. " +
        "Use for launching apps (start a GUI program in the background with setsid, e.g. setsid -f kate notes.txt), system info, scripts. No interactive commands. " +
        "The result lists what a command left running (pid, memory): end what the task no longer needs by its pid, above all big ones such as virtual machines. " +
        "Don't use sudo: it waits for a password nobody types here; tell the user the command to run instead. " +
        "Don't install software on this PC with it (pip, npm, apt) unless the task needs it here.";

    private const string WindowsDescription =
        // Five of 45 ComfyUI test runs lost a step to "cd … && python …": the token && doesn't exist there.
        "Run a shell command and return its output (Windows PowerShell 5.1, where && and || don't exist, so chain commands with a semicolon). " +
        "Use for launching apps (e.g. Start-Process notepad), system info, scripts. No interactive commands. " +
        // Twice a reminder started as Start-Process powershell -ArgumentList '-Command','...("text")'
        // died at once: Windows PowerShell drops the quotes inside the arguments.
        "To start something that keeps running after the command (a second PowerShell), write its commands to a .ps1 file and start that with -File: " +
        "Windows PowerShell drops the quotes inside -ArgumentList. " +
        "The result lists what a command left running (pid, memory): end what the task no longer needs by its pid, above all big ones such as virtual machines. " +
        "Don't install software on this PC with it (pip, npm, winget) unless the task needs it here.";
    public override ToolRisk Risk => ToolRisk.Risky;
    public override JsonObject Parameters => Schema(
        ("command", Str("Command to run"), true),
        ("description", Str("What the command does in a few words, shown to the user over it (e.g. \"List the newest log files\")"), false),
        ("timeout_seconds", Int("Kill the command after this many seconds (default 60, max 600)"), false),
        ("working_directory", Str("Directory to run in (default: working directory)"), false));

    /// <summary>"Run: " and the command, with the model's description of it on a line over that when it gave one (the chat card's title, see ToolCallItem).</summary>
    public override string Describe(JsonObject args) =>
        GetString(args, "description") is { } d && string.Join(' ', d.Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim() is { Length: > 0 } line
            ? $"{line}\nRun: {GetString(args, "command")}"
            : $"Run: {GetString(args, "command")}";

    public override async Task<ToolResult> ExecuteAsync(JsonObject args, ToolContext ctx, CancellationToken ct)
    {
        var command = RequireString(args, "command");
        var timeout = TimeSpan.FromSeconds(Math.Clamp(GetNumber(args, "timeout_seconds") ?? 60, 1, 600));
        var cwd = GetString(args, "working_directory") is { Length: > 0 } wd ? ctx.ResolvePath(wd) : ctx.WorkingDirectory;
        if (!Directory.Exists(cwd))
            return ToolResult.Error($"Working directory not found: {cwd}");
        if (KillByName.Programs(command).FirstOrDefault(p => ctx.WindowsOpenBefore(p, ctx.RunStarted) > 0) is { } users)
            return ToolResult.Error($"Not run: ending {users} by name would also close the user's own {users} windows, open before this task, " +
                                    "with any unsaved work. Close the window you opened from the window itself, or end only the processes you started by their ids.");

        // Kept apart under the chat, so what it leaves running is found below (see ShellGroup).
        var group = Platform.ShellGroup.For(ctx.ChatDirectory);
        var psi = ctx.Platform.CreateShellStartInfo(command, group);
        psi.WorkingDirectory = cwd;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.RedirectStandardInput = true;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.StandardOutputEncoding = Encoding.UTF8;
        psi.StandardErrorEncoding = Encoding.UTF8;

        // The Terminal panel's line for it: every line it prints, also what the model gets only the head and tail of.
        var run = ctx.Commands?.Start(command, "This PC", cwd);
        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var output = new OutputCapture(MaxOutput);
        var gate = new object();
        long binary = 0;
        var stdoutClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stderrClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Append(string? line)
        {
            if (line is null || line == ClixmlMarker) return;
            // An error record, as text: without what of Sloperator's wrapper PowerShell quotes in it.
            if (DecodeClixml(line) is var decoded && !ReferenceEquals(decoded, line))
                line = PowerShellScript.Tidy(decoded);
            lock (gate)
            {
                // An image or an archive printed as text says nothing and would fill the context.
                if (Ssh.TerminalText.LooksBinary(line, afterBinary: binary > 0, needControl: binary == 0))
                {
                    binary += line.Length + 1;
                    return;
                }
                FlushBinary();
                output.Add(line);
                // An error record ends in a line break: no empty line after it in the Terminal panel.
                if (run is not null)
                    foreach (var part in line.TrimEnd('\r', '\n').Split('\n'))
                        run.Add(part.TrimEnd('\r'));
            }
        }
        void FlushBinary()
        {
            if (binary > 0)
            {
                var note = Ssh.TerminalText.BinaryNote(binary);
                output.Add(note);
                run?.Add(note);
            }
            binary = 0;
        }
        process.OutputDataReceived += (_, e) => { if (e.Data is null) stdoutClosed.TrySetResult(); else Append(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is null) stderrClosed.TrySetResult(); else Append(e.Data); };
        process.Exited += (_, _) => exited.TrySetResult();

        try
        {
            process.Start();
            ctx.Platform.ShellStarted(process, group);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            run?.End(null, "didn't start");
            throw;
        }
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        try
        {
            // Until the shell has exited, not until its output pipes close (WaitForExitAsync waits
            // for both): a program the command left running, as Start-Process -NoNewWindow does,
            // holds them open, and a command that was done waited out its timeout, was reported as
            // timed out, and then had what it started killed with it.
            await exited.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or AggregateException or System.ComponentModel.Win32Exception) { }
            if (ct.IsCancellationRequested)
            {
                run?.End(null, "stopped");
                ct.ThrowIfCancellationRequested();
            }
            run?.End(null, $"timed out after {timeout.TotalSeconds:0} s");
            return ToolResult.Error($"Timed out after {timeout.TotalSeconds:0}s.\n{Snapshot()}{LeftNote()}");
        }

        // The rest of what it printed; a program it left running keeps the pipes, so not for long.
        await Task.WhenAny(Task.WhenAll(stdoutClosed.Task, stderrClosed.Task), Task.Delay(TimeSpan.FromSeconds(2), ct)).ConfigureAwait(false);
        lock (gate)
            FlushBinary();
        run?.End(process.ExitCode);
        ct.ThrowIfCancellationRequested();
        return new ToolResult($"Exit code {process.ExitCode}\n{Snapshot()}{LeftNote()}", IsError: process.ExitCode != 0);

        // What the command left running: the model started it, so it is told, to end it once done with it.
        string LeftNote() => Platform.LeftProgram.Describe(ctx.Platform.LeftRunning(group)) is { } note ? "\n" + note : "";

        string Snapshot()
        {
            lock (gate)
            {
                FlushBinary();
                return output.ToString();
            }
        }
    }

    /// <summary>
    /// A command's output as the model gets it: the beginning and the end of a long one (errors and
    /// summaries come last; only the beginning was kept), with what was left out between them
    /// counted, and very long lines cut in the middle (a minified file or a base64 dump came back
    /// whole and filled the context). Holds no more than that, however much the command prints.
    /// </summary>
    internal sealed class OutputCapture(int max)
    {
        private const int MaxLine = 4_000;

        /// <summary>Spaces at a line's end from which they are taken for padding and left out.</summary>
        private const int PaddingSpaces = 8;
        private readonly int _headMax = max / 4, _tailMax = max - max / 4;
        private readonly StringBuilder _head = new();
        private readonly Queue<string> _tail = new();
        private long _tailChars, _leftOutLines, _leftOutChars;

        public void Add(string line)
        {
            // PowerShell pads a table's lines to the console's width: Get-ChildItem's rows ended in 60 spaces each. A
            // few at a line's end (Markdown's line break, a diff's whitespace change) are kept.
            if (line.Length - line.TrimEnd(' ').Length >= PaddingSpaces)
                line = line.TrimEnd(' ');
            if (line.Length > MaxLine)
                line = line[..(MaxLine / 2)] + $" [... {line.Length - MaxLine:N0} characters of this line left out ...] " + line[^(MaxLine / 2)..];
            if (_tail.Count == 0 && _head.Length + line.Length + 1 <= _headMax)
            {
                _head.Append(line).Append('\n');
                return;
            }
            _tail.Enqueue(line);
            _tailChars += line.Length + 1;
            while (_tailChars > _tailMax && _tail.Count > 1)
            {
                var gone = _tail.Dequeue();
                _tailChars -= gone.Length + 1;
                _leftOutLines++;
                _leftOutChars += gone.Length + 1;
            }
        }

        public override string ToString()
        {
            var sb = new StringBuilder(_head.ToString());
            if (_leftOutLines > 0)
                sb.Append($"[... {_leftOutLines:N0} lines ({_leftOutChars:N0} characters) left out ...]\n");
            foreach (var line in _tail)
                sb.Append(line).Append('\n');
            return sb.ToString();
        }
    }

    private const string ClixmlMarker = "#< CLIXML";

    /// <summary>
    /// Windows PowerShell writes its error stream as CLIXML when stderr is redirected ("#&lt; CLIXML"
    /// and then &lt;Objs&gt;&lt;S S="Error"&gt;Add-Type : Cannot add type..._x000D__x000A_&lt;/S&gt;...), which
    /// buries the message in markup. Turns such a line back into the plain text PowerShell would
    /// have shown; any other line is returned as it is.
    /// </summary>
    internal static string DecodeClixml(string line)
    {
        if (!line.StartsWith("<Objs ", StringComparison.Ordinal))
            return line;
        var text = new StringBuilder();
        foreach (System.Text.RegularExpressions.Match m in ClixmlString().Matches(line))
            text.Append(System.Net.WebUtility.HtmlDecode(ClixmlEscape().Replace(m.Groups[1].Value,
                e => ((char)Convert.ToInt32(e.Groups[1].Value, 16)).ToString())));
        return text.ToString().TrimEnd('\r', '\n').Replace("\r\n", "\n");
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"<S S=""(?:Error|Warning|Verbose|Debug|Information)"">(.*?)</S>")]
    private static partial System.Text.RegularExpressions.Regex ClixmlString();

    [System.Text.RegularExpressions.GeneratedRegex(@"_x([0-9A-Fa-f]{4})_")]
    private static partial System.Text.RegularExpressions.Regex ClixmlEscape();
}
