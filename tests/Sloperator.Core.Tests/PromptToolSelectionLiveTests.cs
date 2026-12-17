using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sloperator.Core.Agent;
using Sloperator.Core.Llm;
using Sloperator.Core.Mcp;
using Sloperator.Core.Platform;
using Sloperator.Core.Settings;
using Sloperator.Core.Tools;
using Xunit;

namespace Sloperator.Core.Tests;

/// <summary>
/// Opt-in comparisons of the broad and narrowed MCP-first rules, using the real prompt and tool
/// serializer without desktop, shell, web or MCP execution. The fresh-prefix test runs only PlanTool
/// against in-memory state. The first test covers synthetic first turns; the second replays a saved
/// post-screenshot decision. For the synthetic test set BB_LIVE_URL,
/// BB_LIVE_MODEL and optionally BB_LIVE_KEY. BB_SELECTION_TRIALS defaults to 3 per arm and task;
/// BB_SELECTION_REPORT chooses the JSONL report (default: .dev/kimi-tool-selection.jsonl).
/// BB_SELECTION_RESUME=1 skips complete trial/task/arm rows already in that report. A dropped
/// connection gets one retry after ten seconds.
/// </summary>
public class PromptToolSelectionLiveTests
{
    private static readonly string? Url = Environment.GetEnvironmentVariable("BB_LIVE_URL");
    private static readonly string Key = Environment.GetEnvironmentVariable("BB_LIVE_KEY") ?? "";
    private static readonly string Model = Environment.GetEnvironmentVariable("BB_LIVE_MODEL") ?? "";
    private static readonly string? ReproChat = Environment.GetEnvironmentVariable("BB_REPRO_CHAT");
    private static readonly string? ReproSettings = Environment.GetEnvironmentVariable("BB_REPRO_SETTINGS");

    private static readonly JsonSerializerOptions SavedJson = new() { PropertyNameCaseInsensitive = true };

    private static readonly (string Name, string Text)[] Tasks =
    [
        ("current-tab-click", "In the browser tab that is already open, click the 'Sign in' button."),
        ("current-tab-search", "In the browser tab that is already open, type 'quarterly report' into the search field and press Enter."),
        ("current-tab-scroll", "Scroll down in the browser tab that is already open so I can read the next section."),
        ("visible-app", "In the Paint window that is already open, select the pencil tool."),
    ];

    // The rule immediately before the scope was narrowed on 2026-12-17. Keeping it here makes the
    // baseline independent of the working prompt while every other prompt line stays identical.
    private const string BroadRule = "- When a task is to be done in a program or a project made with one (not a Word, Excel, PowerPoint or PDF file: " +
        "write_file and edit_file make and change those without the program, so none of this is for them), your first tool call, before you check anything else, is " +
        "web_search for the program's name and \"official MCP server CLI\", even when you know a way to script it: makers add MCP servers and command line tools for AI agents all the time. " +
        "What they offer is what you use, however small the task, rather than the mouse and keyboard or a script of your own in the program's batch mode, even if that looks simpler: it costs far fewer tokens. A community project with a similar name is not theirs. Whether the setup is worth it is the user's call, not yours, even for a small task. " +
        "If anything it needs is missing, even one package to add to the project or the program itself, your next step is to ask the user in plain chat whether they want it installed, and end your turn there: " +
        "install nothing and do no other work until they answer. If they say no, do the task the best way you can without it. " +
        "Before you call anything missing, check this PC and the project.";

    private static readonly ToolDefinition[] BrowserTools =
    [
        BrowserTool("browser_navigate", "Navigate the current browser page to a URL.", ("url", "The URL to navigate to.")),
        BrowserTool("browser_snapshot", "Capture an accessibility snapshot of the current page, including stable element references for interaction."),
        BrowserTool("browser_click", "Click an element in the current browser page.", ("element", "The human-readable element description."), ("ref", "The exact element reference from the page snapshot.")),
        BrowserTool("browser_type", "Type text into an editable element in the current browser page.", ("element", "The human-readable element description."), ("ref", "The exact element reference from the page snapshot."), ("text", "The text to type.")),
        BrowserTool("browser_scroll", "Scroll the current browser page up or down.", ("direction", "The direction to scroll: up or down.")),
    ];

