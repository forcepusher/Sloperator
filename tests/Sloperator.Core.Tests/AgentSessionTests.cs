using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Sloperator.Core.Agent;
using Sloperator.Core.Llm;
using Sloperator.Core.Mcp;
using Sloperator.Core.Platform;
using Sloperator.Core.Settings;
using Sloperator.Core.Tools;
using Xunit;

namespace Sloperator.Core.Tests;

public class AgentSessionTests
{
    [Fact]
    public async Task Runs_tools_until_the_model_answers()
    {
        var dir = Directory.CreateTempSubdirectory("bb-test-").FullName;
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "hello");

        var server = new ScriptedServer(
            Sse.ToolCall("call_a", "list_directory", "{}"),
            Sse.Text("There is one file: notes.txt."));
        var (session, observer) = CreateSession(server, dir, new FakePlatform());

        await session.RunAsync("What is in the folder?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(["list_directory"], observer.ToolsRun);
        Assert.Contains("notes.txt", observer.Results[0].Text);
        Assert.Equal(5, session.History.Count); // user, assistant(tool call), tool, Sloperator's note asking for a plan, assistant
        Assert.Equal(AgentSession.PlanNote, session.History[3].Content);
        Assert.Equal(2, server.Requests.Count);

        // The second request carries the tool result back to the model.
        var messages = server.Requests[1]["messages"]!.AsArray();
        Assert.Equal("system", messages[0]!["role"]!.GetValue<string>());
        Assert.Equal("tool", messages[3]!["role"]!.GetValue<string>());
        Assert.Equal("call_a", messages[3]!["tool_call_id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Bad_arguments_are_reported_to_the_model_instead_of_crashing()
    {
        var server = new ScriptedServer(
            Sse.ToolCall("c1", "read_file", "{not json"),
            Sse.Text("Sorry."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("read it", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.True(observer.Results[0].IsError);
        Assert.Contains("not valid JSON", session.History[2].Content);
    }

    [Fact]
    public async Task Screenshots_are_sent_as_user_images_and_the_history_only_grows()
    {
        var server = new ScriptedServer(
            Sse.ToolCall("s1", "screenshot", "{}"),
            Sse.ToolCall("s2", "screenshot", "{}"),
            Sse.ToolCall("s3", "screenshot", "{}"),
            Sse.ToolCall("s4", "screenshot", "{}"),
            Sse.ToolCall("s5", "screenshot", "{}"),
            Sse.ToolCall("s6", "screenshot", "{}"),
            Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("look", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(6, Images(server.Requests[^1]));
        // Every request starts with the previous one unchanged, so the server's cache always holds.
        for (var i = 1; i < server.Requests.Count; i++)
        {
            var before = server.Requests[i - 1]["messages"]!.AsArray();
            var after = server.Requests[i]["messages"]!.AsArray();
            for (var m = 0; m < before.Count; m++)
                Assert.Equal(before[m]!.ToJsonString(), after[m]!.ToJsonString());
        }
    }

    private static int Images(JsonObject request) => request["messages"]!.AsArray()
        .SelectMany(m => m!["content"] is JsonArray parts ? parts : [])
        .Count(p => p!["type"]!.GetValue<string>() == "image_url");

    [Fact]
    public async Task Risky_tools_wait_for_approval_and_denial_is_reported()
    {
        var server = new ScriptedServer(
            Sse.ToolCall("w1", "write_file", """{"path":"x.txt","content":"hi"}"""),
            Sse.Text("Okay, I won't."));
        var dir = Directory.CreateTempSubdirectory("bb-test-").FullName;
        var (session, observer) = CreateSession(server, dir, new FakePlatform());
        observer.Approve = false;

        await session.RunAsync("write", observer, CancellationToken.None);

        Assert.Equal(1, observer.ApprovalRequests);
        Assert.False(File.Exists(Path.Combine(dir, "x.txt")));
        Assert.Contains("declined", session.History[2].Content);
    }

    [Fact]
    public async Task A_stop_while_a_call_waits_for_an_OK_is_not_taken_for_a_no()
    {
        // The window answers a pending OK with no when the run stops. That went into the conversation
        // as declined, and after Continue the model asked the user what to do instead.
        var server = new ScriptedServer(Sse.ToolCall("w1", "write_file", """{"path":"x.txt","content":"hi"}"""), Sse.Text("(not asked)"));
        var dir = Directory.CreateTempSubdirectory("bb-test-").FullName;
        var (session, observer) = CreateSession(server, dir, new FakePlatform());
        using var stop = new CancellationTokenSource();
        observer.Approve = false;
        observer.WhileAsked = stop.Cancel;

        await session.RunAsync("write", observer, stop.Token);

        Assert.Equal(AgentStopReason.Cancelled, observer.StopReason);
        Assert.Single(server.Requests);
        Assert.False(File.Exists(Path.Combine(dir, "x.txt")));
        Assert.Equal("Not run: the user stopped the agent.", session.History[^2].Content);
        Assert.Equal(AgentSession.StoppedNote, session.History[^1].Content);
        Assert.DoesNotContain(session.History, m => m.Content?.Contains("declined") == true);
    }

    [Fact]
    public async Task After_a_denial_the_models_question_ends_the_turn_without_a_nudge()
    {
        // Seen live: the model asked how to go on, a nudge ("Continue with the task") read as the
        // user's go-ahead, and it asked for the declined command again.
        var server = new ScriptedServer(
            Sse.ToolCall("s1", "run_shell", """{"command":"Get-ChildItem"}"""),
            Sse.Text("You declined the listing. Could you tell me how you'd like it shown? Let me know and I'll continue."),
            Sse.ToolCall("s2", "run_shell", """{"command":"dir"}"""));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        observer.Approve = false;

        await session.RunAsync("list the folder", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(1, observer.ApprovalRequests);
        Assert.Contains("Don't do the same thing another way", session.History[2].Content);
    }

    [Fact]
    public async Task Cancelling_mid_tool_leaves_a_valid_history()
    {
        var server = new ScriptedServer(Sse.ToolCall("t1", "wait", """{"seconds":10}"""));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await session.RunAsync("wait", observer, cts.Token);

        Assert.Equal(AgentStopReason.Cancelled, observer.StopReason);
        Assert.Equal(ChatRole.Tool, session.History[^2].Role);
        Assert.Equal("t1", session.History[^2].ToolCallId);
        Assert.Equal(AgentSession.StoppedNote, session.History[^1].Content);
    }

    [Fact]
    public async Task Earlier_reasoning_is_sent_back_for_preserved_thinking()
    {
        var thought = new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["reasoning_content"] = "I should list files." } }) };
        var server = new ScriptedServer($"data: {thought.ToJsonString()}\n\n" + Sse.ToolCall("c1", "list_directory", "{}"), Sse.Text("Done."));
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(server), "http://test", null),
            new ChatRequestOptions { SendReasoning = true }, ToolRegistry.CreateDefault(true), ctx, "sys");

        await session.RunAsync("go", new RecordingObserver(), CancellationToken.None);

        var assistant = server.Requests[1]["messages"]!.AsArray().First(m => m!["role"]!.GetValue<string>() == "assistant")!;
        Assert.Equal("I should list files.", assistant["reasoning_content"]!.GetValue<string>());
    }

    [Fact]
    public async Task Context_overflow_from_the_server_resets_the_context_and_retries()
    {
        var overflow = """{"error":"The number of tokens to keep from the initial prompt is greater than the context length. Try to load the model with a larger context length"}""";
        var server = new ScriptedServer(Sse.Text("NOTE: answered four old questions."), Sse.Text("Short answer."));
        server.Failures.Enqueue((System.Net.HttpStatusCode.BadRequest, overflow));
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(server), "http://test", null),
            new ChatRequestOptions { SendReasoning = true }, ToolRegistry.CreateDefault(true), ctx, "sys");
        for (var i = 0; i < 4; i++)
        {
            session.History.Add(ChatMessage.User("old question " + i));
            session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "old answer", Reasoning = new string('r', 8000) });
        }
        var observer = new RecordingObserver();

        await session.RunAsync("new question", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(3, server.Requests.Count); // rejected, handoff note, retry
        // The conversation, not the tool list (the same in both), is what has to shrink.
        Assert.True(JsonSize(server.Requests[2]["messages"]!) < JsonSize(server.Requests[0]["messages"]!) / 4);
        Assert.Equal("Short answer.", session.History[^1].Content);

        static int JsonSize(JsonNode o) => o.ToJsonString().Length;
    }

    [Fact]
    public async Task A_wrong_assumed_context_size_is_corrected_from_the_servers_error()
    {
        var tooLong = """{"error":{"message":"This model's maximum context length is 8192 tokens. However, your messages resulted in 9100 tokens."}}""";
        var server = new ScriptedServer(Sse.Text("NOTE: nothing done yet."), Sse.Text("Short answer."));
        server.Failures.Enqueue((System.Net.HttpStatusCode.BadRequest, tooLong));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 100_000);

        await session.RunAsync("question", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(8192, session.ContextTokens);
        Assert.Contains(observer.Notices, n => n.Contains("8k tokens, not 100k"));
    }

    [Fact]
    public async Task A_conversation_that_fits_a_smaller_context_than_assumed_is_sent_again_with_less_room_and_no_reset()
    {
        // vLLM, refusing the room asked on top of the conversation, not the conversation.
        var tooLong = """{"error":{"message":"This model's maximum context length is 32768 tokens. However, you requested 66000 tokens (2000 in the messages, 64000 in the completion). Please reduce the length of the messages or completion."}}""";
        var server = new ScriptedServer(Sse.Text("Short answer."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, tooLong));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 1_000_000);

