using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sloperator.Core.Platform;

namespace Sloperator.App.ViewModels;

/// <summary>
/// What the chat's commands left running (see <see cref="ShellGroup"/>): a chip over the message box
/// with their count and memory, opening to a list with Stop on each, and a question when the user
/// leaves or deletes a chat that still has some.
/// </summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>Over this share of the PC's memory the chip's dot is red: a warning before the kernel ends something.</summary>
    private const double HeavyShare = 0.3;

    /// <summary>How often the list is looked at between commands: a program can end, or be closed by the user, at any time.</summary>
    private static readonly TimeSpan ProgramsEvery = TimeSpan.FromSeconds(5);

    private DispatcherTimer? _programsTimer;
    private bool _programsLooking;

    /// <summary>The chat's programs running now, biggest first.</summary>
    public ObservableCollection<RunningProgramRow> RunningPrograms { get; } = [];

    public bool HasRunningPrograms => RunningPrograms.Count > 0;

    /// <summary>"3 programs running · 9.4 GB".</summary>
    public string RunningSummary
    {
        get
        {
            var n = RunningPrograms.Count;
            return $"{n} program{(n == 1 ? "" : "s")} running · {LeftProgram.Size(RunningPrograms.Sum(p => p.Program.Memory))}";
        }
    }

    /// <summary>They take more than <see cref="HeavyShare"/> of the PC's memory.</summary>
    public bool RunningHeavy => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes is > 0 and var total
                                && RunningPrograms.Sum(p => p.Program.Memory) > total * HeavyShare;

    /// <summary>The chip is open to the list.</summary>
    [ObservableProperty]
    private bool _programsOpen;

    /// <summary>A chat left (or deleted) with programs still running: Stop them, or keep them running.</summary>
    [ObservableProperty]
    private LeftChatQuestion? _leftChatQuestion;

    /// <summary>The chat on screen as its commands' groups name it; null before its first message.</summary>
    private string? ProgramsChat => _chatId is { } id ? ShellGroup.ChatOf(_chats.PicturesOf(id)) : null;

    private void WatchPrograms()
    {
        _programsTimer = new DispatcherTimer(ProgramsEvery, DispatcherPriority.Background, (_, _) => RefreshPrograms());
        _programsTimer.Start();
    }

    private void StopWatchingPrograms() => _programsTimer?.Stop();

    /// <summary>Looks again, off the UI thread (it reads /proc), and shows what it found if the chat is still the one looked at.</summary>
    private async void RefreshPrograms()
    {
        if (_programsLooking || _closed)
            return;
        var chat = ProgramsChat;
        if (chat is null)
        {
            ShowPrograms([]);
            return;
        }
        _programsLooking = true;
        try
        {
            var found = await Task.Run(() => _platform.ChatPrograms(chat));
            if (ProgramsChat == chat)
                ShowPrograms(found);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        finally
        {
            _programsLooking = false;
        }
    }

    private void ShowPrograms(IReadOnlyList<LeftProgram> found)
    {
        var sorted = found.OrderByDescending(p => p.Memory).ToList();
        // The same programs in the same order (only their memory changed): the rows stay, so the list doesn't flicker under the pointer.
        if (sorted.Select(p => p.Pid).SequenceEqual(RunningPrograms.Select(r => r.Program.Pid)))
        {
            for (var i = 0; i < sorted.Count; i++)
                RunningPrograms[i].Program = sorted[i];
        }
        else
        {
            RunningPrograms.Clear();
            foreach (var p in sorted)
                RunningPrograms.Add(new RunningProgramRow(p, StopProgram));
        }
        if (RunningPrograms.Count == 0)
            ProgramsOpen = false;
        OnPropertyChanged(nameof(HasRunningPrograms));
        OnPropertyChanged(nameof(RunningSummary));
        OnPropertyChanged(nameof(RunningHeavy));
    }

    private async void StopProgram(RunningProgramRow row)
    {
        row.Stopping = true;
        await Task.Run(() => _platform.StopPrograms([row.Program.Pid]));
        RefreshPrograms();
    }

    [RelayCommand]
    private async Task StopAllPrograms()
    {
        foreach (var row in RunningPrograms)
            row.Stopping = true;
        var pids = RunningPrograms.Select(r => r.Program.Pid).ToList();
        await Task.Run(() => _platform.StopPrograms(pids));
        RefreshPrograms();
    }

    [RelayCommand]
    private void TogglePrograms() => ProgramsOpen = !ProgramsOpen && HasRunningPrograms;

    /// <summary>
    /// The chat <paramref name="chat"/> (titled <paramref name="title"/>) is no longer on screen: if its
    /// commands left programs running, the box asks whether to stop them. Looked at here and now, as the chat goes.
    /// </summary>
    private void AskAboutLeftPrograms(string? chat, string? title)
    {
        if (chat is null)
            return;
        IReadOnlyList<LeftProgram> left;
        try { left = _platform.ChatPrograms(chat); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return; }
        if (left.Count == 0)
            return;
        LeftChatQuestion = new LeftChatQuestion(title, left, async pids =>
        {
            LeftChatQuestion = null;
            if (pids is not null)
                await Task.Run(() => _platform.StopPrograms(pids));
        });
    }
}

/// <summary>A program of the chat's in the chip's list.</summary>
public sealed partial class RunningProgramRow(LeftProgram program, Action<RunningProgramRow> stop) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Size), nameof(CommandLine))]
    private LeftProgram _program = program;

    /// <summary>Asked to end, not gone yet.</summary>
    [ObservableProperty]
    private bool _stopping;

    public string Title => $"{Program.Name} · pid {Program.Pid}";
    public string Size => LeftProgram.Size(Program.Memory);
    public string CommandLine => Program.CommandLine;

    [RelayCommand]
    private void Stop() => stop(this);
}

/// <summary>"«Debian lab» left 3 programs running …": Stop them, or keep them running.</summary>
/// <param name="answered">The pids to stop, or null to keep them.</param>
public sealed partial class LeftChatQuestion(string? title, IReadOnlyList<LeftProgram> left, Func<IReadOnlyList<int>?, Task> answered) : ObservableObject
{
    public string Text { get; } = Say(title, left);

    /// <summary>"Stop them", or "Stop it" for one.</summary>
    public string StopText { get; } = left.Count == 1 ? "Stop it" : "Stop them";

    [RelayCommand]
    private Task StopThem() => answered(left.Select(p => p.Pid).ToList());

    [RelayCommand]
    private Task Keep() => answered(null);

    private static string Say(string? title, IReadOnlyList<LeftProgram> left)
    {
        var chat = title is { Length: > 0 } ? $"\"{title}\"" : "The chat you left";
        // "2 × qemu-system-x86, kate": the biggest kinds first.
        var kinds = left.GroupBy(p => p.Name).OrderByDescending(g => g.Sum(p => p.Memory))
            .Select(g => g.Count() > 1 ? $"{g.Count()} × {g.Key}" : g.Key).ToList();
        var n = left.Count;
        var memory = LeftProgram.Size(left.Sum(p => p.Memory));
        var them = n == 1 ? "it" : "them";
        return $"{chat} left {n} program{(n == 1 ? "" : "s")} running ({string.Join(", ", kinds.Take(4))}{(kinds.Count > 4 ? ", …" : "")}), {memory} of memory. " +
               $"Stop {them}, or keep {them} running?";
    }
}