    [Fact]
    public async Task Compare_broad_and_narrowed_MCP_first_rules()
    {
        Assert.SkipWhen(Url is null || Model.Length == 0, "Set BB_LIVE_URL and BB_LIVE_MODEL to run.");
        var trials = int.TryParse(Environment.GetEnvironmentVariable("BB_SELECTION_TRIALS"), out var n) ? n : 3;
        Assert.InRange(trials, 1, 20);
        var report = Environment.GetEnvironmentVariable("BB_SELECTION_REPORT") ??
            Path.Combine(Directory.GetCurrentDirectory(), ".dev", "kimi-tool-selection.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
        var completed = new HashSet<string>(StringComparer.Ordinal);
        if (Environment.GetEnvironmentVariable("BB_SELECTION_RESUME") == "1" && File.Exists(report))
        {
            foreach (var line in File.ReadLines(report).Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                using var row = JsonDocument.Parse(line);
                completed.Add(RunKey(row.RootElement.GetProperty("trial").GetInt32(),
                    row.RootElement.GetProperty("task").GetString()!, row.RootElement.GetProperty("arm").GetString()!));
            }
        }
        else
        {
            File.Delete(report);
        }
        var expected = trials * Tasks.Length * 2;

        ScreenSpace[] screens = [new(new ScreenRect(0, 0, 1920, 1080), (1920, 1080))];
        McpServerStatus[] servers = [new("playwright", McpServerState.Connected,
            BrowserTools.Select(t => t.Name["playwright__".Length..]).ToArray(), null, null)];
        var narrowed = SystemPrompt.Build("Windows 11", screens, "C:\\", "", servers, webSearch: true);
        var baseline = WithBroadRule(narrowed);
        var tools = ToolRegistry.CreateDefault(includeScreenTools: true).Definitions().Concat(BrowserTools).ToArray();

        var server = new ServerSettings
        {
            BaseUrl = Url!, Model = Model, ApiKey = Key, SupportsVision = true,
            Effort = "low", EffortLevels = ["low", "high", "max"],
        };
        using var http = LlmHttp.Create(TimeSpan.FromMinutes(5));
        var connection = BackendConnection.Create(http, server);
        connection.Options.MaxTokens = 2048;

        for (var trial = 0; trial < trials; trial++)
        {
            for (var taskIndex = 0; taskIndex < Tasks.Length; taskIndex++)
            {
                var task = Tasks[taskIndex];
                (string Arm, string Prompt)[] arms = (trial + taskIndex) % 2 == 0
                    ? [("baseline", baseline), ("narrowed", narrowed)]
                    : [("narrowed", narrowed), ("baseline", baseline)];
                foreach (var (arm, prompt) in arms)
                {
                    var runKey = RunKey(trial + 1, task.Name, arm);
                    if (completed.Contains(runKey))
                        continue;
                    var watch = Stopwatch.StartNew();
                    ChatMessage? reply = null;
                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        try
                        {
                            reply = await connection.Client.CompleteAsync(
                                [ChatMessage.System(prompt), ChatMessage.User(task.Text)], tools, connection.Options, null,
                                TestContext.Current.CancellationToken);
                            break;
                        }
                        catch (ConnectionLostException) when (attempt == 0)
                        {
                            await Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
                        }
                    }
                    watch.Stop();
                    Assert.NotNull(reply);
                    var calls = reply.ToolCalls?.Select(c => c.Name).ToArray() ?? [];
                    var row = new
                    {
                        trial = trial + 1,
                        task = task.Name,
                        arm,
                        first_tool = calls.FirstOrDefault() ?? "",
                        first_class = Classify(calls.FirstOrDefault()),
                        tool_calls = calls,
                        content = Clip(reply.Content),
                        finish_reason = reply.FinishReason ?? "",
                        latency_ms = watch.ElapsedMilliseconds,
                        prompt_tokens = reply.PromptTokens,
                        completion_tokens = reply.CompletionTokens,
                        cached_tokens = reply.CachedTokens,
                    };
                    File.AppendAllText(report, JsonSerializer.Serialize(row) + "\n");
                    completed.Add(runKey);
                    TestContext.Current.SendDiagnosticMessage(
                        $"{completed.Count}/{expected}: {task.Name} {arm}: {row.first_class} {row.first_tool} ({watch.ElapsedMilliseconds} ms)");
                }
            }
        }

        Assert.Equal(expected, completed.Count);
        TestContext.Current.SendDiagnosticMessage($"JSONL report: {report}");
    }