        await session.RunAsync("question", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count); // refused, sent again: no handoff note between
        Assert.Equal(32_768, session.ContextTokens);
        Assert.Equal(64_000, (int)server.Requests[0]["max_tokens"]!);
        Assert.InRange((int)server.Requests[1]["max_tokens"]!, 16_000, 30_720);
        Assert.Equal("Short answer.", session.History[^1].Content);
    }

    [Fact]
    public async Task A_too_long_error_at_the_size_assumed_lowers_the_context_below_where_it_broke()
    {
        // Kilo's gateway, measured 27 October 2026: it counts a fourth of the characters, more than
        // the model does, so it refuses before the usage Nemotron reports reaches its 1M.
        const string kilo = """{"error":{"message":"This endpoint's maximum context length is 1000000 tokens. However, you requested about 1163647 tokens (1163631 of text input, 16 in the output). Please reduce the length of either one, or use the context-compression plugin to compress your prompt automatically.","code":400,"metadata":{"provider_name":null}},"error_type":"context_length_exceeded"}""";
        var server = new ScriptedServer(Sse.Text("NOTE: answered four old questions."), Sse.Text("Short answer."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, kilo));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 1_000_000);
        for (var i = 0; i < 4; i++)
        {
            session.History.Add(ChatMessage.User("old question " + i));
            session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "old answer", PromptTokens = 700_000 + i });
        }

        await session.RunAsync("new question", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(3, server.Requests.Count); // refused, handoff note, retry
        Assert.InRange(session.ContextTokens, 500_000, 560_000); // three quarters of the 700k it broke at
        Assert.Contains(observer.Notices, n => n.Contains("refused 700k tokens"));
        Assert.Equal("Short answer.", session.History[^1].Content);
    }

    /// <summary>munito's gateway, measured 28 October 2026: 8 pictures a request, a 9th refused.</summary>
    private const string TooManyImages = """{"error":{"message":"too many image inputs","type":"invalid_request_error","param":"messages","code":null}}""";

    private static void AddScreenshotSteps(AgentSession session, int count)
    {
        session.History.Add(new ChatMessage { Role = ChatRole.User, Content = "go", FromUser = true });
        for (var i = 0; i < count; i++)
        {
            session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "", ToolCalls = [new ToolCall { Id = $"c{i}", Name = "screenshot", Arguments = "{}" }] });
            session.History.Add(ChatMessage.ToolResult($"c{i}", "ok"));
            session.History.Add(new ChatMessage { Role = ChatRole.User, Parts = [ContentPart.FromText(AgentSession.ScreenshotText), ContentPart.FromImage([(byte)i], "image/png")] });
        }
    }

    private static List<string> ImagesSent(JsonObject request) =>
        [.. request["messages"]!.AsArray().SelectMany(m => m!["content"] as JsonArray ?? [])
            .Where(p => (string?)p!["type"] == "image_url").Select(p => (string)p!["image_url"]!["url"]!)];

    [Fact]
    public async Task Too_many_pictures_for_the_server_leaves_out_all_screenshots_but_the_latest_and_remembers_the_cap()
    {
        var server = new ScriptedServer(Sse.Text("Done."), Sse.Text("Done again."), Sse.Text("Done once more."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, TooManyImages));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 1_000_000);
        AddScreenshotSteps(session, 9);
        // A picture a tool gave (a ComfyUI result) stays.
        session.History.Insert(1, new ChatMessage { Role = ChatRole.User, Parts = [ContentPart.FromText("The picture fox.png:"), ContentPart.FromImage([99], "image/png")] });

        await session.RunAsync("what now?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count); // refused, then sent again: no handoff note
        Assert.Equal(10, ImagesSent(server.Requests[0]).Count);
        Assert.Equal(9, session.MaxImages); // one under what was refused: the error names none
        Assert.Equal(["data:image/png;base64," + Convert.ToBase64String([99]), "data:image/png;base64," + Convert.ToBase64String([8])], ImagesSent(server.Requests[1]));
        Assert.Equal(8, Regex.Count(server.Requests[1].ToJsonString(), Regex.Escape(AgentSession.OldScreenshotText)));
        Assert.Contains(observer.Notices, n => n.Contains("takes 9 pictures in one request"));
        Assert.Equal("Done.", session.History[^1].Content);

        // Screenshots are kept again until the cap: the run after it sends them all, without a refusal...
        AddScreenshotSteps(session, 7);
        await session.RunAsync("and now?", observer, CancellationToken.None);
        Assert.Equal(9, ImagesSent(server.Requests[2]).Count);
        // ...and past it, leaves them out before the request.
        AddScreenshotSteps(session, 1);
        await session.RunAsync("and now?", observer, CancellationToken.None);
        Assert.Equal(4, server.Requests.Count);
        Assert.Equal(2, ImagesSent(server.Requests[3]).Count);
    }

    [Fact]
    public async Task One_screenshot_refused_as_too_many_drops_the_pictures()
    {
        var server = new ScriptedServer(Sse.Text("Done."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, TooManyImages)); // 9 sent: 8, the latest kept
        server.Failures.Enqueue((HttpStatusCode.BadRequest, TooManyImages)); // 1 sent: none
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 1_000_000);
        AddScreenshotSteps(session, 9);

        await session.RunAsync("what now?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal([9, 1, 0], server.Requests.Select(r => ImagesSent(r).Count));
        Assert.False(session.SeesImages);
    }

    /// <summary>Kilo's free Nemotron, 10 November 2026: 13 pictures answered, a 14th (64x48 too) refused so.</summary>
    private const string Screened = """{"error":{"message":"Provider returned error","code":422,"metadata":{"raw":"{\"error\": {\"message\": \"input rejected by content safety screening\"}}","provider_name":"Nvidia","is_byok":false}}}""";

    [Fact]
    public async Task Pictures_refused_by_a_safety_screening_are_a_cap_but_one_is_what_it_says()
    {
        var server = new ScriptedServer(Sse.Text("Done."));
        server.Failures.Enqueue((HttpStatusCode.UnprocessableEntity, Screened));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 1_000_000);
        AddScreenshotSteps(session, 14);

        await session.RunAsync("what now?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal([14, 1], server.Requests.Select(r => ImagesSent(r).Count));
        Assert.Equal(13, session.MaxImages);

        // The one screenshot left refused too: the screening's words, and the pictures stay.
        server.Failures.Enqueue((HttpStatusCode.UnprocessableEntity, Screened));
        await session.RunAsync("and now?", observer, CancellationToken.None);
        Assert.Equal(AgentStopReason.Error, observer.StopReason);
        Assert.Contains("input rejected by content safety screening", observer.Detail);
        Assert.True(session.SeesImages);
    }

    /// <summary>Claude through proxyapi.ru's /v1, measured 8 November 2026: 21 pictures of 4000 px, at HTTP 400.</summary>
    private const string PictureTooLarge = """{"error": {"message": "messages.0.content.1.image.source.base64.data: At least one of the image dimensions exceed max allowed size for many-image requests: 3000 pixels", "type": "invalid_request_error", "param": null, "code": null}}""";

    [Fact]
    public async Task Pictures_too_large_for_the_server_leave_out_the_screenshots_and_the_screen_is_taken_anew_at_its_size()
    {
        var server = new ScriptedServer(Sse.Text("Done."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, PictureTooLarge));
        var platform = new FakePlatform { ScreenBounds = new(0, 0, 5120, 1080) };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), platform, contextTokens: 1_000_000);
        AddScreenshotSteps(session, 21);

        await session.RunAsync("what now?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count); // refused, then sent again: no handoff note
        Assert.Equal([21, 1], server.Requests.Select(r => ImagesSent(r).Count));
        Assert.Equal(21, Regex.Count(server.Requests[1].ToJsonString(), Regex.Escape(AgentSession.OldScreenshotText)));
        // Not the 3008 that 3000 rounds to in whole patches, which would be refused too.
        Assert.Contains(server.Requests[1]["messages"]!.AsArray().SelectMany(m => m!["content"] as JsonArray ?? []), p => ((string?)p!["text"])?.Contains("Screenshot 2976x640.") == true);
        Assert.Contains(observer.Notices, n => n.Contains("over 3000 px"));
        Assert.Equal("Done.", session.History[^1].Content);
    }

    [Fact]
    public async Task A_click_after_a_refused_picture_size_lands_by_the_new_size()
    {
        // The model points on the picture it got last, 2976x640 now: its middle is the screen's.
        var server = new ScriptedServer(Sse.ToolCall("c1", "mouse_click", """{"x":1488,"y":320}"""), Sse.Text("Done."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, PictureTooLarge));
        var platform = new FakePlatform { ScreenBounds = new(0, 0, 5120, 1080) };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), platform, contextTokens: 1_000_000);
        AddScreenshotSteps(session, 21);

        await session.RunAsync("click the middle", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Contains("move 2560,540", platform.Actions);
    }

    [Fact]
    public async Task A_refused_picture_size_keeps_to_the_screen_the_model_was_looking_at()
    {
        var server = new ScriptedServer(Sse.Text("Done."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, PictureTooLarge));
        var platform = new FakePlatform { Screens = [new(0, 0, 1920, 1080), new(1920, 0, 5120, 1080)] };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), platform, contextTokens: 1_000_000);
        AddScreenshotSteps(session, 21);
        session.History.Insert(session.History.Count - 1, ChatMessage.ToolResult("c20", "Screenshot of screen 2 of 2, 5120x1088."));

        await session.RunAsync("what now?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Contains(server.Requests[1]["messages"]!.AsArray().SelectMany(m => m!["content"] as JsonArray ?? []), p => ((string?)p!["text"])?.Contains("Screenshot of screen 2 of 2, 2976x640.") == true);
        Assert.Equal((1, 2), AgentSession.ScreenShown(session.History));
    }

    [Fact]
    public async Task One_screenshot_over_the_most_any_request_takes_is_taken_anew_at_that_size()
    {
        // 8000 px holds in any request: with only one picture there is nothing else to leave out.
        var server = new ScriptedServer(Sse.Text("Done."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, """{"error":{"message":"messages.0.content.1.image.source.base64.data: At least one of the image dimensions exceed max allowed size: 8000 pixels"}}"""));
        var platform = new FakePlatform { ScreenBounds = new(0, 0, 9000, 1080) };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), platform, contextTokens: 1_000_000);
        AddScreenshotSteps(session, 1);

        await session.RunAsync("what now?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal([1, 1], server.Requests.Select(r => ImagesSent(r).Count));
    }

    [Fact]
    public async Task A_gateway_saying_a_refused_picture_size_in_its_stream_is_heard_too()
    {
        // HTTP 200, the error in the stream, as gateways pass on what fails on the way.
        const string refusal = """data: {"error":{"message":"messages.0.content.1.image.source.base64.data: At least one of the image dimensions exceed max allowed size for many-image requests: 3000 pixels","code":400}}""" + "\n\n";
        var server = new ScriptedServer(refusal, Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform { ScreenBounds = new(0, 0, 5120, 1080) }, contextTokens: 1_000_000);
        AddScreenshotSteps(session, 21);

        await session.RunAsync("what now?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal([21, 1], server.Requests.Select(r => ImagesSent(r).Count));
    }

    [Fact]
    public async Task A_gateway_wrapping_the_refusal_of_a_picture_size_is_heard_too()
    {
        // OpenRouter's shape: its own words, the provider's in metadata.raw.
        var server = new ScriptedServer(Sse.Text("Done."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, """{"error":{"message":"Provider returned error","code":400,"metadata":{"raw":"{\"type\":\"error\",\"error\":{\"type\":\"invalid_request_error\",\"message\":\"messages.0.content.1.image.source.base64.data: At least one of the image dimensions exceed max allowed size for many-image requests: 3000 pixels\"}}","provider_name":"Anthropic"}}}"""));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform { ScreenBounds = new(0, 0, 5120, 1080) }, contextTokens: 1_000_000);
        AddScreenshotSteps(session, 21);

        await session.RunAsync("what now?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal([21, 1], server.Requests.Select(r => ImagesSent(r).Count));
    }

    [Fact]
    public async Task Pictures_refused_again_with_no_screenshots_left_to_go_end_the_run()
    {
        var server = new ScriptedServer();
        server.Failures.Enqueue((HttpStatusCode.BadRequest, PictureTooLarge));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, PictureTooLarge));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform { ScreenBounds = new(0, 0, 5120, 1080) }, contextTokens: 1_000_000);
        AddScreenshotSteps(session, 21);

        await session.RunAsync("what now?", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Error, observer.StopReason);
        Assert.Equal(2, server.Requests.Count);
    }

    [Fact]
    public async Task A_request_too_large_with_screenshots_leaves_out_all_but_the_latest_without_a_reset()
    {
        // Kilo's gateway takes 20 MB: the screenshots before the latest go, and the context stays.
        var server = new ScriptedServer(Sse.Text("Short answer."));
        server.Failures.Enqueue((HttpStatusCode.RequestEntityTooLarge, "Request Entity Too Large\n\nFUNCTION_PAYLOAD_TOO_LARGE"));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 1_000_000);
        AddScreenshotSteps(session, 5);

        await session.RunAsync("new question", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal([5, 1], server.Requests.Select(r => ImagesSent(r).Count));
        Assert.Equal(1_000_000, session.ContextTokens);
        Assert.DoesNotContain(observer.Notices, n => n.Contains("Context reset"));
        Assert.Contains(observer.Notices, n => n.Contains("more than the server takes"));
    }

    /// <summary>proxyapi.ru, 3 November 2026, with 2000₽ on the account: its check before the call counts pictures by their size.</summary>
    private const string InsufficientBalance = """{"detail": "Insufficient balance to run this request."}""";

    [Fact]
    public async Task Refused_for_credit_with_screenshots_leaves_out_all_but_the_latest_and_sends_again()
    {
        var server = new ScriptedServer(Sse.Text("Short answer."));
        server.Failures.Enqueue((HttpStatusCode.PaymentRequired, InsufficientBalance));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 1_000_000);
        AddScreenshotSteps(session, 5);

        await session.RunAsync("new question", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal([5, 1], server.Requests.Select(r => ImagesSent(r).Count));
        // The reply room stays what it was: the refusal was the pictures.
        Assert.Equal((int)server.Requests[0]["max_tokens"]!, (int)server.Requests[1]["max_tokens"]!);
        Assert.Contains(observer.Notices, n => n.Contains("credit doesn't cover the request"));
        Assert.Equal("Short answer.", session.History[^1].Content);
    }

    [Fact]
    public async Task Refused_for_credit_again_with_one_screenshot_left_stops_with_the_credit_notice()
    {
        var server = new ScriptedServer(Sse.Text("Never sent."));
        server.Failures.Enqueue((HttpStatusCode.PaymentRequired, InsufficientBalance));
        server.Failures.Enqueue((HttpStatusCode.PaymentRequired, InsufficientBalance));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 1_000_000);
        AddScreenshotSteps(session, 5);

        await session.RunAsync("new question", observer, CancellationToken.None);

        Assert.Equal([5, 1], server.Requests.Select(r => ImagesSent(r).Count));
        Assert.NotEqual(AgentStopReason.Completed, observer.StopReason);
        Assert.Contains("run out of credits", observer.Detail);
    }

    [Fact]
    public async Task A_request_too_large_for_the_server_resets_the_context_and_lowers_it()
    {
        // Kilo's gateway takes 20 MB: a request carrying many screenshots is refused for its size.
        var server = new ScriptedServer(Sse.Text("NOTE: answered four old questions."), Sse.Text("Short answer."));
        server.Failures.Enqueue((HttpStatusCode.RequestEntityTooLarge, "Request Entity Too Large\n\nFUNCTION_PAYLOAD_TOO_LARGE"));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 100_000);
        for (var i = 0; i < 4; i++)
        {
            session.History.Add(ChatMessage.User("old question " + i));
            session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "old answer " + new string('a', 20_000), PromptTokens = 30_000 + i });
        }

        await session.RunAsync("new question", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(3, server.Requests.Count); // refused, handoff note, retry
        Assert.InRange(session.ContextTokens, 16_384, 99_999);
        Assert.Contains(observer.Notices, n => n.Contains("more than the server takes"));
        Assert.Equal("Short answer.", session.History[^1].Content);
    }

    [Fact]
    public async Task A_server_holding_requests_back_is_asked_again_after_the_wait_it_names()
    {
        const string limited = """{"error":{"message":"Rate limit exceeded for free models. Please try again later."}}""";
        var server = new ScriptedServer(Sse.Text("Made it.")) { RetryAfter = TimeSpan.FromSeconds(1) };
        server.Failures.Enqueue(((HttpStatusCode)429, limited));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await session.RunAsync("go", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(server.Requests[0].ToJsonString(), server.Requests[1].ToJsonString());
        Assert.True(watch.Elapsed >= TimeSpan.FromSeconds(0.9), $"waited {watch.Elapsed}");
        Assert.Single(observer.Notices, n => n.Contains("Rate limit exceeded for free models") && n.Contains("Trying again in 1 s"));
        Assert.DoesNotContain(observer.Notices, n => n.Contains("Reconnecting")); // not a dropped connection, nor counted as one
        Assert.DoesNotContain(observer.Notices, n => n.Contains("Kilo"));

        // Kilo names no wait, and its free allowance is hourly: the line says so.
        var kilo = new ScriptedServer(Sse.Text("Made it.")) { RetryAfter = TimeSpan.FromSeconds(1) };
        kilo.Failures.Enqueue(((HttpStatusCode)429, limited));
        var (onKilo, kiloObserver) = CreateSession(kilo, Path.GetTempPath(), new FakePlatform(), baseUrl: KiloGateway.Address);
        await onKilo.RunAsync("go", kiloObserver, CancellationToken.None);
        Assert.Single(kiloObserver.Notices, n => n.Contains("Kilo's free models take 200 requests an hour from each PC") && n.EndsWith("(Stop ends the wait)…"));

        // A model's daily allowance, shared by everyone, isn't back within the hour.
        var daily = new ScriptedServer(Sse.Text("Made it.")) { RetryAfter = TimeSpan.FromSeconds(1) };
        daily.Failures.Enqueue(((HttpStatusCode)429, """{"error":{"message":"Daily limit reached for thinkingmachines/inkling-small:free","code":429}}"""));
        var (dailyLimited, dailyObserver) = CreateSession(daily, Path.GetTempPath(), new FakePlatform(), baseUrl: KiloGateway.Address);
        await dailyLimited.RunAsync("go", dailyObserver, CancellationToken.None);
        Assert.Single(dailyObserver.Notices, n => n.Contains("until tomorrow: pick another free model at the top"));
    }

    [Fact]
    public async Task A_model_server_that_failed_on_a_request_is_asked_again_after_a_wait()
    {
        var server = new ScriptedServer("data: {\"error\":\"failed to process mtmd chunk\"}\n\n", Sse.Text("Made it."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await session.RunAsync("go", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count);
        Assert.True(watch.Elapsed >= TimeSpan.FromSeconds(1.9), $"waited {watch.Elapsed}");
        Assert.Equal(["The server broke off its answer: failed to process mtmd chunk Trying again in 2 s, attempt 1 of 12…"], observer.Notices);
    }

    [Fact]
    public async Task A_tool_call_the_length_limit_cut_short_is_not_run()
    {
        // Repaired by closing what was left open, it ran: write_file wrote half the file and said done.
        var dir = Directory.CreateTempSubdirectory("bb-cut-").FullName;
        var server = new ScriptedServer(
            Sse.CutToolCall("c1", "write_file", """{"path": "notes.txt", "content": "the first half of a long fi"""),
            Sse.ToolCall("c2", "write_file", """{"path": "notes.txt", "content": "a short first part"}"""),
            Sse.Text("Done."));
        var (session, observer) = CreateSession(server, dir, new FakePlatform());
        try
        {
            await session.RunAsync("write the notes", observer, TestContext.Current.CancellationToken);

            Assert.Equal(AgentStopReason.Completed, observer.StopReason);
            Assert.Equal(["write_file"], observer.ToolsRun);
            Assert.Equal("a short first part", await File.ReadAllTextAsync(Path.Combine(dir, "notes.txt"), TestContext.Current.CancellationToken));
            Assert.Contains(observer.Notices, n => n.Contains("cut a tool call short"));
            var told = server.Requests[1]["messages"]!.AsArray()[^1]!;
            Assert.Contains("cut off by the server's limit", (string?)told["content"]);
            // The cut call isn't in the conversation, which stays a valid request.
            Assert.DoesNotContain("c1", server.Requests[1].ToJsonString());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task A_repaired_call_goes_back_to_the_server_as_whole_json()
    {
        // Sent back as it came, arguments that aren't JSON can make a chat template fail every later request.
        var server = new ScriptedServer(Sse.ToolCall("c1", "list_directory", """{'path': '.'}"""), Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("look", observer, TestContext.Current.CancellationToken);

        Assert.Equal(["list_directory"], observer.ToolsRun);
        var call = server.Requests[1]["messages"]!.AsArray().Single(m => m!["tool_calls"] is not null)!["tool_calls"]![0]!;
        Assert.Equal(""".""", JsonNode.Parse(call["function"]!["arguments"]!.GetValue<string>())!["path"]!.ToJsonString().Trim('"'));
    }

    [Fact]
    public async Task A_call_with_a_key_given_twice_runs_and_goes_back_with_it_once()
    {
        // Claude wrote a file's second part under "append", then "append": true; reading it ended the run.
        var dir = Directory.CreateTempSubdirectory("bb-twice-").FullName;
        await File.WriteAllTextAsync(Path.Combine(dir, "a.txt"), "part 1\n", TestContext.Current.CancellationToken);
        var server = new ScriptedServer(
            Sse.ToolCall("c1", "write_file", """{"path": "a.txt", "append": "part 2\n", "append": true}"""),
            Sse.Text("Done."));
        var (session, observer) = CreateSession(server, dir, new FakePlatform());
        try
        {
            await session.RunAsync("write it", observer, TestContext.Current.CancellationToken);

            Assert.Equal(AgentStopReason.Completed, observer.StopReason);
            Assert.Equal("part 1\npart 2\n", await File.ReadAllTextAsync(Path.Combine(dir, "a.txt"), TestContext.Current.CancellationToken));
            var call = server.Requests[1]["messages"]!.AsArray().Single(m => m!["tool_calls"] is not null)!["tool_calls"]![0]!;
            var sent = JsonNode.Parse(call["function"]!["arguments"]!.GetValue<string>())!.AsObject();
            Assert.Equal(["path", "append", "content"], sent.Select(p => p.Key));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Without_a_wait_named_the_waits_grow_to_five_minutes()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), AgentSession.RateLimitWait(null, 1)); // a server that was only busy
        Assert.Equal(TimeSpan.FromSeconds(10), AgentSession.RateLimitWait(null, 2));
        Assert.Equal(TimeSpan.FromMinutes(5), AgentSession.RateLimitWait(null, 6));
        Assert.Equal(TimeSpan.FromMinutes(5), AgentSession.RateLimitWait(null, 40)); // an hourly allowance used up
        Assert.Equal(TimeSpan.FromSeconds(1), AgentSession.RateLimitWait(TimeSpan.Zero, 1));
        Assert.Equal(TimeSpan.FromHours(1), AgentSession.RateLimitWait(TimeSpan.FromHours(8), 1)); // asked again within the hour
        // A server that goes on saying "in a second" isn't asked once a second for as long as it says no.
        Assert.Equal(TimeSpan.FromSeconds(10), AgentSession.RateLimitWait(TimeSpan.FromSeconds(1), 2));
        Assert.Equal(TimeSpan.FromMinutes(1), AgentSession.RateLimitWait(TimeSpan.Zero, 9));
        Assert.Equal(TimeSpan.FromMinutes(30), AgentSession.RateLimitWait(TimeSpan.FromMinutes(30), 3));
    }

    [Fact]
    public async Task Fields_a_strict_server_rejects_are_dropped_once()
    {
        var server = new ScriptedServer(Sse.Text("ok"), Sse.Text("ok again"));
        server.Failures.Enqueue((System.Net.HttpStatusCode.BadRequest, """{"error":{"message":"Unrecognized request argument supplied: top_k"}}"""));
        var client = new OpenAiChatClient(new HttpClient(server), "http://refuses-top-k", null);
        var options = new ChatRequestOptions { Extra = new JsonObject { ["top_k"] = 40 } };

        await client.CompleteAsync([ChatMessage.User("hi")], [], options, null, CancellationToken.None);
        await client.CompleteAsync([ChatMessage.User("hi")], [], options, null, CancellationToken.None);

        Assert.Equal(3, server.Requests.Count);
        Assert.NotNull(server.Requests[0]["top_k"]);
        Assert.Null(server.Requests[1]["top_k"]);
        Assert.Null(server.Requests[2]["top_k"]); // remembered for later requests
    }

    [Fact]
    public async Task Only_the_field_a_server_names_is_dropped()
    {
        // proxyapi.ru, 2026-11-01: with every extra dropped, reasoning_effort went too and Claude's
        // thinking came as an empty block with a signature.
        var server = new ScriptedServer(Sse.Text("ok"), Sse.Text("ok again"), Sse.Text("next run"), Sse.Text("other model"));
        server.Failures.Enqueue((System.Net.HttpStatusCode.BadRequest, """{"error": {"message": "chat_template_kwargs: Extra inputs are not permitted", "type": "invalid_request_error", "param": null, "code": null}}"""));
        var options = new ChatRequestOptions
        {
            Model = "anthropic/claude-opus-5-5",
            SendReasoning = true,
            Extra = new JsonObject { ["chat_template_kwargs"] = new JsonObject { ["preserve_thinking"] = true } },
            Effort = "xhigh",
        };
        List<ChatMessage> history = [ChatMessage.User("hi"), new ChatMessage { Role = ChatRole.Assistant, Content = "hello", Reasoning = "greet back" }, ChatMessage.User("again")];
        var client = new OpenAiChatClient(new HttpClient(server), "http://refuses-kwargs", null);

        await client.CompleteAsync(history, [], options, null, CancellationToken.None);
        await client.CompleteAsync(history, [], options, null, CancellationToken.None);
        // The next run makes a client of its own, and isn't refused again.
        await new OpenAiChatClient(new HttpClient(server), "http://refuses-kwargs", null).CompleteAsync(history, [], options, null, CancellationToken.None);

        Assert.Equal(4, server.Requests.Count);
        Assert.NotNull(server.Requests[0]["chat_template_kwargs"]);
        foreach (var request in server.Requests.Skip(1))
        {
            Assert.Null(request["chat_template_kwargs"]);
            Assert.Equal("xhigh", (string?)request["reasoning_effort"]);
            Assert.NotNull(request["stream_options"]);
            Assert.Equal("greet back", (string?)request["messages"]![1]!["reasoning_content"]);
        }

        // Another model there is asked with it as before.
        var other = new ChatRequestOptions { Model = "qwen3.8", SendReasoning = true, Extra = options.Extra };
        await new OpenAiChatClient(new HttpClient(server), "http://refuses-kwargs", null).CompleteAsync(history, [], other, null, CancellationToken.None);
        Assert.NotNull(server.Requests[^1]["chat_template_kwargs"]);
    }

    [Fact]
    public async Task A_refusal_that_names_none_of_our_fields_drops_them_all_for_the_run()
    {
        var server = new ScriptedServer(Sse.Text("ok"), Sse.Text("ok again"), Sse.Text("next run"));
        server.Failures.Enqueue((System.Net.HttpStatusCode.BadRequest, """{"error":{"message":"Unexpected fields in the request"}}"""));
        var options = new ChatRequestOptions { Model = "m", SendReasoning = true, Extra = new JsonObject { ["top_k"] = 40 }, Effort = "high" };
        List<ChatMessage> history = [ChatMessage.User("hi"), new ChatMessage { Role = ChatRole.Assistant, Content = "hello", Reasoning = "greet back" }, ChatMessage.User("again")];
        var client = new OpenAiChatClient(new HttpClient(server), "http://refuses-unnamed", null);

        await client.CompleteAsync(history, [], options, null, CancellationToken.None);
        await client.CompleteAsync(history, [], options, null, CancellationToken.None);
        await new OpenAiChatClient(new HttpClient(server), "http://refuses-unnamed", null).CompleteAsync(history, [], options, null, CancellationToken.None);

        Assert.Equal(4, server.Requests.Count);
        foreach (var request in server.Requests.Skip(1).Take(2))
            Assert.Empty(OpenAiChatClient.OurFields(request, options));
        // A guess, so for this run only.
        Assert.Equal(["stream_options", "cache_control", "reasoning_effort", "reasoning_content", "top_k"], OpenAiChatClient.OurFields(server.Requests[3], options));
    }

    [Fact]
    public async Task A_server_that_refuses_the_cache_request_gets_the_rest_as_before()
    {
        var server = new ScriptedServer(Sse.Text("ok"));
        server.Failures.Enqueue((System.Net.HttpStatusCode.BadRequest, """{"error":{"message":"Unrecognized request argument supplied: cache_control"}}"""));
        var client = new OpenAiChatClient(new HttpClient(server), "http://refuses-cache-control", null);

        await client.CompleteAsync([ChatMessage.User("hi")], [], new ChatRequestOptions { Model = "m", Effort = "high" }, null, CancellationToken.None);

        Assert.Equal(2, server.Requests.Count);
        Assert.NotNull(server.Requests[0]["cache_control"]);
        Assert.Null(server.Requests[1]["cache_control"]);
        Assert.Equal("high", (string?)server.Requests[1]["reasoning_effort"]);
        Assert.NotNull(server.Requests[1]["stream_options"]);
    }

    [Fact]
    public async Task Thinking_blocks_whose_signature_is_refused_are_left_out()
    {
        var server = new ScriptedServer(Sse.Text("ok"));
        server.Failures.Enqueue((System.Net.HttpStatusCode.BadRequest, """{"error": {"message": "messages.1.content.0: Invalid `signature` in `thinking` block", "type": "invalid_request_error", "param": null, "code": null}}"""));
        var reply = new ChatMessage
        {
            Role = ChatRole.Assistant, Content = "hello", Reasoning = "greet back",
            ThinkingBlocks = new JsonArray(new JsonObject { ["type"] = "thinking", ["thinking"] = "greet back", ["signature"] = "b2xk" }),
        };
        var client = new OpenAiChatClient(new HttpClient(server), "http://refuses-signature", null);

        var answer = await client.CompleteAsync([ChatMessage.User("hi"), reply, ChatMessage.User("again")], [], new ChatRequestOptions { SendReasoning = true }, null, CancellationToken.None);

        Assert.Equal("ok", answer.Content);
        Assert.NotNull(server.Requests[0]["messages"]![1]!["thinking_blocks"]);
        Assert.Null(server.Requests[1]["messages"]![1]!["thinking_blocks"]);
    }

    [Fact]
    public void A_refusal_names_a_field_only_as_a_whole_word()
    {
        var request = OpenAiChatClient.BuildRequest([ChatMessage.User("hi")], [], new ChatRequestOptions { Effort = "high" });

        Assert.Equal(["reasoning_effort"], OpenAiChatClient.RefusedFields(request, new ChatRequestOptions(), "reasoning_effort: Extra inputs are not permitted"));
        Assert.Empty(OpenAiChatClient.RefusedFields(request, new ChatRequestOptions(), "reasoning is not supported for this model"));
        Assert.Empty(OpenAiChatClient.RefusedFields(request, new ChatRequestOptions(), "messages.0.reasoning_content: Extra inputs are not permitted")); // not sent
    }

    [Fact]
    public void Middle_steps_are_dropped_last_keeping_the_task_and_recent_steps()
    {
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(new ScriptedServer()), "http://test", null),
            new ChatRequestOptions(), ToolRegistry.CreateDefault(true), ctx, "sys");
        session.History.Add(ChatMessage.User("THE TASK"));
        for (var i = 0; i < 20; i++)
        {
            session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "", ToolCalls = [new ToolCall { Id = $"c{i}", Name = "wait", Arguments = "{}" }] });
            session.History.Add(ChatMessage.ToolResult($"c{i}", new string('x', 300)));
        }

        // About a third of the steps have to go, whatever the tool schemas weigh.
        session.FitContext(session.EstimateTokens() - 700);

        Assert.Equal("THE TASK", session.History[0].Content);
        Assert.StartsWith("[Earlier steps were removed", session.History[1].Content);
        Assert.Equal("c19", session.History[^1].ToolCallId);
        // Every remaining tool result still follows the call it answers.
        var callIds = session.History.Where(m => m.HasToolCalls).SelectMany(m => m.ToolCalls!).Select(c => c.Id).ToHashSet();
        Assert.All(session.History.Where(m => m.Role == ChatRole.Tool), m => Assert.Contains(m.ToolCallId!, callIds));
    }

    [Fact]
    public void Loop_detector_warns_on_repeats_and_unchanged_screens_but_not_on_watching()
    {
        var loops = new LoopDetector();
        var click = new ToolCall { Id = "c", Name = "mouse_click", Arguments = """{"x":1,"y":2}""" };
        var same = new ToolResult("clicked", [1, 2, 3]);

        Assert.Null(loops.Check(click, same));
        Assert.Null(loops.Check(click, same));
        var third = loops.Check(click, same);
        Assert.Contains("3 times", third);
        Assert.Contains("screen has not changed", loops.Check(click, same));

        // Watching the screen for a long time is fine, and so is looking closer at the same spot.
        var watcher = new LoopDetector();
        var shot = new ToolCall { Id = "s", Name = "screenshot", Arguments = "{}" };
        var zoom = new ToolCall { Id = "z", Name = "zoom", Arguments = """{"x":992,"y":440}""" };
        for (var i = 0; i < 50; i++)
        {
            Assert.Null(watcher.Check(shot, same));
            Assert.Null(watcher.Check(zoom, new ToolResult("Zoomed in", [(byte)i])));
        }
    }

    private static ToolCall ClickAt(int x, int y) => new() { Id = "c", Name = "mouse_click", Arguments = $$"""{"x":{{x}},"y":{{y}}}""" };

    [Fact]
    public void Loop_detector_takes_a_menu_opened_again_for_another_item_as_progress()
    {
        // A Unity test menu in a run (2026-11-03): the same two clicks to open it, a different item each time.
        var loops = new LoopDetector();
        foreach (var y in new[] { 122, 145, 167, 189, 211, 234 })
        {
            var i = (byte)y;
            Assert.Null(loops.Check(ClickAt(512, 32), new ToolResult("Clicked.", [i, 1])));
            Assert.Null(loops.Check(ClickAt(562, 100), new ToolResult("Clicked.", [i, 2])));
            Assert.Null(loops.Check(ClickAt(735, y), new ToolResult("Clicked.", [i, 3])));
        }
    }

    [Fact]
    public void Loop_detector_takes_the_same_click_leaving_a_new_screen_each_time_as_stepping()
    {
        // A counter's button clicked on purpose (Qwen, 2026-11-10): 1, 2, 3 on the page, no note.
        var counter = new LoopDetector();
        Assert.All(Enumerable.Range(1, 6), i => Assert.Null(counter.Check(ClickAt(863, 636), new ToolResult("Clicked.", [(byte)i]))));

        // A box ticked, unticked and ticked again goes round: told.
        var toggle = new LoopDetector();
        Assert.Null(toggle.Check(ClickAt(40, 40), new ToolResult("Clicked.", [1])));
        Assert.Null(toggle.Check(ClickAt(40, 40), new ToolResult("Clicked.", [2])));
        Assert.Contains("3 times", toggle.Check(ClickAt(40, 40), new ToolResult("Clicked.", [1])));

        // A command, which shows no screen, still counts.
        var shell = new LoopDetector();
        var run = new ToolCall { Id = "r", Name = "run_shell", Arguments = """{"command":"dir"}""" };
        Assert.Null(shell.Check(run, new ToolResult("a")));
        Assert.Null(shell.Check(run, new ToolResult("b")));
        Assert.Contains("3 times", shell.Check(run, new ToolResult("c")));
    }

    [Fact]
    public void Loop_detector_warns_on_rounds_of_steps_repeated_in_a_row_once_for_three()
    {
        var loops = new LoopDetector();
        ToolResult Moved(int i) => new("Clicked.", [(byte)i]);
        var notes = Enumerable.Range(0, 14).Select(i => loops.Check(ClickAt(i % 2 == 0 ? 10 : 20, 5), Moved(i))).ToList();

        Assert.Contains("same 2 calls 3 times in a row", notes[5]);
        Assert.Contains("same 2 calls 3 times in a row", notes[11]);
        Assert.Equal(2, notes.Count(n => n is not null));
    }

    [Fact]
    public async Task Dropped_connections_are_retried_with_the_same_request()
    {
        var server = new ScriptedServer(Sse.Text("Made it.")) { Drops = 2 };
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(server), "http://test", null),
            new ChatRequestOptions(), ToolRegistry.CreateDefault(true), ctx, "sys");
        var observer = new RecordingObserver();

        await session.RunAsync("go", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(3, server.Requests.Count);
        Assert.Equal(server.Requests[0].ToJsonString(), server.Requests[2].ToJsonString()); // identical, so the server cache resumes
        Assert.Equal(2, observer.Notices.Count(n => n.Contains("Reconnecting")));
    }

    [Fact]
    public async Task A_server_that_cannot_be_reached_is_waited_for_and_the_task_goes_on()
    {
        // Twelve quick tries were over in half a minute: an unattended task ended on a short outage
        // (the server's PC restarting, the VPN reconnecting). Waits like these go on until Stop.
        var server = new ScriptedServer(Sse.Text("Made it.")) { Unreachable = 1 };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("go", observer, TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Single(server.Requests);
        Assert.Contains(observer.Notices, n => n.StartsWith("Could not reach http://test/v1:") && n.EndsWith("Trying again in 2 s (Stop ends the wait)…"));
        Assert.DoesNotContain(observer.Notices, n => n.Contains("Reconnecting"));
    }

    [Fact]
    public async Task A_bug_that_ends_a_run_is_handed_over_whole_and_a_servers_error_is_not()
    {
        // "Object reference not set to an instance of an object." alone tells nobody where.
        var bug = new InvalidOperationException("a bug");
        var server = new ScriptedServer { Responder = _ => throw bug };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("go", observer, TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Error, observer.StopReason);
        Assert.Equal("a bug", observer.Detail);
        Assert.Same(bug, observer.Failed);
        Assert.Same(bug, observer.Error);

        var refused = new ScriptedServer();
        refused.Failures.Enqueue((HttpStatusCode.BadRequest, "no such model"));
        (session, observer) = CreateSession(refused, Path.GetTempPath(), new FakePlatform());
        await session.RunAsync("go", observer, TestContext.Current.CancellationToken);
        Assert.Equal(AgentStopReason.Error, observer.StopReason);
        Assert.Null(observer.Failed);
        // Not a bug, but the error log still wants what the server said, and from where.
        Assert.Contains("no such model", Assert.IsAssignableFrom<LlmException>(observer.Error).Message);
    }

    [Fact]
    public async Task A_gateways_model_server_failing_mid_stream_is_asked_again_with_the_prompt_a_line_lower()
    {
        // Kilo answers 200 and then says in the stream that the model server behind it failed. That
        // ended the run; and for half an hour Kilo's free Nemotron failed every request that began
        // with Sloperator's prompt, while one with a blank line in front got through in seconds.
        var server = new ScriptedServer(
            """data: {"error":{"message":"Upstream idle timeout exceeded"}}""" + "\n\n",
            Sse.Text("Made it."));
        var client = new OpenAiChatClient(new HttpClient(server), "http://stuck-gateway.test", null);
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(client, new ChatRequestOptions(), ToolRegistry.CreateDefault(true), ctx, "sys");
        var observer = new RecordingObserver();

        await session.RunAsync("go", observer, TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal("sys", server.Requests[0]["messages"]![0]!["content"]!.GetValue<string>());
        Assert.Equal("\nsys", server.Requests[1]["messages"]![0]!["content"]!.GetValue<string>());
        Assert.Contains(observer.Notices, n => n.Contains("Upstream idle timeout exceeded") && n.Contains("Reconnecting"));
        // The failure goes with its notice, for the error log: the chat keeps only the line.
        var (notice, error) = Assert.Single(observer.NoticeErrors);
        Assert.Contains("Reconnecting", notice);
        Assert.Contains("Upstream idle timeout exceeded", Assert.IsType<ConnectionLostException>(error).Message);
        // The requests after it begin the same way, so the server's cache holds again.
        await session.RunAsync("and again", observer, TestContext.Current.CancellationToken);
        Assert.Equal("\nsys", server.Requests[2]["messages"]![0]!["content"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(null, "Upstream error from Nvidia: Internal server error", true)]
    [InlineData("502", "Bad gateway", true)]
    [InlineData(null, "The model is overloaded, try again later", true)]
    [InlineData("400", "Invalid tool schema", false)]
    [InlineData(null, "Your account has no access to this model", false)]
    public void Errors_in_a_stream_are_sent_again_when_they_are_the_servers_own(string? code, string message, bool again) =>
        Assert.Equal(again, OpenAiChatClient.Transient(code, message));

    [Fact]
    public async Task Server_errors_and_busy_answers_are_sent_again_like_drops()
    {
        var server = new ScriptedServer(Sse.Text("Made it."));
        server.Failures.Enqueue((HttpStatusCode.BadGateway, "upstream connection reset"));
        server.Failures.Enqueue(((HttpStatusCode)429, """{"error":"busy"}"""));
        // LM Studio's answer to a request whose upload stalled for five minutes.
        server.Failures.Enqueue((HttpStatusCode.RequestTimeout, ""));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("go", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(4, server.Requests.Count);
        Assert.Equal(server.Requests[0].ToJsonString(), server.Requests[3].ToJsonString());
        Assert.Contains(observer.Notices, n => n.Contains("answered 502"));
        Assert.Contains(observer.Notices, n => n.Contains("answered 408"));
    }

    [Fact]
    public async Task An_upload_that_stops_getting_through_is_cut_and_sent_again()
    {
        // Over a VPN a request with screenshots stopped getting through mid-upload, and nothing
        // happened until LM Studio gave up on it five minutes later.
        var server = new ScriptedServer(Sse.Text("Made it.")) { StalledUploads = 1 };
        var client = new OpenAiChatClient(new HttpClient(server), "http://test", null) { UploadStallLimit = TimeSpan.FromMilliseconds(300) };
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(client, new ChatRequestOptions(), ToolRegistry.CreateDefault(true), ctx, "sys");
        var observer = new RecordingObserver();

        await session.RunAsync("go", observer, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Single(server.Requests); // the one that got through
        Assert.Contains(observer.Notices, n => n.Contains("stalled"));
        // The window shows how much of the request is out; the retry starts again from nothing.
        Assert.Equal(0, observer.Sending[0].Sent);
        Assert.Equal(observer.Sending[^1].Total, observer.Sending[^1].Sent);
        Assert.Contains(observer.Sending.Skip(1), s => s.Sent == 0);
    }

    [Fact]
    public async Task An_error_answer_cut_off_while_it_comes_in_is_sent_again_like_a_drop()
    {
        // Seen over a VPN: the run ended on "Error while copying content to a stream." instead of reconnecting.
        var server = new ScriptedServer(Sse.Text("Made it.")) { BrokenErrors = 1 };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("go", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(server.Requests[0].ToJsonString(), server.Requests[1].ToJsonString());
        Assert.Contains(observer.Notices, n => n.Contains("Reconnecting"));
    }

    /// <summary>The note a message sent during the run comes with, naming the request it came in on.</summary>
    private static string SentDuring(string request) =>
        $"[Sent while you were working on \"{request}\". Answer it or do what it asks, then carry on with that unless it changes or cancels it.]\n";

    [Fact]
    public async Task A_message_sent_during_a_run_reaches_the_model_before_its_next_step()
    {
        AgentSession? session = null;
        var replies = new Queue<string>([Sse.ToolCall("w1", "wait", """{"seconds":0}"""), Sse.Text("Made it say hello world."), Sse.Text("That was all.")]);
        var server = new ScriptedServer
        {
            Responder = _ =>
            {
                // The user writes while the model is busy with its first step.
                if (replies.Count == 3) session!.Steer("Actually make it say hello world");
                return replies.Dequeue();
            },
        };
        var (s, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        session = s;

        await session.RunAsync("Write hello into the file", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(SentDuring("Write hello into the file") + "Actually make it say hello world", LastText(server.Requests[1]));
        Assert.Contains(session.History, m => m.FromUser && m.Content!.EndsWith("\nActually make it say hello world"));
        Assert.Empty(session.TakeUndelivered());
        // The answer to it ends the run. As in a chat of the user's: asked then whether the request
        // was done, the model said again what it had just said, a reply nobody had asked for.
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(["reply ", "reply Made it say hello world."], observer.Events.Where(e => e.StartsWith("reply")));
    }

    [Fact]
    public async Task A_message_sent_while_the_model_writes_its_answer_keeps_the_run_going_as_the_next_request()
    {
        // As in a chat of the user's: the message came as the model wrote its final answer, and
        // marked as one on top of the task, the model was told to carry on with a finished task.
        AgentSession? session = null;
        var replies = new Queue<string>([Sse.Text("Done: the file says hello."), Sse.Text("Changed it to hello world."), Sse.Text("That was all.")]);
        var server = new ScriptedServer
        {
            Responder = _ =>
            {
                if (replies.Count == 3) session!.Steer("Make it hello world instead");
                return replies.Dequeue();
            },
        };
        var (s, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        session = s;

        await session.RunAsync("Write hello into the file", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal("Make it hello world instead", LastText(server.Requests[1]));
        Assert.Equal("Changed it to hello world.", session.History[^1].Content);
    }

    [Fact]
    public async Task A_message_the_model_goes_back_to_work_after_ends_the_run_with_its_answer()
    {
        // "The style is off" came in while a picture was being made; the model made another with
        // that in mind and finished.
        AgentSession? session = null;
        var replies = new Queue<string>([Sse.ToolCall("w1", "wait", """{"seconds":0}"""), Sse.ToolCall("w2", "wait", """{"seconds":0}"""), Sse.Text("Made it in the new style."), Sse.Text("That was all.")]);
        var server = new ScriptedServer
        {
            Responder = _ =>
            {
                if (replies.Count == 4) session!.Steer("The style is off");
                return replies.Dequeue();
            },
        };
        var (s, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        session = s;

        await session.RunAsync("Make a bunny picture", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(3, server.Requests.Count);
        Assert.Equal(SentDuring("Make a bunny picture") + "The style is off", LastText(server.Requests[1]));
        Assert.Equal("Made it in the new style.", session.History[^1].Content);
    }

    [Fact]
    public async Task A_question_sent_during_a_task_comes_with_a_note_to_carry_on_with_the_task()
    {
        // As in a run of the user's: asked mid-task why something had failed, while it was trying
        // Pony Diffusion for a picture, the model answered the question and ended the run there.
        // The note with the question names the task and says to carry on with it.
        AgentSession? session = null;
        var replies = new Queue<string>([
            Sse.ToolCall("m1", "wait", """{"seconds":0}"""),
            Sse.Text("Edge quit because another Edge held its profile."),
            Sse.Text("Made the picture with Pony Diffusion."),
        ]);
        var server = new ScriptedServer
        {
            Responder = _ =>
            {
                if (replies.Count == 3) session!.Steer("Can you analyze what caused the problem starting up Edge?");
                return replies.Dequeue();
            },
        };
        var (s, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        session = s;

        await session.RunAsync("Try using pony diffusion", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(SentDuring("Try using pony diffusion") + "Can you analyze what caused the problem starting up Edge?", LastText(server.Requests[1]));
        // Nothing of Sloperator's own goes after the answer: it ends the run.
        Assert.Equal(2, server.Requests.Count);
    }

    [Fact]
    public async Task A_run_that_only_says_continue_is_named_by_the_request_before_it()
    {
        AgentSession? session = null;
        var replies = new Queue<string>([Sse.Text("Started the poster."), Sse.ToolCall("w1", "wait", """{"seconds":0}"""), Sse.Text("Made it blue."), Sse.Text("The poster is done.")]);
        var server = new ScriptedServer
        {
            Responder = _ =>
            {
                if (replies.Count == 3) session!.Steer("Make it blue");
                return replies.Dequeue();
            },
        };
        var (s, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        session = s;

        await session.RunAsync("Make a poster for the bake sale", observer, CancellationToken.None);
        await session.RunAsync("Continue.", observer, CancellationToken.None);

        Assert.Equal(SentDuring("Make a poster for the bake sale") + "Make it blue", LastText(server.Requests[2]));
    }

    [Fact]
    public async Task A_message_ends_a_long_wait_and_one_sent_after_the_run_is_handed_back()
    {
        AgentSession? session = null;
        var server = new ScriptedServer(Sse.ToolCall("w1", "wait", """{"seconds":120}"""), Sse.Text("Okay, stopping the watch."), Sse.Text("Nothing else to do."));
        var (s, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        session = s;
        _ = Task.Delay(500, TestContext.Current.CancellationToken).ContinueWith(_ => session.Steer("You can stop watching now"), TestContext.Current.CancellationToken);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        await session.RunAsync("Watch the chat for two minutes", observer, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"the wait went on for {clock.Elapsed}");
        Assert.Contains("the user sent you a message", observer.Results[0].Text);
        Assert.Equal(SentDuring("Watch the chat for two minutes") + "You can stop watching now", LastText(server.Requests[1]));

        // Too late for this run: the app sends it on as the next one.
        session.Steer("And thanks");
        Assert.Equal(["And thanks"], session.TakeUndelivered().Select(u => u.Text));
    }

    [Fact]
    public async Task Interrupt_cuts_the_models_thinking_short_and_the_next_step_reads_the_message()
    {
        var server = new ScriptedServer(Sse.ThinkingOn("The user wants a red poster, so first I should think about shades of red"), Sse.Text("Made it green."), Sse.Text("That was all."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        var message = new UserInput("Make it green");
        _ = observer.FirstDelta.Task.ContinueWith(_ =>
        {
            session.Steer(message);
            Assert.True(session.Interrupt());
        }, TestContext.Current.CancellationToken);

        await session.RunAsync("Make a red poster", observer, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Contains(AgentSession.InterruptedNotice, observer.Notices);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(SentDuring("Make a red poster") + "Make it green", LastText(server.Requests[1]));
        // The thinking that was cut off is not part of the conversation.
        Assert.DoesNotContain(session.History, m => m.Reasoning?.Contains("shades of red") == true);
        Assert.Same(message, Assert.Single(observer.Delivered));
    }

    [Fact]
    public async Task Interrupt_stops_a_tool_call_in_progress_and_the_rest_of_the_reply_is_not_run()
    {
        var endless = new EndlessTool();
        var server = new ScriptedServer(
            Sse.ToolCalls(("e1", "endless", "{}"), ("e2", "endless", "{}")),
            Sse.Text("Stopped the build as you asked."),
            Sse.Text("That was all."));
        var settings = new AgentSettings { ScreenshotAfterActions = false, Approval = ApprovalMode.AskRisky };
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = settings, WorkingDirectory = Path.GetTempPath() };
        var client = new OpenAiChatClient(new HttpClient(server), "http://test", null);
        var session = new AgentSession(client, new ChatRequestOptions(), ToolRegistry.CreateDefault(includeScreenTools: true, [endless]), ctx, "system prompt");
        var observer = new RecordingObserver();
        _ = endless.Started.Task.ContinueWith(_ =>
        {
            session.Steer("Don't build it");
            session.Interrupt();
        }, TestContext.Current.CancellationToken);

        await session.RunAsync("Build the game", observer, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(1, endless.Runs);
        var results = session.History.Where(m => m.Role == ChatRole.Tool).Select(m => m.Content).ToList();
        Assert.Equal([AgentSession.InterruptedResult, AgentSession.NotRunResult], results);
        // The results, then the message: the conversation stays valid for the server.
        Assert.Equal(SentDuring("Build the game") + "Don't build it", LastText(server.Requests[1]));
        Assert.Contains(session.History, m => m.Content == "Stopped the build as you asked.");
    }

    [Fact]
    public async Task A_message_taken_back_before_the_next_step_never_reaches_the_model()
    {
        AgentSession? session = null;
        var taken = new UserInput("Make it blue");
        var replies = new Queue<string>([Sse.ToolCall("w1", "wait", """{"seconds":0}"""), Sse.Text("The poster is done.")]);
        var server = new ScriptedServer
        {
            Responder = _ =>
            {
                if (replies.Count == 2)
                {
                    session!.Steer(taken);
                    Assert.True(session.Unsteer(taken));
                    // Nothing waits any more: Interrupt has nothing to send.
                    Assert.False(session.Interrupt());
                }
                return replies.Dequeue();
            },
        };
        var (s, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        session = s;

        await session.RunAsync("Make a poster", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.DoesNotContain(session.History, m => m.FromUser && m.Content!.Contains("Make it blue"));
        Assert.Empty(observer.Delivered);
        // Delivered ones can't be taken back.
        var late = new UserInput("And thanks");
        session.Steer(late);
        Assert.Equal([late], session.TakeUndelivered());
        Assert.False(session.Unsteer(late));
    }

    [Fact]
    public async Task Of_two_messages_alike_the_one_taken_back_is_that_one()
    {
        AgentSession? session = null;
        var first = new UserInput("yes");
        var second = new UserInput("yes");
        var replies = new Queue<string>([Sse.ToolCall("w1", "wait", """{"seconds":0}"""), Sse.Text("Okay.")]);
        var server = new ScriptedServer
        {
            Responder = _ =>
            {
                if (replies.Count == 2)
                {
                    session!.Steer(first);
                    session.Steer(second);
                    session.Unsteer(second);
                }
                return replies.Dequeue();
            },
        };
        var (s, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        session = s;

        await session.RunAsync("Shall I go on?", observer, CancellationToken.None);

        Assert.Same(first, Assert.Single(observer.Delivered));
    }

    /// <summary>A small PNG and a text file in a new folder, as the user would drop them on the window.</summary>
    private static (string Dir, string Picture, string Text) Dropped()
    {
        var dir = Directory.CreateTempSubdirectory("bb-drop-").FullName;
        var picture = Path.Combine(dir, "cat photo.png");
        using (var bitmap = new SkiaSharp.SKBitmap(96, 64))
        {
            bitmap.Erase(SkiaSharp.SKColors.OrangeRed);
            using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(picture, data.ToArray());
        }
        var text = Path.Combine(dir, "notes.txt");
        File.WriteAllText(text, "hello");
        return (dir, picture, text);
    }

    private static List<JsonObject> Parts(JsonObject request) =>
        request["messages"]!.AsArray()[^1]!["content"] is JsonArray parts ? parts.Select(p => p!.AsObject()).ToList() : [];

    [Fact]
    public async Task Files_sent_with_a_message_reach_the_model_by_path_and_its_pictures_are_shown()
    {
        var (dir, picture, text) = Dropped();
        var server = new ScriptedServer(Sse.Text("It is an orange-red rectangle."));
        var (session, observer) = CreateSession(server, dir, new FakePlatform());

        await session.RunAsync(new UserInput("What is in these?", [picture, text, dir]), observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        var parts = Parts(server.Requests[0]);
        var list = parts[0]["text"]!.GetValue<string>();
        Assert.StartsWith("What is in these?\n\n[The user attached these files and folders:]", list);
        Assert.Contains($"- {picture} (a 96x64 picture, shown below)", list);
        Assert.Contains($"- {text} (a .txt file, 5 bytes)", list);
        Assert.Contains($"- {dir} (a folder)", list);
        // The picture comes labelled with its path, so the model knows which file it is.
        Assert.Equal(picture + ":", parts[1]["text"]!.GetValue<string>());
        Assert.Equal("image_url", parts[2]["type"]!.GetValue<string>());
        Assert.Equal(3, parts.Count);
        Assert.True(session.History[0].FromUser);
    }

    [Fact]
    public async Task A_folder_sent_alone_is_called_a_folder()
    {
        var (dir, _, _) = Dropped();
        var server = new ScriptedServer(Sse.Text("ok"));
        var (session, observer) = CreateSession(server, dir, new FakePlatform());

        await session.RunAsync(new UserInput("What is in it?", [dir]), observer, CancellationToken.None);

        Assert.Equal($"What is in it?\n\n[The user attached this folder:]\n- {dir} (a folder)", LastText(server.Requests[0]));
    }

    [Fact]
    public async Task A_model_that_cannot_see_gets_only_the_paths_of_attached_pictures()
    {
        var (dir, picture, _) = Dropped();
        var server = new ScriptedServer(Sse.Text("ok"));
        var settings = new AgentSettings { ScreenshotAfterActions = false };
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = settings, WorkingDirectory = dir, SeesImages = false };
        var client = new OpenAiChatClient(new HttpClient(server), "http://test", null);
        var session = new AgentSession(client, new ChatRequestOptions(), ToolRegistry.CreateDefault(includeScreenTools: false), ctx, "system prompt");

        await session.RunAsync(new UserInput("", [picture]), new RecordingObserver(), CancellationToken.None);

        var text = LastText(server.Requests[0]);
        Assert.StartsWith($"[The user attached this file:]\n- {picture} (picture 96x64, ", text);
        Assert.EndsWith(" bytes)", text);
        Assert.Equal(0, Images(server.Requests[0]));
    }

    [Fact]
    public async Task A_picture_sent_during_a_run_reaches_the_model_with_the_message()
    {
        var (dir, picture, _) = Dropped();
        AgentSession? session = null;
        var replies = new Queue<string>([Sse.ToolCall("w1", "wait", """{"seconds":0}"""), Sse.Text("Using that one."), Sse.Text("That was all.")]);
        var server = new ScriptedServer
        {
            Responder = _ =>
            {
                if (replies.Count == 3) session!.Steer(new UserInput("Use this picture instead", [picture]));
                return replies.Dequeue();
            },
        };
        var (s, observer) = CreateSession(server, dir, new FakePlatform());
        session = s;

        await session.RunAsync("Make a poster", observer, CancellationToken.None);

        // After the wait's screenshot comes the message, with its picture.
        var parts = Parts(server.Requests[1]);
        Assert.StartsWith(SentDuring("Make a poster") + "Use this picture instead\n\n[The user attached this file:]", parts[0]["text"]!.GetValue<string>());
        Assert.Single(parts, p => p["type"]!.GetValue<string>() == "image_url");
        Assert.Empty(session.TakeUndelivered());
    }

    [Fact]
    public void A_message_from_the_video_editor_window_tells_the_model_what_it_is_about()
    {
        var input = new UserInput("make him smile") { Via = "Video editor · Keeper · shot 2", Context = "[From the Video editor window, about shot s2.]" };
        // The user's words first, then what Sloperator tells the model with them.
        Assert.Equal("make him smile\n\n[From the Video editor window, about shot s2.]", input.ToMessage(seesImages: true).Content);
        Assert.Same(input, UserInput.Join([input])); // alone, as it is
        var joined = UserInput.Join([new UserInput("and quicker"), input]);
        Assert.Equal("and quicker\n\nmake him smile\n\n[From the Video editor window, about shot s2.]", joined.Text);
    }

    [Fact]
    public void A_messages_files_come_with_its_words_before_what_sloperator_tells_the_model()
    {
        var file = Path.Combine(Path.GetTempPath(), $"context-order-{Guid.NewGuid():N}.txt");
        File.WriteAllText(file, "hi");
        try
        {
            var input = new UserInput("fix this", [file]) { Context = "[Sloperator] Before you started, a model took a first look." };
            var text = input.ToMessage(seesImages: false).Content!;
            Assert.StartsWith("fix this\n\n[The user attached this file:]\n- " + file, text);
            Assert.EndsWith("\n\n[Sloperator] Before you started, a model took a first look.", text);
            // Files alone: the list, then the note.
            Assert.StartsWith("[The user attached this file:]", (input with { Text = "" }).ToMessage(seesImages: false).Content);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData("See those.\r\nTest both.\r\n\r\nAnalyze it.", "See those.\r\nTest both.\r\n\r\nAnalyze it.")]
    [InlineData("\r\n\r\n  indented first line\r\n\r\nnext\r\n\r\n  ", "  indented first line\r\n\r\nnext")]
    [InlineData("\n\n    code()\n", "    code()")]
    [InlineData("  plain words  ", "  plain words")]
    [InlineData(" \r\n\t\r\n ", "")]
    public void A_typed_message_loses_only_the_blank_lines_and_spaces_around_it(string typed, string sent)
    {
        Assert.Equal(sent, UserInput.Tidy(typed));
        // What the model reads with the files after it is the same text (a file that is nowhere: one that
        // is there, a folder say, would be called what it is).
        var message = new UserInput(UserInput.Tidy(typed), [Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "notes.txt")]).ToMessage(seesImages: false);
        Assert.StartsWith(sent.Length > 0 ? sent + "\n\n[The user attached this file:]" : "[The user attached this file:]", message.Content);
    }

    [Fact]
    public void A_saved_chat_keeps_the_paths_of_attached_pictures_but_not_the_pictures()
    {
        var (_, picture, _) = Dropped();
        var message = new UserInput("Brighter, please", [picture]).ToMessage(seesImages: true);
        Assert.NotNull(message.Parts);

        var saved = Chats.ChatStore.ForSaving([message]).Single();

        Assert.Null(saved.Parts);
        Assert.True(saved.FromUser);
        Assert.Contains(picture, saved.Content);
        Assert.Contains("read_file shows them again", saved.Content);
        Assert.DoesNotContain("Screenshot", saved.Content);
    }

    [Fact]
    public async Task No_request_goes_to_the_model_while_the_user_types_to_it_and_the_message_they_send_is_in_the_next()
    {
        // Under "Paused while you type" the model went on with its requests, and the message being
        // typed came a step late.
        AgentSession? session = null;
        var typing = false;
        var note = new CallbackTool("note", () =>
        {
            // The user starts typing as the call runs, and sends the message half a second later.
            Volatile.Write(ref typing, true);
            _ = Task.Delay(500, TestContext.Current.CancellationToken).ContinueWith(_ =>
            {
                session!.Steer("Make it blue");
                Volatile.Write(ref typing, false);
            }, TestContext.Current.CancellationToken);
        });
        var server = new ScriptedServer(Sse.ToolCall("n1", "note", "{}"), Sse.Text("Made it blue."));
        session = TypingSession(server, [note], () => Volatile.Read(ref typing));
        var observer = new RecordingObserver();

        await session.RunAsync("Make a poster", observer, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(SentDuring("Make a poster") + "Make it blue", LastText(server.Requests[1]));
        Assert.Empty(session.TakeUndelivered());
    }

    [Fact]
    public async Task A_tool_call_waits_while_the_user_types_to_the_agent()
    {
        System.Diagnostics.Stopwatch? typing = null;
        var second = TimeSpan.Zero;
        var server = new ScriptedServer(Sse.ToolCalls(("f1", "first", "{}"), ("s1", "second", "{}")), Sse.Text("Both done."));
        var session = TypingSession(server,
            // The user starts typing as the first call runs, for 600 ms.
            [new CallbackTool("first", () => typing = System.Diagnostics.Stopwatch.StartNew()), new CallbackTool("second", () => second = typing!.Elapsed)],
            () => typing is { } t && t.Elapsed < TimeSpan.FromMilliseconds(600));
        var observer = new RecordingObserver();

        await session.RunAsync("Do both", observer, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(["first", "second"], observer.ToolsRun);
        Assert.True(second >= TimeSpan.FromMilliseconds(600), $"the second call started {second.TotalMilliseconds} ms into the typing");
    }

    [Fact]
    public async Task Stop_ends_a_run_held_while_the_user_types()
    {
        using var stop = new CancellationTokenSource();
        var typing = false;
        var server = new ScriptedServer(Sse.ToolCall("n1", "note", "{}"), Sse.Text("Done."));
        var session = TypingSession(server, [new CallbackTool("note", () =>
        {
            typing = true;
            stop.CancelAfter(300);
        })], () => typing);
        var observer = new RecordingObserver();

        await session.RunAsync("Make a poster", observer, stop.Token).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Cancelled, observer.StopReason);
        Assert.Single(server.Requests);
    }

    /// <summary>A session with <paramref name="tools"/> alone, whose user types to it while <paramref name="typing"/> says so.</summary>
    private static AgentSession TypingSession(ScriptedServer server, Tool[] tools, Func<bool> typing)
    {
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings { ScreenshotAfterActions = false }, WorkingDirectory = Path.GetTempPath() };
        var client = new OpenAiChatClient(new HttpClient(server), "http://test", null);
        return new AgentSession(client, new ChatRequestOptions(), new ToolRegistry(tools), ctx, "sys") { UserTyping = typing };
    }

    /// <summary>A tool that does <paramref name="run"/> when called.</summary>
    private sealed class CallbackTool(string name, Action run) : Tool
    {
        public override string Name => name;
        public override string Description => "Does what the test says.";
        public override ToolRisk Risk => ToolRisk.ReadOnly;
        public override JsonObject Parameters => Schema();

        public override Task<ToolResult> ExecuteAsync(JsonObject args, ToolContext ctx, CancellationToken ct)
        {
            run();
            return Task.FromResult(new ToolResult("Done."));
        }
    }

    [Fact]
    public async Task Clicks_and_keys_wait_while_the_user_types_to_the_agent()
    {
        var typing = System.Diagnostics.Stopwatch.StartNew();
        var platform = new FakePlatform();
        var ctx = new ToolContext
        {
            Platform = platform,
            Settings = new AgentSettings { ScreenshotAfterActions = false },
            WorkingDirectory = Path.GetTempPath(),
            UserComposing = () => typing.Elapsed < TimeSpan.FromMilliseconds(700),
        };

        await new PressKeysTool().ExecuteAsync(new JsonObject { ["keys"] = "enter" }, ctx, CancellationToken.None);

        Assert.True(typing.Elapsed >= TimeSpan.FromMilliseconds(700), $"pressed after {typing.ElapsedMilliseconds} ms of typing");
        Assert.NotEmpty(platform.Actions);
    }

    [Fact]
    public async Task Typing_that_starts_during_a_series_of_presses_holds_the_rest_and_gives_the_keyboard_back()
    {
        var platform = new FakePlatform();
        platform.HostWindow = new FocusLog(platform.Actions);
        var ctx = TypingStartsAfter(platform, "keys", done: 2);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        await new PressKeysTool().ExecuteAsync(new JsonObject { ["sequence"] = new JsonArray("a", "b", "c", "d"), ["gap_ms"] = 0 }, ctx, CancellationToken.None);

        // The user clicked into Sloperator's box to type, so the rest goes back to the window it was for once they are done.
        Assert.Equal(["yield", "keys a", "keys b", "yield", "keys c", "keys d"], platform.Actions);
        Assert.True(clock.Elapsed >= TimeSpan.FromMilliseconds(500), $"over after {clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task Typing_that_starts_while_long_text_is_typed_holds_the_rest_and_gives_the_keyboard_back()
    {
        var platform = new FakePlatform();
        platform.HostWindow = new FocusLog(platform.Actions);
        var ctx = TypingStartsAfter(platform, "type", done: 1);
        string first = new('x', TypeTextTool.Chunk), second = new('y', TypeTextTool.Chunk);

        await new TypeTextTool().ExecuteAsync(new JsonObject { ["text"] = first + second + "z" }, ctx, CancellationToken.None);

        Assert.Equal(["yield", "type " + first, "yield", "type " + second, "type z"], platform.Actions);
    }

    [Fact]
    public async Task Stop_ends_long_text_between_its_pieces()
    {
        // It went on typing the rest after Stop, Enter for every line break, into whatever had the focus.
        using var stop = new CancellationTokenSource();
        var platform = new FakePlatform { OnType = _ => stop.Cancel() };
        var ctx = new ToolContext { Platform = platform, Settings = new AgentSettings { ScreenshotAfterActions = false }, WorkingDirectory = Path.GetTempPath() };
        var text = new string('x', TypeTextTool.Chunk * 3);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new TypeTextTool().ExecuteAsync(new JsonObject { ["text"] = text }, ctx, stop.Token));

        Assert.Single(platform.Actions, a => a.StartsWith("type "));
    }

    /// <summary>A context in which the user types to the agent for half a second once <paramref name="done"/> actions of a kind ("keys", "type") are done.</summary>
    private static ToolContext TypingStartsAfter(FakePlatform platform, string kind, int done)
    {
        System.Diagnostics.Stopwatch? typing = null;
        return new ToolContext
        {
            Platform = platform,
            Settings = new AgentSettings { ScreenshotAfterActions = false },
            WorkingDirectory = Path.GetTempPath(),
            UserComposing = () =>
            {
                if (typing is null && platform.Actions.Count(a => a.StartsWith(kind + " ")) == done)
                    typing = System.Diagnostics.Stopwatch.StartNew();
                return typing is { } t && t.Elapsed < TimeSpan.FromMilliseconds(500);
            },
        };
    }

    /// <summary>Sloperator's window, noting among the actions each time it hands the keyboard to the window under it.</summary>
    private sealed class FocusLog(List<string> actions) : IHostWindow
    {
        public IDisposable StepAside(params (int X, int Y)[] points) => NoHostWindow.Instance.StepAside(points);
        public void YieldFocus() => actions.Add("yield");
    }

    [Fact]
    public async Task A_tool_that_fails_in_an_unexpected_way_reports_it_and_the_run_goes_on()
    {
        var server = new ScriptedServer(Sse.ToolCall("b1", "broken", "{}"), Sse.Text("I'll try something else."));
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(server), "http://test", null),
            new ChatRequestOptions(), new ToolRegistry([new ThrowingTool()]), ctx, "sys");
        var observer = new RecordingObserver();

        await session.RunAsync("go", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.True(observer.Results[0].IsError);
        Assert.Contains("the format was odd", observer.Results[0].Text);
    }

    private sealed class ThrowingTool : Tool
    {
        public override string Name => "broken";
        public override string Description => "Always throws.";
        public override ToolRisk Risk => ToolRisk.ReadOnly;
        public override JsonObject Parameters => Schema();
        public override Task<ToolResult> ExecuteAsync(JsonObject args, ToolContext ctx, CancellationToken ct) => throw new FormatException("the format was odd");
    }

    [Fact]
    public async Task A_model_that_cant_see_gets_no_picture_from_a_tool()
    {
        // An MCP tool's picture reached a text-only model's server, which refused that request and
        // every one after it, the picture being in the conversation.
        var server = new ScriptedServer(Sse.ToolCall("p1", "render", "{}"), Sse.Text("Rendered."));
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath(), SeesImages = false };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(server), "http://test", null),
            new ChatRequestOptions(), new ToolRegistry([new PictureTool()]), ctx, "sys");
        var observer = new RecordingObserver();

        await session.RunAsync("render it", observer, TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(0, Images(server.Requests[1]));
        Assert.Contains("left out: the model in use can't see images", server.Requests[1]["messages"]!.AsArray()[^1]!["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_server_that_refuses_pictures_gets_them_in_words_and_the_run_goes_on()
    {
        // A model nothing said can't see got screen tools, and from its first screenshot on every
        // request failed: the screenshot stays in the conversation.
        const string refusal = """data: {"error":{"message":"image input is not supported - hint: if this is unexpected, you may need to provide the mmproj","code":400}}""" + "\n\n";
        var replies = new Queue<string>([Sse.ToolCall("s1", "screenshot", "{}"), Sse.ToolCall("s2", "screenshot", "{}"),
            Sse.ToolCall("m1", "mouse_click", """{"x": 100, "y": 50}"""), Sse.Text("I can't see the screen, but the file is saved.")]);
        var server = new ScriptedServer { Responder = req => Images(req) > 0 ? refusal : replies.Dequeue() };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("check the screen", observer, TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.False(session.SeesImages);
        Assert.Contains(observer.Notices, n => n.Contains("doesn't take pictures") && n.Contains("mmproj"));
        // Asked once with the picture, then without it, and the second screenshot never had one;
        // nor did the click send one to be aimed (a look of its own, without tools).
        Assert.Equal(5, server.Requests.Count);
        Assert.Equal([0, 1, 0, 0, 0], server.Requests.Select(Images));
        Assert.All(server.Requests, r => Assert.NotNull(r["tools"]));
        Assert.Contains("A picture, left out", server.Requests[2].ToJsonString());
        Assert.Contains("left out: the model in use can't see images", server.Requests[3]["messages"]!.AsArray()[^1]!["content"]!.GetValue<string>());
    }

    private sealed class PictureTool : Tool
    {
        public override string Name => "render";
        public override string Description => "Gives a picture back, as some MCP tools do.";
        public override ToolRisk Risk => ToolRisk.ReadOnly;
        public override JsonObject Parameters => Schema();
        public override Task<ToolResult> ExecuteAsync(JsonObject args, ToolContext ctx, CancellationToken ct) =>
            Task.FromResult(new ToolResult("Rendered the scene.", McpTestServer.TestTools.Png, "image/png", ImageCaption: "The picture the tool gave back:"));
    }

    [Fact]
    public async Task A_reply_cut_by_the_servers_length_cap_is_continued_not_reset()
    {
        // 6k of a 100k context: the server stopped at its reply-length limit, not at the context's end.
        var capped = "data: " + new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["reasoning_content"] = "Long thoughts" }, ["finish_reason"] = "length" }) }.ToJsonString() +
                     "\n\ndata: " + new JsonObject { ["choices"] = new JsonArray(), ["usage"] = new JsonObject { ["prompt_tokens"] = 2_000, ["completion_tokens"] = 4_096 } }.ToJsonString() + "\n\ndata: [DONE]\n\n";
        var server = new ScriptedServer(capped, Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 100_000);

        await session.RunAsync("think hard", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count); // no handoff request in between
        Assert.Contains(observer.Notices, n => n.Contains("length limit"));
        Assert.Contains(session.History, m => m.Reasoning == "Long thoughts"); // kept, and the model asked to go on
        Assert.Equal(AgentSession.CutOffNote, LastText(server.Requests[1]));
    }

    [Theory]
    [InlineData(100_000, 64_000, 64_000)] // as much as Claude's API is asked for
    [InlineData(32_000, 16_000, 26_000)]  // what the context has left
    public async Task Every_request_asks_for_room_and_a_cut_under_it_is_gone_on_from(int context, int least, int most)
    {
        // Asked for none, LiteLLM gives Claude 4k of its own; this server stops at 4k whatever is asked.
        var capped = "data: " + new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["reasoning_content"] = "Long thoughts" }, ["finish_reason"] = "length" }) }.ToJsonString() +
                     "\n\ndata: " + new JsonObject { ["choices"] = new JsonArray(), ["usage"] = new JsonObject { ["prompt_tokens"] = 2_000, ["completion_tokens"] = 4_096 } }.ToJsonString() + "\n\ndata: [DONE]\n\n";
        var server = new ScriptedServer(capped, Sse.ToolCall("c1", "list_directory", """{"path": "."}"""), Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: context);

        await session.RunAsync("think hard", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        foreach (var request in server.Requests)
            Assert.InRange((int)request["max_tokens"]!, least, most);
        Assert.Single(observer.Notices, n => n.Contains("stopped the reply at its length limit"));
        // The cut reply said nothing and called nothing: no empty turn goes, which LiteLLM filled
        // with "[System: Empty message content sanitised to satisfy protocol]" for Claude to copy.
        Assert.DoesNotContain(server.Requests[1]["messages"]!.AsArray(), m => (string?)m!["role"] == "assistant");
    }

    [Fact]
    public async Task Ending_right_after_a_click_that_changed_nothing_is_asked_to_check_once()
    {
        // The fake screen doesn't change when clicked, so the click's result says it probably missed.
        var server = new ScriptedServer(Sse.ToolCall("c1", "mouse_click", """{"x":100,"y":100}"""),
            Sse.Text("Clicked it, the cursor is on it."), Sse.Text("It was already selected."), Sse.Text("(not asked)"));
        var settings = new AgentSettings { ScreenshotAfterActions = true, Approval = ApprovalMode.AskRisky };
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = settings, WorkingDirectory = Path.GetTempPath() };
        var client = new OpenAiChatClient(new HttpClient(server), "http://test", null);
        var session = new AgentSession(client, new ChatRequestOptions(), ToolRegistry.CreateDefault(includeScreenTools: true), ctx, "system prompt");
        var observer = new RecordingObserver();

        await session.RunAsync("click OK", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(3, server.Requests.Count); // asked once; the second end stands
        Assert.Equal(AgentSession.MissedEndNote, LastText(server.Requests[2]));
        Assert.Contains(observer.Notices, n => n.Contains("changed nothing"));
    }

    [Fact]
    public async Task Ending_after_text_that_showed_nowhere_is_asked_to_check_once()
    {
        // The run of 2026-12-05: a click under the message box, the text typed into nothing, Enter, "Done". The click
        // changed the screen (the window came to the front), the typing didn't; the end comes two results later.
        var server = new ScriptedServer(Sse.ToolCall("c1", "mouse_click", """{"x":100,"y":90}"""),
            Sse.ToolCall("c2", "type_text", """{"text":"hello"}"""), Sse.ToolCall("c3", "press_keys", """{"keys":["enter"]}"""),
            Sse.Text("Done: typed and sent."), Sse.Text("It isn't there; I couldn't type it."), Sse.Text("(not asked)"));
        var settings = new AgentSettings { ScreenshotAfterActions = true, Approval = ApprovalMode.AskRisky };
        var platform = new FakePlatform { Desktop = new RawImage(200, 100, new byte[200 * 100 * 4]) };
        platform.OnClick = p => { for (var i = 0; i < 200 * 10; i++) p.Desktop!.Bgra[i * 4] ^= 255; };
        var ctx = new ToolContext { Platform = platform, Settings = settings, WorkingDirectory = Path.GetTempPath() };
        var client = new OpenAiChatClient(new HttpClient(server), "http://test", null);
        var session = new AgentSession(client, new ChatRequestOptions(), ToolRegistry.CreateDefault(includeScreenTools: true), ctx, "system prompt");
        var observer = new RecordingObserver();

        await session.RunAsync("type hello into the box and send it", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(5, server.Requests.Count); // asked once; the second end stands
        Assert.Equal(AgentSession.TypedNowhereEndNote, LastText(server.Requests[4]));
        Assert.Contains(observer.Notices, n => n.Contains("showed nowhere"));
        Assert.DoesNotContain(observer.Notices, n => n.Contains("last click changed nothing"));
    }

    [Fact]
    public async Task A_reply_that_announces_a_step_without_its_call_ends_the_run()
    {
        // Whether a reply looks finished isn't guessed: nothing is sent in the user's place.
        var server = new ScriptedServer(Sse.Text("Let me click Save."), Sse.Text("(not asked)"));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("save it", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Single(server.Requests);
        Assert.Equal("Let me click Save.", session.History[^1].Content);
    }

    [Fact]
    public async Task Only_the_result_whose_screenshot_follows_says_so()
    {
        var calls = new JsonArray(
            new JsonObject { ["index"] = 0, ["id"] = "a", ["function"] = new JsonObject { ["name"] = "screenshot", ["arguments"] = "{}" } },
            new JsonObject { ["index"] = 1, ["id"] = "b", ["function"] = new JsonObject { ["name"] = "screenshot", ["arguments"] = "{}" } });
        var both = $"data: {new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["tool_calls"] = calls } }) }.ToJsonString()}\n\ndata: [DONE]\n\n";
        var server = new ScriptedServer(both, Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("look twice", observer, CancellationToken.None);

        var results = session.History.Where(m => m.Role == ChatRole.Tool).ToList();
        Assert.DoesNotContain("attached", results[0].Content);
        Assert.EndsWith("(The screenshot is attached in the next message.)", results[1].Content);
        Assert.Equal(1, Images(server.Requests[1]));
    }

    [Fact]
    public async Task Every_picture_read_in_one_step_goes_to_the_model()
    {
        // Three pictures read at once: only the last was sent, and nothing told the model the other two weren't,
        // so it read them again or made copies of them to look at.
        var dir = Directory.CreateTempSubdirectory("sl-three-pictures-").FullName;
        try
        {
            string[] names = ["one.png", "two.png", "three.png"];
            foreach (var name in names)
                File.WriteAllBytes(Path.Combine(dir, name), McpTestServer.TestTools.Png);
            var calls = new JsonArray([.. names.Select((name, i) => (JsonNode)new JsonObject
            {
                ["index"] = i, ["id"] = $"c{i}",
                ["function"] = new JsonObject { ["name"] = "read_file", ["arguments"] = new JsonObject { ["path"] = Path.Combine(dir, name) }.ToJsonString() },
            })]);
            var all = $"data: {new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["tool_calls"] = calls } }) }.ToJsonString()}\n\ndata: [DONE]\n\n";
            var server = new ScriptedServer(all, Sse.Text("Done."));
            var (session, observer) = CreateSession(server, dir, new FakePlatform());

            await session.RunAsync("look at the three pictures", observer, CancellationToken.None);

            var results = session.History.Where(m => m.Role == ChatRole.Tool).ToList();
            Assert.Equal(3, results.Count);
            Assert.All(results, r => Assert.EndsWith("(The picture is attached after these results.)", r.Content));
            Assert.Equal(3, Images(server.Requests[1]));
            // Each in a message of its own, said which it is, in the order they were read.
            var shown = session.History.Where(m => m.Parts is [{ Text: not null }, { IsImage: true }]).Select(m => m.Parts![0].Text).ToList();
            Assert.Equal(["The picture one.png:", "The picture two.png:", "The picture three.png:"], shown);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void The_system_prompt_is_the_same_all_day()
    {
        // It starts every request; a clock in it would make the server reread a whole chat at each message.
        var prompt = SystemPrompt.Build("Test OS", null, "C:\\", "");
        Assert.Contains(DateTime.Now.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture), prompt);
        Assert.DoesNotMatch(@"\d{1,2}:\d{2}", prompt);
    }

    [Fact]
    public void The_prompt_keeps_the_agent_off_the_users_own_windows()
    {
        // Stop-Process -Name mspaint closed every Paint window to close the one the agent had opened.
        Assert.Contains("Close only windows you opened", SystemPrompt.Build("Test OS", null, "C:\\", ""));
    }

    [Fact]
    public void The_users_own_prompt_is_sent_with_its_words_in_braces_filled_in()
    {
        // Settings' System prompt: the user's text for every model, with what changes from chat to chat filled in.
        ScreenSpace[] screens = [new ScreenSpace(new ScreenRect(0, 0, 2560, 1440), (1280, 720))];
        McpServerStatus[] mcp = [new("blender", McpServerState.Connected, ["run"], null, null)];
        var text = "Be a pirate on {OS}, {date}.\n{screens}\nHome {home folder}, tools {tools folder}.\n{mcp servers}\n{instructions}\nKeep {this} and {date\n";
        var prompt = SystemPrompt.Build("Test OS", screens, @"C:\Users\me", "Be brief about {date}.", mcp, toolsDirectory: @"D:\tools", text: text);
        var today = DateTime.Now.ToString("dddd, d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var nl = Environment.NewLine;
        Assert.Equal($"Be a pirate on Test OS, {today}.{nl}- Coordinates: {screens[0].Describe()}{nl}" +
                     $@"Home C:\Users\me, tools D:\tools.{nl}{nl}Tools from the user's MCP servers are named <server>__<tool>; use them like any other tool when they fit the task. " +
                     $"One that can't connect usually needs its program open: start the program and try again before you do without it.{nl}- blender__*: 1 tool{nl}" +
                     $"{nl}Additional instructions from the user:{nl}Be brief about {{date}}.{nl}Keep {{this}} and {{date{nl}", prompt);

        // A block with nothing in it takes its line with it; a blank prompt is Sloperator's own.
        Assert.Equal($"A{nl}B{nl}", SystemPrompt.Build("Test OS", null, "C:\\", "", text: "A\r\n{screens}\r\n  {mcp servers}\r\nB\r\n{instructions}\r\n"));
        Assert.Equal(SystemPrompt.Build("Test OS", screens, "C:\\", "x", mcp), SystemPrompt.Build("Test OS", screens, "C:\\", "x", mcp, text: " \n"));
    }

    [Fact]
    public void Sloperators_own_prompt_is_its_text_with_the_words_in_braces_filled_in()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows paths.");
        ScreenSpace[] screens = [new ScreenSpace(new ScreenRect(0, 0, 2560, 1440), (1280, 720))];
        var text = SystemPrompt.Text(screen: true, webSearch: true, toolsDirectory: true, scratchDirectory: true, madeDirectory: true, sidePanel: true);
        Assert.All(SystemPrompt.Markers, marker => Assert.Contains(marker, text));
        Assert.Equal(SystemPrompt.Build("Test OS", screens, "C:\\", "Hi", webSearch: true, toolsDirectory: @"D:\t", scratchDirectory: @"D:\s", madeDirectory: @"D:\m", dataDirectory: @"D:\d"),
            SystemPrompt.Build("Test OS", screens, "C:\\", "Hi", webSearch: true, toolsDirectory: @"D:\t", scratchDirectory: @"D:\s", madeDirectory: @"D:\m", text: text, dataDirectory: @"D:\d"));
        Assert.Contains(@"(such as D:\m\Hello world)", SystemPrompt.Build("Test OS", null, "C:\\", "", madeDirectory: @"D:\m"));
        // The side panel's line, with where its editors keep their files, only where there is a panel (not the command line's).
        Assert.Contains(@"folders in D:\d\pictures, \sounds and \videos", SystemPrompt.Build("Test OS", null, "C:\\", "", dataDirectory: @"D:\d"));
        Assert.DoesNotContain("side panel", SystemPrompt.Build("Test OS", null, "C:\\", ""));
        Assert.Contains("{data folder}", AgentSetup.DefaultPrompt(new AgentSettings()));

        // What Settings shows: the app's run with the user's settings, the screen's lines as they turned them.
        var agent = new AgentSettings();
        Assert.Contains("Start GUI tasks with a screenshot", AgentSetup.DefaultPrompt(agent));
        Assert.Contains("switch_model", AgentSetup.DefaultPrompt(agent));
        agent.EnableControl = false;
        Assert.Contains("but not use the mouse or keyboard", AgentSetup.DefaultPrompt(agent));
        agent.EnableScreenshots = false;
        Assert.DoesNotContain("Start GUI tasks", AgentSetup.DefaultPrompt(agent));
        Assert.DoesNotContain("capture_result", AgentSetup.DefaultPrompt(agent));
    }

    [Fact]
    public void What_nothing_on_the_PC_opens_gets_a_tool_in_Sloperators_own_folder()
    {
        // The user's rule, after a PDF was decoded by hand in PowerShell: fetch a portable tool or install the program.
        var prompt = SystemPrompt.Build("Test OS", null, "C:\\", "", webSearch: true, toolsDirectory: @"D:\Sloperator\SloperatorData\tools");
        Assert.Contains(@"download a portable tool for it into D:\Sloperator\SloperatorData\tools (an official build; look it up with web_search), or install the program", prompt);
        Assert.Contains("Accept license agreements", prompt);
        // A reminder whose process died on a quoting error was reported as set.
        Assert.Contains("check that it is running before you say it's set up", prompt);
        Assert.Contains("Make Word, Excel, PowerPoint and PDF files with write_file", prompt);
        Assert.Contains("add the server with mcp_servers and use its tools", prompt);
        // The user's rule: a program's official MCP server or command line before its window, named nowhere.
        var official = SystemPrompt.Build("Test OS", null, "C:\\", "", webSearch: true);
        Assert.Contains("your first tool call, before you check anything else, is web_search", official);
        Assert.Contains("ask the user in plain chat whether they want it installed, and end your turn there", official);
        Assert.Contains("Whether the setup is worth it is the user's call, not yours, even for a small task.", official);
        Assert.Contains("Before you call anything missing, check this PC and the project.", official);
        Assert.DoesNotContain("web_search", SystemPrompt.Build("Test OS", null, "C:\\", "").Split('\n').First(l => l.Contains("your first tool call")));
        Assert.DoesNotContain("Unity", official);
        Assert.DoesNotContain("Unreal", official);
        Assert.DoesNotContain("Blender", official);
        // A server it uses goes into Settings, not run once from a script and forgotten.
        Assert.Contains("Always go through mcp_servers, which saves the server in the user's Settings", prompt);
        // Helper files go to Sloperator's own folder, not the user's (a reminder script landed in the home folder).
        Assert.Contains(@"go in D:\Sloperator\SloperatorData\scratch, not in the user's folders",
            SystemPrompt.Build("Test OS", null, "C:\\", "", toolsDirectory: @"D:\Sloperator\SloperatorData\tools", scratchDirectory: @"D:\Sloperator\SloperatorData\scratch"));
        Assert.DoesNotContain("web_search", SystemPrompt.Build("Test OS", null, "C:\\", "", toolsDirectory: @"D:\Sloperator\SloperatorData\tools"));
    }

    [Fact]
    public void What_the_user_asked_for_goes_in_its_own_folder_in_Documents()
    {
        // qwen3.8 wrote a hello world straight into the home folder when the user named no place.
        var made = Path.Combine("D:", "Docs", "Sloperator");
        var prompt = SystemPrompt.Build("Test OS", null, "C:\\", "", madeDirectory: made);
        Assert.Contains($"goes in a folder of its own in {made} (such as {Path.Combine(made, "Hello world")}) when they name no place", prompt);
        Assert.DoesNotContain("folder of its own", SystemPrompt.Build("Test OS", null, "C:\\", ""));
        Assert.Equal("Sloperator", Path.GetFileName(AgentSetup.MadeDirectory()));
        Assert.NotEqual(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Path.GetDirectoryName(AgentSetup.MadeDirectory()));
    }

    /// <summary>OpenRouter with Claude Haiku 5.5, 13 November 2026: under HTTP 200, as the model wrote a long run of arrow keys.</summary>
    private const string OutputBlocked = """data: {"error":{"message":"Output blocked by content filtering policy","code":400}}""" + "\n\n";

    [Fact]
    public async Task A_reply_the_servers_content_filter_stops_is_asked_for_another_way()
    {
        // The task ended on it. Told once, the model gives the reply another way; a second stop is asked again as it is.
        var server = new ScriptedServer(OutputBlocked, OutputBlocked, Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 100_000);

        await session.RunAsync("fill the board", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(3, server.Requests.Count);
        static string LastContent(JsonObject req) => ((JsonArray)req["messages"]!)[^1]!["content"]!.ToString();
        Assert.Equal(AgentSession.OutputBlockedNote, LastContent(server.Requests[1]));
        Assert.Equal(server.Requests[1].ToJsonString(), server.Requests[2].ToJsonString());
        Assert.Single(session.History, m => m.Content == AgentSession.OutputBlockedNote);
        Assert.Equal(2, observer.Notices.Count(n => n.Contains("content filter stopped the model's reply")));
        Assert.Equal("Done.", session.History[^1].Content);
    }

    [Fact]
    public async Task A_reply_stopped_a_third_time_ends_the_task_with_the_servers_words()
    {
        var server = new ScriptedServer(OutputBlocked, OutputBlocked, OutputBlocked, Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 100_000);

        await session.RunAsync("fill the board", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Error, observer.StopReason);
        Assert.Contains("Output blocked by content filtering policy", observer.Detail);
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task A_tool_call_lost_to_a_drop_makes_the_model_write_in_parts()
    {
        // LM Studio sends a call's name first and its arguments only when the call is complete;
        // a proxy that cuts silent connections kills it in between, every time it is resent.
        var cut = Sse.ToolCall("c1", "write_file", "").Replace("data: [DONE]\n\n", "");
        var server = new ScriptedServer(cut, cut, cut, Sse.Text("Done."));
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(server), "http://test", null),
            new ChatRequestOptions(), ToolRegistry.CreateDefault(true), ctx, "sys");
        var observer = new RecordingObserver();

        await session.RunAsync("write a game", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(4, server.Requests.Count);
        static string LastContent(JsonObject req) => ((JsonArray)req["messages"]!)[^1]!["content"]!.ToString();
        Assert.Equal(AgentSession.LongToolCallNote, LastContent(server.Requests[1]));
        // Still too long: one firmer note, then plain resends.
        Assert.Equal(AgentSession.StillTooLongNote, LastContent(server.Requests[2]));
        Assert.Equal(server.Requests[2].ToJsonString(), server.Requests[3].ToJsonString());
        Assert.Single(session.History, m => m.Content == AgentSession.LongToolCallNote);
        Assert.Single(session.History, m => m.Content == AgentSession.StillTooLongNote);
    }

    [Fact]
    public async Task Thinking_that_repeats_itself_is_cut_off_and_the_request_sent_again()
    {
        // From a real run: the model misread the board and wrote this paragraph about 30 times.
        const string loop =
            "Hmm, wait a moment. Could it be that the key press didn't register as Up, and instead... the board changed from " +
            "[2,2,4,0] to [2,4,2,2]? What kind of move would produce that? Actually, wait. Maybe I misread the previous board. " +
            "Let me re-verify: in the previous screenshot (score 2084), column 3 was 2, 2, 4, empty. Yes, I'm confident about that.\n";
        var chunks = new StringBuilder();
        for (var i = 0; i < 30; i++)
            foreach (var word in loop.Split(' '))
                chunks.Append("data: ").Append(new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["reasoning_content"] = word + " " } }) }.ToJsonString()).Append("\n\n");
        chunks.Append("data: [DONE]\n\n");
        var server = new ScriptedServer(chunks.ToString(), Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());

        await session.RunAsync("play", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Contains(observer.Notices, n => n.Contains("repeating"));
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(server.Requests[0].ToJsonString(), server.Requests[1].ToJsonString()); // nothing added to it
        Assert.DoesNotContain(session.History, m => m.Reasoning?.Contains("misread") == true);
    }

    [Fact]
    public void A_chorus_that_comes_back_between_verses_is_not_a_loop()
    {
        // Lyrics drafted for a song in the thinking: the chorus three times, other lines between.
        const string chorus = "[Chorus]\nWe are the lights that never fade, we are the songs the city made,\n" +
                              "hold on, hold on, the night is young, so sing it loud with everyone,\n" +
                              "we are the lights that never fade, never fade, never fade away.\n\n";
        Assert.True(chorus.Length > RepetitionGuard.TailChars);
        var song = "[Verse 1]\nMorning trains and coffee cups, a hundred faces waking up,\n\n" + chorus +
                   "[Verse 2]\nNeon rain on window glass, we let the quiet moments pass, and every street is calling out our names tonight,\n\n" + chorus +
                   "[Bridge]\nIf the music stops we keep the beat alive,\n\n" + chorus;
        var guard = new RepetitionGuard(null);
        foreach (var piece in song.Chunk(7))
            guard.OnDelta(new StreamDelta(StreamChannel.Reasoning, new string(piece)));

        // A paragraph going round with a number changed in each round is still caught, a little later.
        const string paragraph = "and if that doesn't work either, the dialog must still be open behind the main window, so I should " +
                                 "bring it to the front first and then look at the screenshot again before I decide anything else about it. ";
        var rounds = new[] { 5, 40, 300, 7, 2000, 61, 9 }.Select(x => $"Let me try clicking at ({x}, {x * 3}) instead, " + paragraph);
        Assert.True(RepetitionGuard.IsRepeating(string.Concat(rounds)));
        Assert.False(RepetitionGuard.IsRepeating(string.Concat(rounds.Take(5))));
    }

    [Fact]
    public void Repeated_board_printouts_are_not_a_loop()
    {
        var board = string.Concat(Enumerable.Repeat("8 2 8 2\n16 8 16 4\n8 32 256 2\n4 16 2 2\n", 20));
        Assert.False(RepetitionGuard.IsRepeating(board));
        Assert.False(RepetitionGuard.IsRepeating("Left merged the 2s. " + string.Concat(Enumerable.Range(0, 50).Select(i => $"Move {i}: score {i * 4}, new tile at ({i % 4},{i / 4 % 4}). "))));
    }

    /// <summary>A long run: the task, 60 steps of tool output and a final screenshot.</summary>
    private static (AgentSession, RecordingObserver) LongSession(ScriptedServer server, int contextTokens)
    {
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(server), "http://test", null),
            new ChatRequestOptions(), ToolRegistry.CreateDefault(true), ctx, "sys", contextTokens: contextTokens);
        session.History.Add(new ChatMessage { Role = ChatRole.User, Content = "THE TASK", FromUser = true });
        for (var i = 0; i < 60; i++)
        {
            session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "", ToolCalls = [new ToolCall { Id = $"c{i}", Name = "wait", Arguments = "{}" }] });
            session.History.Add(ChatMessage.ToolResult($"c{i}", new string('x', 2000)));
        }
        session.History.Add(new ChatMessage { Role = ChatRole.User, Parts = [ContentPart.FromText("Screenshot after the last action:"), ContentPart.FromImage([7, 7, 7], "image/jpeg")] });
        return (session, new RecordingObserver());
    }

    private static string LastText(JsonObject request) => request["messages"]!.AsArray()[^1]!["content"] is JsonValue v ? v.ToString() : "";

    [Fact]
    public async Task A_full_context_is_reset_to_the_users_messages_a_handoff_note_and_the_screen()
    {
        var server = new ScriptedServer
        {
            Responder = req => LastText(req) == AgentSession.HandoffRequest
                ? Sse.Text("NOTE: opened Notepad, saved C:\\notes.txt. Next: close Notepad.")
                : Sse.Text("Done."),
        };
        var (session, observer) = LongSession(server, contextTokens: 40_000);
        var fullHistory = session.History.Count;

        await session.RunAsync("and now finish", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(2, server.Requests.Count);
        // The note is asked for on the whole history, with the same tools, so the server's cache holds.
        var handoff = server.Requests[0];
        Assert.Equal(fullHistory + 3, handoff["messages"]!.AsArray().Count); // system + history + "and now finish" + request
        Assert.NotNull(handoff["tools"]);
        // The next step starts from the user's messages, the note and the latest screenshot only.
        var messages = server.Requests[1]["messages"]!.AsArray();
        Assert.Equal(5, messages.Count);
        Assert.Equal("THE TASK", messages[1]!["content"]!.ToString());
        Assert.Equal("and now finish", messages[2]!["content"]!.ToString());
        Assert.StartsWith(AgentSession.HandoffHeader, messages[3]!["content"]!.ToString());
        Assert.Contains("notes.txt", messages[3]!["content"]!.ToString());
        Assert.Equal(1, Images(server.Requests[1]));
        Assert.Contains(observer.Notices, n => n.StartsWith("Context reset"));
    }

    [Fact]
    public async Task A_reset_shows_the_last_screenshot_as_the_screen_not_the_last_picture()
    {
        // A picture read_file opened, or one the user attached (kept with their message anyway),
        // was put after the note as "The screen right now:".
        var server = new ScriptedServer { Responder = _ => Sse.Text("NOTE: looked at cat.png.") };
        var (session, observer) = LongSession(server, contextTokens: 40_000);
        session.History.Add(new ChatMessage { Role = ChatRole.User, Parts = [ContentPart.FromText("The picture cat.png:"), ContentPart.FromImage([8, 8, 8], "image/jpeg")] });
        session.History.Add(new ChatMessage { Role = ChatRole.User, Parts = [ContentPart.FromText("Like this one"), ContentPart.FromImage([9, 9, 9], "image/jpeg")], FromUser = true });

        await session.ResetContextAsync(observer, TestContext.Current.CancellationToken);

        Assert.Equal("The screen right now:", session.History[^1].Parts![0].Text);
        Assert.Equal([7, 7, 7], session.History[^1].Parts![1].ImageBytes);
        Assert.Equal([[9, 9, 9], [7, 7, 7]], session.History.SelectMany(m => m.Parts ?? []).Where(p => p.IsImage).Select(p => p.ImageBytes!));

        // A second reset before the next screenshot kept no screen at all.
        await session.ResetContextAsync(observer, TestContext.Current.CancellationToken);
        Assert.Equal("The screen right now:", session.History[^1].Parts![0].Text);
        Assert.Equal([7, 7, 7], session.History[^1].Parts![1].ImageBytes);
    }

    [Fact]
    public async Task A_new_message_clicks_on_the_screen_the_last_screenshot_showed()
    {
        // Told "Continue" with screen 2 in its last screenshot, the model clicked and typed into
        // Notepad on screen 1: each message starts a run, which looked at the primary screen.
        var server = new ScriptedServer
        {
            Responder = req => LastText(req) == "Continue" ? Sse.ToolCall("c2", "mouse_click", """{"x":10,"y":10}""") : Sse.Text("Done."),
        };
        var platform = new FakePlatform { Screens = [new ScreenRect(0, 0, 200, 100), new ScreenRect(200, 0, 160, 100)] };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), platform);
        session.History.Add(new ChatMessage { Role = ChatRole.User, Content = "Test it in the app on screen 2", FromUser = true });
        session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "", ToolCalls = [new ToolCall { Id = "c1", Name = "screenshot", Arguments = """{"screen":2}""" }] });
        session.History.Add(ChatMessage.ToolResult("c1", "Screenshot of screen 2 of 2, 160x100. Mouse cursor is on screen 1. (The screenshot is attached in the next message.)"));
        session.History.Add(new ChatMessage { Role = ChatRole.User, Parts = [ContentPart.FromText(AgentSession.ScreenshotText), ContentPart.FromImage([7, 7, 7], "image/jpeg")] });
        session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "It is set up." });

        await session.RunAsync("Continue", observer, TestContext.Current.CancellationToken);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal("move 210,10", platform.Actions.First(a => a.StartsWith("move ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_reset_says_which_screen_it_keeps_so_a_later_message_looks_at_that_one()
    {
        var server = new ScriptedServer { Responder = _ => Sse.Text("NOTE: Claude is on screen 2.") };
        var (session, observer) = LongSession(server, contextTokens: 40_000);
        session.History.Insert(session.History.Count - 1, ChatMessage.ToolResult("c59", "Clicked.\nScreenshot of screen 2 of 2, 160x100. Mouse cursor at (5, 5)."));

        await session.ResetContextAsync(observer, TestContext.Current.CancellationToken);

        Assert.Equal("The screen right now: screen 2 of 2.", session.History[^1].Parts![0].Text);
        Assert.Equal((1, 2), AgentSession.ScreenShown(session.History));
        // A second reset still finds it, and keeps saying it.
        await session.ResetContextAsync(observer, TestContext.Current.CancellationToken);
        Assert.Equal("The screen right now: screen 2 of 2.", session.History[^1].Parts![0].Text);
        Assert.Equal([7, 7, 7], session.History[^1].Parts![1].ImageBytes);
    }

    [Fact]
    public void The_screen_shown_is_read_from_the_latest_screenshot_only()
    {
        List<ChatMessage> history =
        [
            ChatMessage.ToolResult("a", "Screenshot of screen 2 of 3, 160x100. Mouse cursor at (1, 1)."),
            ChatMessage.ToolResult("b", "Exit code 0\nScreenshot of screen 3 of 3 is what the docs call it"),
            new ChatMessage { Role = ChatRole.User, Content = "Screenshot of screen 1 of 3", FromUser = true },
        ];
        Assert.Equal((1, 3), AgentSession.ScreenShown(history));
        history.Add(ChatMessage.ToolResult("c", "Waited 3s.\nScreenshot of screen 1 of 3, 200x100. Mouse cursor at (1, 1)."));
        Assert.Equal((0, 3), AgentSession.ScreenShown(history));
        Assert.Null(AgentSession.ScreenShown([ChatMessage.ToolResult("d", "Screenshot, 200x100. Mouse cursor at (1, 1).")]));
    }

    [Fact]
    public async Task Where_the_user_stopped_a_task_is_said_in_the_conversation_and_kept_through_a_reset()
    {
        // Stopped in Paint and given a story to write next, the model wrote it and then "returned
        // to the Paint task, which is still incomplete"; its handoff note carried Paint on after a reset.
        var server = new ScriptedServer
        {
            Responder = req => LastText(req) == AgentSession.HandoffRequest ? Sse.Text("NOTE: the story is written.")
                : LastText(req) == "Write a story" ? Sse.Text("Done.")
                : Sse.ToolCall("w1", "wait", """{"seconds":30}"""),
        };
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform());
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await session.RunAsync("Draw a circle in Paint", observer, stop.Token);
        Assert.Equal(AgentStopReason.Cancelled, observer.StopReason);
        Assert.Equal(AgentSession.StoppedNote, session.History[^1].Content);
        Assert.Equal("Not run: the user stopped the agent.", session.History[^2].Content);

        await session.RunAsync("Write a story", observer, TestContext.Current.CancellationToken);
        var messages = server.Requests[^1]["messages"]!.AsArray();
        Assert.Equal(AgentSession.StoppedNote, messages[^2]!["content"]!.ToString());
        Assert.Equal("Write a story", messages[^1]!["content"]!.ToString());

        await session.ResetContextAsync(observer, TestContext.Current.CancellationToken);
        Assert.Equal(["Draw a circle in Paint", AgentSession.StoppedNote, "Write a story"], session.History.Take(3).Select(m => m.Content));
    }

    [Theory]
    [InlineData(100_000, 80_000)]  // a fifth stays free
    [InlineData(65_536, 49_152)]   // at least 16k
    [InlineData(32_768, 16_384)]
    [InlineData(16_384, 8_192)]    // but never more than half: 16k free of 16k reset before every step
    [InlineData(8_192, 4_096)]
    public void The_context_is_reset_with_room_left_for_the_reply_and_the_note(int context, int threshold)
    {
        var (session, _) = CreateSession(new ScriptedServer(), Path.GetTempPath(), new FakePlatform(), contextTokens: context);
        Assert.Equal(threshold, session.ResetThreshold);
    }

    [Fact]
    public async Task After_a_reset_the_next_reply_gets_a_step_of_its_own()
    {
        // The window shows each step's reply in its own bubble; a reply right after the handoff
        // note, with no step between them, went into the note's finished bubble and never showed.
        var server = new ScriptedServer
        {
            Responder = req => LastText(req) == AgentSession.HandoffRequest ? Sse.Text("NOTE: all fine.") : Sse.Text("Done."),
        };
        var (session, observer) = LongSession(server, contextTokens: 40_000);
        await session.RunAsync("and now finish", observer, CancellationToken.None);
        Assert.Equal(["step 0", "reply NOTE: all fine.", "step 1", "reply Done."], observer.Events);

        // The same when the server refuses the request as too long.
        var tooLong = new ScriptedServer(Sse.Text("NOTE: nothing done yet."), Sse.Text("Short answer."));
        tooLong.Failures.Enqueue((HttpStatusCode.BadRequest, """{"error":{"message":"This model's maximum context length is 8192 tokens."}}"""));
        var (second, events) = CreateSession(tooLong, Path.GetTempPath(), new FakePlatform(), contextTokens: 100_000);
        await second.RunAsync("question " + new string('x', 40_000), events, CancellationToken.None);
        Assert.Equal(["step 1", "step 0", "reply NOTE: nothing done yet.", "step 0", "reply Short answer."], events.Events);
    }

    [Fact]
    public async Task The_servers_token_count_triggers_the_reset_even_when_the_estimate_is_small()
    {
        // A short history the estimate considers tiny, but the server says the prompt was 90k tokens.
        static string WithUsage(string sse, int prompt) => sse.Replace("data: [DONE]",
            "data: " + new JsonObject { ["choices"] = new JsonArray(), ["usage"] = new JsonObject { ["prompt_tokens"] = prompt, ["completion_tokens"] = 50 } }.ToJsonString() + "\n\ndata: [DONE]");
        var server = new ScriptedServer(
            WithUsage(Sse.ToolCall("w1", "wait", """{"seconds":0}"""), 90_000),
            Sse.Text("NOTE: waited once."),
            Sse.Text("Done."));
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(server), "http://test", null),
            new ChatRequestOptions(), ToolRegistry.CreateDefault(true), ctx, "sys", contextTokens: 100_000);
        var observer = new RecordingObserver();

        await session.RunAsync("wait, then finish", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(AgentSession.HandoffRequest, LastText(server.Requests[1]));
        Assert.Contains(session.History, m => m.Content?.Contains("waited once") == true);
    }

    [Fact]
    public async Task A_session_that_continues_a_chat_counts_from_the_servers_last_usage()
    {
        // The app starts a session for every message, on the chat's history. By the server's
        // count the last prompt was 90k tokens; the estimate of this short history is tiny.
        var server = new ScriptedServer(Sse.Text("NOTE: answered once."), Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 100_000);
        session.History.Add(new ChatMessage { Role = ChatRole.User, Content = "first question", FromUser = true });
        session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "first answer", PromptTokens = 90_000, CompletionTokens = 50 });
        Assert.Equal(90_050, session.TokensInUse());

        await session.RunAsync("second question", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(AgentSession.HandoffRequest, LastText(server.Requests[0]));
        Assert.Equal(session.EstimateTokens(), session.TokensInUse()); // the old count went with the reset
    }

    [Fact]
    public async Task A_reply_cut_off_by_the_context_limit_is_redone_after_a_reset()
    {
        var cutOff = "data: " + new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["reasoning_content"] = "Let me think about the board" }, ["finish_reason"] = "length" }) }.ToJsonString() + "\n\ndata: [DONE]\n\n";
        var server = new ScriptedServer(cutOff, Sse.Text("NOTE: playing 2048."), Sse.Text("Done."));
        var (session, observer) = CreateSession(server, Path.GetTempPath(), new FakePlatform(), contextTokens: 100_000);

        await session.RunAsync("play", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Contains(observer.Notices, n => n.Contains("ran out of context"));
        Assert.Equal(AgentSession.HandoffRequest, LastText(server.Requests[1]));
        Assert.DoesNotContain(session.History, m => m.Reasoning?.Contains("board") == true);
    }

    [Fact]
    public async Task Without_a_note_from_the_model_the_reset_keeps_a_record_of_the_last_steps()
    {
        // Refused on the whole conversation and again on its latest part.
        var server = new ScriptedServer(Sse.Text("Done."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, """{"error":"boom"}"""));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, """{"error":"boom"}"""));
        var (session, observer) = LongSession(server, contextTokens: 40_000);

        await session.RunAsync("and now finish", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        var note = session.History.Single(m => m.Content?.StartsWith(AgentSession.HandoffHeader) == true).Content!;
        Assert.Contains("You called wait", note);
        Assert.Equal("THE TASK", session.History[0].Content);
    }

    [Fact]
    public async Task A_note_refused_on_the_whole_conversation_is_asked_for_on_its_latest_part()
    {
        // A chat opened again carries more screenshots than munito takes in one request (8).
        var server = new ScriptedServer(Sse.Text("NOTE: waited 60 times."), Sse.Text("Done."));
        server.Failures.Enqueue((HttpStatusCode.BadRequest, """{"error":{"message":"too many image inputs"}}"""));
        var (session, observer) = LongSession(server, contextTokens: 40_000);

        await session.RunAsync("and now finish", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(AgentSession.HandoffRequest, LastText(server.Requests[1]));
        Assert.Equal(0, Images(server.Requests[1]));
        Assert.Contains(session.History, m => m.Content?.Contains("waited 60 times") == true);
    }

    [Fact]
    public async Task A_smaller_context_picked_during_a_run_resets_the_context_at_the_next_step()
    {
        // Lowered in the app to have the context reset, the size did nothing: the run kept the one
        // it started with.
        AgentSession? session = null;
        var server = new ScriptedServer
        {
            Responder = req =>
            {
                if (LastText(req) == AgentSession.HandoffRequest)
                    return Sse.Text("NOTE: waited.");
                if (LastText(req) == "wait, then finish")
                {
                    session!.UseContextSize(40_000);
                    return Sse.ToolCall("w1", "wait", """{"seconds":0}""");
                }
                return Sse.Text("Done.");
            },
        };
        (session, var observer) = LongSession(server, contextTokens: 1_000_000);

        await session.RunAsync("wait, then finish", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(40_000, session.ContextTokens);
        Assert.Equal(AgentSession.HandoffRequest, LastText(server.Requests[1]));
        Assert.StartsWith(AgentSession.HandoffHeader, session.History[2].Content);
    }

    [Fact]
    public async Task Told_to_reset_its_context_the_model_resets_it_once()
    {
        // Told "Do a handoff to reset the context", the model wrote a handoff file and went on in
        // the same full context: it had no way to reset it. After the reset the user's message is
        // still there, and asks for it again.
        var server = new ScriptedServer
        {
            Responder = req => LastText(req) == AgentSession.HandoffRequest ? Sse.Text("NOTE: the chat button is done.")
                : req["messages"]!.AsArray().Any(m => m!["role"]!.ToString() == "tool" && m["content"]!.ToString().Contains("just reset")) ? Sse.Text("Done.")
                : Sse.ToolCall($"r{Guid.NewGuid():N}", "reset_context", "{}"),
        };
        var (session, observer) = LongSession(server, contextTokens: 1_000_000);

        await session.RunAsync("Do a handoff to reset the context", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Single(server.Requests, r => LastText(r) == AgentSession.HandoffRequest);
        Assert.Equal(["THE TASK", "Do a handoff to reset the context"], session.History.Where(m => m.FromUser).Select(m => m.Content));
        Assert.Contains(session.History, m => m.Content?.StartsWith(AgentSession.HandoffHeader) == true && m.Content.Contains("chat button"));
        Assert.Contains(observer.Notices, n => n.StartsWith("Compacting the context"));
    }

    [Fact]
    public async Task Compact_context_resets_the_context_of_a_chat_with_no_run_going()
    {
        var server = new ScriptedServer(Sse.Text("NOTE: waited 60 times."));
        var (session, observer) = LongSession(server, contextTokens: 1_000_000);

        await session.CompactAsync(observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Single(server.Requests);
        Assert.Equal(AgentSession.HandoffRequest, LastText(server.Requests[0]));
        Assert.Equal("THE TASK", session.History[0].Content);
        Assert.StartsWith(AgentSession.HandoffHeader, session.History[1].Content);
        Assert.Equal([7, 7, 7], session.History[^1].Parts![1].ImageBytes);

        // Right after, there is nothing new to compact.
        await session.CompactAsync(observer, CancellationToken.None);
        Assert.Single(server.Requests);
        Assert.Contains(observer.Notices, n => n.StartsWith("There is nothing to compact"));
    }

    [Fact]
    public async Task Compact_context_during_a_run_resets_before_the_next_step_and_the_task_goes_on()
    {
        AgentSession? session = null;
        var server = new ScriptedServer
        {
            Responder = req =>
            {
                if (LastText(req) == AgentSession.HandoffRequest)
                    return Sse.Text("NOTE: waited.");
                if (LastText(req) == "wait, then finish")
                {
                    session!.AskReset();
                    return Sse.ToolCall("w1", "wait", """{"seconds":0}""");
                }
                return Sse.Text("Done.");
            },
        };
        (session, var observer) = LongSession(server, contextTokens: 1_000_000);

        await session.RunAsync("wait, then finish", observer, CancellationToken.None);

        Assert.Equal(AgentStopReason.Completed, observer.StopReason);
        Assert.Equal(3, server.Requests.Count);
        Assert.Equal(AgentSession.HandoffRequest, LastText(server.Requests[1]));
        Assert.StartsWith(AgentSession.HandoffHeader, server.Requests[2]["messages"]!.AsArray()[3]!["content"]!.ToString());

        // Picked as the model wrote its final answer: the reset comes before the run ends.
        var last = new ScriptedServer
        {
            Responder = req =>
            {
                if (LastText(req) == AgentSession.HandoffRequest)
                    return Sse.Text("NOTE: answered.");
                session!.AskReset();
                return Sse.Text("Here is the answer.");
            },
        };
        (session, observer) = LongSession(last, contextTokens: 1_000_000);
        await session.RunAsync("a question", observer, CancellationToken.None);
        Assert.Equal(2, last.Requests.Count);
        Assert.Contains(session.History, m => m.Content?.StartsWith(AgentSession.HandoffHeader) == true);
    }

    [Fact]
    public void Old_thinking_is_dropped_first_when_context_runs_out()
    {
        var ctx = new ToolContext { Platform = new FakePlatform(), Settings = new AgentSettings(), WorkingDirectory = Path.GetTempPath() };
        var session = new AgentSession(new OpenAiChatClient(new HttpClient(new ScriptedServer()), "http://test", null),
            new ChatRequestOptions(), ToolRegistry.CreateDefault(true), ctx, "sys");
        for (var i = 0; i < 6; i++)
            session.History.Add(new ChatMessage { Role = ChatRole.Assistant, Content = "step", Reasoning = new string('r', 20_000) });

        session.FitContext(session.EstimateTokens() - 15_000); // needs three of six thoughts dropped

        Assert.Equal(3, session.History.Count(m => m.Reasoning is not null)); // newest three kept
        Assert.NotNull(session.History[^1].Reasoning);
    }

    private static (AgentSession, RecordingObserver) CreateSession(ScriptedServer server, string dir, IPlatformServices platform, int contextTokens = 0, string baseUrl = "http://test")
    {
        var settings = new AgentSettings { ScreenshotAfterActions = false, Approval = ApprovalMode.AskRisky };
        var ctx = new ToolContext { Platform = platform, Settings = settings, WorkingDirectory = dir };
        var client = new OpenAiChatClient(new HttpClient(server), baseUrl, null);
        var session = new AgentSession(client, new ChatRequestOptions(), ToolRegistry.CreateDefault(includeScreenTools: true), ctx, "system prompt", contextTokens: contextTokens);
        return (session, new RecordingObserver());
    }
}