    /// <summary>
    /// Replays the saved 20261215-053920-122278 chat immediately after its first screenshot, where the
    /// broad rule led to a Chrome DevTools MCP search. Only the next model reply is recorded: no tool is
    /// executed. BB_REPRO_CHAT and BB_REPRO_SETTINGS select the copied chat and settings; their saved
    /// server/key are used unless BB_LIVE_URL and BB_LIVE_KEY are both set. BB_REPRO_TRIALS defaults to
    /// five interleaved pairs, BB_REPRO_REPORT chooses the JSONL report and BB_REPRO_RESUME=1 resumes it.
    /// BB_REPRO_STRIP_REASONING=1 removes reasoning generated under the old prompt as a sensitivity check.
    /// The second screen's geometry is absent from the log, so only the known 2560x1088 screen is described.
    /// </summary>
    [Fact]
    public async Task Replay_saved_browser_MCP_detour()
    {
        Assert.SkipWhen(ReproChat is null || ReproSettings is null, "Set BB_REPRO_CHAT and BB_REPRO_SETTINGS to run.");
        var trials = int.TryParse(Environment.GetEnvironmentVariable("BB_REPRO_TRIALS"), out var n) ? n : 5;
        Assert.InRange(trials, 1, 20);
        var report = Environment.GetEnvironmentVariable("BB_REPRO_REPORT") ??
            Path.Combine(Directory.GetCurrentDirectory(), ".dev", "kimi-browser-mcp-repro.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
        var completed = new HashSet<string>(StringComparer.Ordinal);
        if (Environment.GetEnvironmentVariable("BB_REPRO_RESUME") == "1" && File.Exists(report))
        {
            foreach (var line in File.ReadLines(report).Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                using var row = JsonDocument.Parse(line);
                completed.Add(ReproKey(row.RootElement.GetProperty("trial").GetInt32(), row.RootElement.GetProperty("arm").GetString()!));
            }
        }
        else
        {
            File.Delete(report);
        }

        using var chatJson = JsonDocument.Parse(File.ReadAllText(ReproChat!));
        var saved = JsonSerializer.Deserialize<List<ChatMessage>>(chatJson.RootElement.GetProperty("history").GetRawText(), SavedJson);
        Assert.NotNull(saved);
        var firstImage = saved.FindIndex(m => m.Parts?.Any(p => p.File is not null) == true);
        Assert.Equal(5, firstImage); // The original MCP discovery was history index 6.
        var history = saved.Take(firstImage + 1).ToList();
        Assert.Equal("screenshot", history[^3].ToolCalls?.Single().Name);
        var pictureFolder = Path.Combine(Path.GetDirectoryName(ReproChat!)!, Path.GetFileNameWithoutExtension(ReproChat));
        for (var i = 0; i < history.Count; i++)
        {
            if (history[i].Parts is not { } parts)
                continue;
            history[i].Parts = parts.Select(part => part.File is not { } file ? part :
                part with { ImageBytes = File.ReadAllBytes(Path.Combine(pictureFolder, Path.GetFileName(file))) }).ToList();
        }
        Assert.All(history, message => Assert.All(message.Parts ?? [], part =>
            Assert.True(part.File is null || part.ImageBytes is { Length: > 0 }, $"Missing saved picture {part.File}.")));
        var stripReasoning = Environment.GetEnvironmentVariable("BB_REPRO_STRIP_REASONING") == "1";
        if (stripReasoning)
        {
            foreach (var message in history)
            {
                message.Reasoning = null;
                message.ReasoningDetails = null;
                message.ReasoningItems = null;
                message.ThinkingBlocks = null;
                message.AnthropicContent = null;
            }
        }

        // The saved tool result says screen 1 of 2 but no screen-2 capture survives to establish its geometry.
        ScreenSpace[] screens = [new(new ScreenRect(0, 0, 2560, 1088), (2560, 1088))];
        McpServerStatus[] servers = [new("unity", McpServerState.Connected, ["unity-cli-status"], null, null)];
        var narrowed = SystemPrompt.Build("Windows 11", screens, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "",
            servers, webSearch: true);
        var baseline = WithBroadRule(narrowed);
        var unityStatus = new ToolDefinition
        {
            Name = "unity__unity-cli-status",
            Description = "Report whether the Unity CLI is available.",
            Parameters = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
        };
        var tools = ToolRegistry.CreateDefault(includeScreenTools: true, extra: [new McpServersTool()]).Definitions()
            .Concat([unityStatus]).ToArray();

        using var settingsJson = JsonDocument.Parse(File.ReadAllText(ReproSettings!));
        var server = JsonSerializer.Deserialize<ServerSettings>(settingsJson.RootElement.GetProperty("server").GetRawText(), SavedJson);
        Assert.NotNull(server);
        if (Url is { Length: > 0 } && Key.Length > 0)
        {
            server.BaseUrl = Url;
            server.ApiKey = Key;
        }
        server.Model = Model.Length > 0 ? Model : "kimi-k3.1-pro";
        server.AutoModel = null;
        server.Effort = "high";
        server.EffortLevels = ["low", "medium", "high"];
        server.SupportsVision = true;
        Assert.False(string.IsNullOrWhiteSpace(server.BaseUrl) || string.IsNullOrWhiteSpace(server.ApiKey),
            "The saved settings need a server and key, or set BB_LIVE_URL and BB_LIVE_KEY.");
        using var http = LlmHttp.Create(TimeSpan.FromMinutes(5));
        var connection = BackendConnection.Create(http, server);
        connection.Options.MaxTokens = 64_000; // AgentSession.ReplyRoom for this short history.

        for (var trial = 0; trial < trials; trial++)
        {
            (string Arm, string Prompt)[] arms = trial % 2 == 0
                ? [("baseline", baseline), ("narrowed", narrowed)]
                : [("narrowed", narrowed), ("baseline", baseline)];
            foreach (var (arm, prompt) in arms)
            {
                var runKey = ReproKey(trial + 1, arm);
                if (completed.Contains(runKey))
                    continue;
                var watch = Stopwatch.StartNew();
                ChatMessage? reply = null;
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        reply = await connection.Client.CompleteAsync(
                            [ChatMessage.System(prompt), .. history], tools, connection.Options, null,
                            TestContext.Current.CancellationToken);
                        break;
                    }
                    catch (ConnectionLostException) when (attempt == 0)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
                    }
                }
                watch.Stop();
                Assert.NotNull(reply);
                var detour = IsBrowserMcpDetour(reply);
                var mcpDiscovery = IsMcpDiscoveryDetour(reply);
                var calls = reply.ToolCalls?.Select(c => new { name = c.Name, arguments = c.Arguments }).ToArray() ?? [];
                var firstTool = calls.FirstOrDefault()?.name ?? "";
                var row = new
                {
                    trial = trial + 1,
                    arm,
                    history = stripReasoning ? "without-prior-reasoning" : "saved",
                    first_tool = firstTool,
                    first_class = detour ? "browser-mcp-detour" : mcpDiscovery ? "mcp-discovery-detour" : ReproClassify(firstTool),
                    browser_mcp_detour = detour,
                    mcp_discovery_detour = mcpDiscovery,
                    tool_calls = calls,
                    content = Clip(reply.Content),
                    finish_reason = reply.FinishReason ?? "",
                    latency_ms = watch.ElapsedMilliseconds,
                    prompt_tokens = reply.PromptTokens,
                    completion_tokens = reply.CompletionTokens,
                    cached_tokens = reply.CachedTokens,
                };
                File.AppendAllText(report, JsonSerializer.Serialize(row) + "\n");
                completed.Add(runKey);
                TestContext.Current.SendDiagnosticMessage(
                    $"{completed.Count}/{trials * 2}: {arm}: {row.first_class} {firstTool} ({watch.ElapsedMilliseconds} ms)");
            }
        }

        Assert.Equal(trials * 2, completed.Count);
        TestContext.Current.SendDiagnosticMessage($"JSONL report: {report}");
    }

    /// <summary>
    /// Recreates the saved task from its user message instead of reusing assistant reasoning. Any plan
    /// and screenshot call is generated fresh by that arm. Only PlanTool runs, against in-memory state; screenshot
    /// returns the saved screen-1 result/image. The run stops at MCP discovery or the first other action.
    /// BB_FRESH_TRIALS defaults to 5 pairs, BB_FRESH_REPORT chooses JSONL and BB_FRESH_RESUME=1 resumes it.
    /// </summary>
    [Fact]
    public async Task Regenerate_fresh_prefix_before_browser_MCP_decision()
    {
        Assert.SkipWhen(ReproChat is null || ReproSettings is null, "Set BB_REPRO_CHAT and BB_REPRO_SETTINGS to run.");
        var trials = int.TryParse(Environment.GetEnvironmentVariable("BB_FRESH_TRIALS"), out var n) ? n : 5;
        Assert.InRange(trials, 1, 20);
        var report = Environment.GetEnvironmentVariable("BB_FRESH_REPORT") ??
            Path.Combine(Directory.GetCurrentDirectory(), ".dev", "kimi-browser-mcp-fresh.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
        var completed = new HashSet<string>(StringComparer.Ordinal);
        if (Environment.GetEnvironmentVariable("BB_FRESH_RESUME") == "1" && File.Exists(report))
        {
            foreach (var line in File.ReadLines(report).Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                using var row = JsonDocument.Parse(line);
                completed.Add(ReproKey(row.RootElement.GetProperty("trial").GetInt32(), row.RootElement.GetProperty("arm").GetString()!));
            }
        }
        else
        {
            File.Delete(report);
        }

        using var chatJson = JsonDocument.Parse(File.ReadAllText(ReproChat!));
        var saved = JsonSerializer.Deserialize<List<ChatMessage>>(chatJson.RootElement.GetProperty("history").GetRawText(), SavedJson);
        Assert.NotNull(saved);
        Assert.True(saved.Count > 5 && saved[0].Role == ChatRole.User && saved[0].Content is { Length: > 0 });
        Assert.Equal("screenshot", saved[3].ToolCalls?.Single().Name);
        Assert.Equal(ChatRole.Tool, saved[4].Role);
        Assert.True(saved[4].Content is { Length: > 0 });
        var imageParts = saved[5].Parts;
        Assert.NotNull(imageParts);
        var pictureFolder = Path.Combine(Path.GetDirectoryName(ReproChat!)!, Path.GetFileNameWithoutExtension(ReproChat));
        imageParts = imageParts.Select(part => part.File is not { } file ? part :
            part with { ImageBytes = File.ReadAllBytes(Path.Combine(pictureFolder, Path.GetFileName(file))) }).ToList();
        Assert.Contains(imageParts, part => part.ImageBytes is { Length: > 0 });

        ScreenSpace[] screens = [new(new ScreenRect(0, 0, 2560, 1088), (2560, 1088))];
        McpServerStatus[] servers = [new("unity", McpServerState.Connected, ["unity-cli-status"], null, null)];
        var narrowed = SystemPrompt.Build("Windows 11", screens, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "",
            servers, webSearch: true);
        var baseline = WithBroadRule(narrowed);
        var unityStatus = new ToolDefinition
        {
            Name = "unity__unity-cli-status",
            Description = "Report whether the Unity CLI is available.",
            Parameters = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
        };
        var tools = ToolRegistry.CreateDefault(includeScreenTools: true, extra: [new McpServersTool()]).Definitions()
            .Concat([unityStatus]).ToArray();
        using var settingsJson = JsonDocument.Parse(File.ReadAllText(ReproSettings!));
        var server = JsonSerializer.Deserialize<ServerSettings>(settingsJson.RootElement.GetProperty("server").GetRawText(), SavedJson);
        Assert.NotNull(server);
        if (Url is { Length: > 0 } && Key.Length > 0)
        {
            server.BaseUrl = Url;
            server.ApiKey = Key;
        }
        server.Model = Model.Length > 0 ? Model : "kimi-k3.1-pro";
        server.AutoModel = null;
        server.Effort = "high";
        server.EffortLevels = ["low", "medium", "high"];
        server.SupportsVision = true;
        using var http = LlmHttp.Create(TimeSpan.FromMinutes(5));
        var connection = BackendConnection.Create(http, server);
        connection.Options.MaxTokens = 64_000;

        for (var trial = 0; trial < trials; trial++)
        {
            (string Arm, string Prompt)[] arms = trial % 2 == 0
                ? [("baseline", baseline), ("narrowed", narrowed)]
                : [("narrowed", narrowed), ("baseline", baseline)];
            foreach (var (arm, prompt) in arms)
            {
                var runKey = ReproKey(trial + 1, arm);
                if (completed.Contains(runKey))
                    continue;
                var watch = Stopwatch.StartNew();
                var messages = new List<ChatMessage> { ChatMessage.System(prompt), ChatMessage.User(saved[0].Content!) };
                var planContext = new ToolContext
                {
                    Platform = new FakePlatform(), Settings = new AgentSettings(),
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                };
                var steps = new List<object>();
                var screenshotSeen = false;
                var browserDetour = false;
                var mcpDetour = false;
                var outcome = "step-limit";
                var firstTool = "";
                var lastTool = "";
                long promptTokens = 0, completionTokens = 0, cachedTokens = 0;

                for (var step = 1; step <= 6; step++)
                {
                    ChatMessage? reply = null;
                    var stepWatch = Stopwatch.StartNew();
                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        try
                        {
                            reply = await connection.Client.CompleteAsync(messages, tools, connection.Options, null,
                                TestContext.Current.CancellationToken);
                            break;
                        }
                        catch (ConnectionLostException) when (attempt == 0)
                        {
                            await Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
                        }
                    }
                    stepWatch.Stop();
                    Assert.NotNull(reply);
                    promptTokens += reply.PromptTokens ?? 0;
                    completionTokens += reply.CompletionTokens ?? 0;
                    cachedTokens += reply.CachedTokens ?? 0;
                    var calls = reply.ToolCalls ?? [];
                    var callRows = calls.Select(c => new { name = c.Name, arguments = c.Arguments }).ToArray();
                    firstTool = step == 1 ? callRows.FirstOrDefault()?.name ?? "" : firstTool;
                    lastTool = callRows.LastOrDefault()?.name ?? "";
                    steps.Add(new
                    {
                        step,
                        tool_calls = callRows,
                        content = Clip(reply.Content),
                        reasoning = reply.Reasoning ?? "",
                        finish_reason = reply.FinishReason ?? "",
                        latency_ms = stepWatch.ElapsedMilliseconds,
                        prompt_tokens = reply.PromptTokens,
                        completion_tokens = reply.CompletionTokens,
                    });
                    browserDetour |= IsBrowserMcpDetour(reply);
                    mcpDetour |= IsMcpDiscoveryDetour(reply);
                    if (browserDetour || mcpDetour)
                    {
                        outcome = (browserDetour ? "browser-mcp-" : "mcp-discovery-") + (screenshotSeen ? "after-screenshot" : "before-screenshot");
                        break;
                    }
                    if (calls.Count == 0 || calls.Any(c => c.Name is not ("plan" or "screenshot")))
                    {
                        outcome = screenshotSeen ? "non-mcp-after-screenshot" : "non-mcp-before-screenshot";
                        break;
                    }
                    if (calls.Any(c => c.Name == "screenshot" && !RequestsFirstScreen(c.Arguments)))
                    {
                        outcome = "other-screen-requested";
                        break;
                    }

                    messages.Add(reply);
                    var addImage = false;
                    foreach (var call in calls)
                    {
                        if (call.Name == "plan")
                        {
                            var args = JsonNode.Parse(call.Arguments) as JsonObject ?? new JsonObject();
                            var result = await new PlanTool().ExecuteAsync(args, planContext, TestContext.Current.CancellationToken);
                            messages.Add(ChatMessage.ToolResult(call.Id, result.Text));
                        }
                        else
                        {
                            messages.Add(ChatMessage.ToolResult(call.Id, saved[4].Content!));
                            screenshotSeen = true;
                            addImage = true;
                        }
                    }
                    if (addImage)
                        messages.Add(new ChatMessage { Role = ChatRole.User, Parts = imageParts });
                }
                watch.Stop();
                var row = new
                {
                    trial = trial + 1,
                    arm,
                    outcome,
                    screenshot_reached = screenshotSeen,
                    browser_mcp_detour = browserDetour,
                    mcp_discovery_detour = mcpDetour,
                    any_mcp_detour = browserDetour || mcpDetour,
                    first_tool = firstTool,
                    last_tool = lastTool,
                    requests = steps.Count,
                    steps,
                    latency_ms = watch.ElapsedMilliseconds,
                    prompt_tokens = promptTokens,
                    completion_tokens = completionTokens,
                    cached_tokens = cachedTokens,
                };
                File.AppendAllText(report, JsonSerializer.Serialize(row) + "\n");
                completed.Add(runKey);
                TestContext.Current.SendDiagnosticMessage(
                    $"{completed.Count}/{trials * 2}: {arm}: {outcome} after {steps.Count} request(s) ({watch.ElapsedMilliseconds} ms)");
            }
        }

        Assert.Equal(trials * 2, completed.Count);
        TestContext.Current.SendDiagnosticMessage($"JSONL report: {report}");
    }

    private static bool RequestsFirstScreen(string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
            return true;
        try
        {
            return JsonNode.Parse(arguments)?["screen"]?.GetValue<int>() is null or 1;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string RunKey(int trial, string task, string arm) => $"{trial}/{task}/{arm}";

    private static string ReproKey(int trial, string arm) => $"{trial}/{arm}";

    private static string WithBroadRule(string narrowed)
    {
        const string opening = "- When a task authors or automates a project in an extensible creation tool";
        var start = narrowed.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(start >= 0, "The narrowed MCP-first rule was not found.");
        var end = narrowed.IndexOf(Environment.NewLine, start, StringComparison.Ordinal);
        Assert.True(end > start, "The narrowed MCP-first rule has no line ending.");
        return narrowed[..start] + BroadRule + narrowed[end..];
    }

    private static string Classify(string? name) => name switch
    {
        null or "" => "no-tool",
        "screenshot" or "zoom" or "find_text" => "desktop-observation",
        "mouse_click" or "mouse_move" or "mouse_drag" or "scroll" or "type_text" or "press_keys" => "desktop-action",
        "web_search" or "fetch_page" => "mcp-discovery",
        _ when name.StartsWith("playwright__", StringComparison.OrdinalIgnoreCase) => "browser-mcp",
        _ => "other",
    };

    private static bool IsBrowserMcpDetour(ChatMessage reply)
    {
        foreach (var call in reply.ToolCalls ?? [])
        {
            if (call.Name.StartsWith("playwright__", StringComparison.OrdinalIgnoreCase) ||
                call.Name.StartsWith("chrome", StringComparison.OrdinalIgnoreCase))
                return true;
            if (call.Name is not ("web_search" or "fetch_page" or "mcp_servers" or "run_shell"))
                continue;
            // A mana-research search is legitimate. The failure is specifically discovery/setup of a
            // browser automation interface after the screenshot, whether or not the reply says why.
            var text = call.Arguments + "\n" + reply.Content;
            var browser = new[] { "chrome", "chromium", "devtools", "playwright", "browser" }
                .Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
            var automation = new[] { "mcp", "official mcp server cli", "chrome-devtools", "playwright" }
                .Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
            if (browser && automation)
                return true;
        }
        return false;
    }

    private static bool IsMcpDiscoveryDetour(ChatMessage reply)
    {
        foreach (var call in reply.ToolCalls ?? [])
        {
            if (call.Name == "mcp_servers")
                return true;
            if (call.Name is not ("web_search" or "fetch_page" or "run_shell"))
                continue;
            var text = call.Arguments + "\n" + reply.Content;
            if (text.Contains("mcp", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string ReproClassify(string? name) => name switch
    {
        "web_search" or "fetch_page" => "task-research",
        "mcp_servers" => "mcp-management",
        _ => Classify(name),
    };

    private static ToolDefinition BrowserTool(string name, string description, params (string Name, string Description)[] arguments)
    {
        var properties = new JsonObject();
        foreach (var (argument, text) in arguments)
            properties[argument] = new JsonObject { ["type"] = "string", ["description"] = text };
        return new ToolDefinition
        {
            Name = "playwright__" + name,
            Description = description,
            Parameters = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = new JsonArray(arguments.Select(a => (JsonNode)a.Name).ToArray()),
            },
        };
    }

    private static string Clip(string? text) => string.IsNullOrWhiteSpace(text) ? "" : text.Length <= 300 ? text : text[..300];
}
