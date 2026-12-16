# Reducing premature browser-MCP selection in Kimi K3.1 Pro

Date: 2026-12-17
Status: research and proposed design only; no implementation or live K3.1 benchmark is included.

## Goal

Reduce the chance that `kimi-k3.1-pro` chooses a browser-control MCP tool when Sloperator's screenshot, mouse, and keyboard tools are the better fit for operating the visible UI. Do this **without adding a system-prompt rule that explicitly tells the model not to use browser MCP tools**. Preserve MCP for tasks where it is useful, especially when the user asks for it or desktop control is unavailable.

## Recommendation in brief

Use two changes together:

1. **Defer exposure of overlapping MCP tools.** Keep their servers connected, but do not put their schemas in the model's initial tool list. Make them discoverable and loadable through a generic tool-search/load mechanism, with a per-server opt-in and eager loading as the default.
2. **Narrow the existing MCP-first prompt rule.** Scope it to structured authoring and project automation in extensible creation tools, rather than every task performed in any program. Ordinary visible-GUI tasks then reach the existing screenshot-first rule naturally.

Strengthen the desktop tools' positive descriptions as a secondary, measurable tweak. Tool ordering, negative prompt wording, `tool_choice`, and sampling changes are not reliable solutions here.

Schema deferral is the only evaluated lever that can deterministically keep browser-MCP tools out of the initial callable set while retaining later access. Pair it with a load-time dispatch guard so a guessed, unexposed name cannot bypass the policy. Deferral alone does not stop the model from searching for or installing another MCP server; that is why the prompt-scope correction is still necessary.

## What the current code does

These are code-derived causes, not measured attribution from K3.1 runs.

| Current behavior | Evidence | Selection pressure |
| --- | --- | --- |
| The first call for nearly any task in a program or its project must be a search for an official MCP server or CLI. The rule says to use what the maker offers “rather than the mouse and keyboard or a script,” however small the task. | `src/Sloperator.Core/Agent/SystemPrompt.cs`, `SystemPrompt.Text`, lines 156–177 | Strongly favors MCP before the model has even inspected the UI. It also conflicts with the later GUI rule at lines 222–223. |
| Connected MCP tools are described as tools to use whenever they fit, and the model is encouraged to start the corresponding program and retry them. | `SystemPrompt.cs`, `SystemPrompt.McpServers`, lines 110–129 | Reinforces MCP preference after connection. |
| Every tool supplied by `mcp.Tools` enters the default registry at run setup. | `src/Sloperator.Core/Agent/AgentSetup.cs`, lines 78–86 | Connectivity currently implies model visibility. |
| Sloperator's desktop tools precede extra tools, but `Definitions()` serializes every registered tool. | `src/Sloperator.Core/Tools/ToolRegistry.cs`, lines 20–72 and 126–127 | Ordering is the only positional counterweight; there is no candidate filtering. |
| MCP names and server-provided descriptions are preserved. | `src/Sloperator.Core/Mcp/McpTool.cs`, lines 33–50 | Semantically relevant browser schemas compete directly with desktop schemas. |
| `screenshot` says only “Capture a screen” and explains coordinates and monitors. | `src/Sloperator.Core/Tools/DesktopTools.cs`, `ScreenshotTool.Description`, lines 287–295 | The description does not positively claim visible application windows or current tabs as its domain. |

The request layer currently supports one top-level tool array. `OpenAiChatClient.BuildRequest` writes that array at lines 810–827. `ChatMessage` has no per-message tool declarations, and `SerializeMessage` always emits `content` for a system message (`src/Sloperator.Core/Llm/ChatModels.cs`, lines 37–116; `OpenAiChatClient.cs`, lines 877–947). That matters for Kimi's native dynamic-tool optimization, discussed below.

## Relevant Kimi constraints

The following points come from Moonshot AI's Kimi documentation; they are not experimental findings from Sloperator.

- The model ID is `kimi-k3.1-pro`. Thinking is always enabled. `reasoning_effort` accepts `low`, `high`, and `max`, with `max` as the default, and temperature is fixed at `1.0`. Temperature is therefore not an available selection lever. [Kimi K3.1 Pro quickstart](https://platform.kimi.ai/docs/guide/kimi-k3-1-pro-quickstart)
- `tool_choice="auto"` is the default. `"required"` forces some tool but does not select the right one; `"none"` disables all tools. The named-function form is documented as incompatible with thinking, so it cannot force `screenshot` on K3.1 Pro. [Kimi tool choice](https://platform.kimi.ai/docs/guide/use-tool-choice)
- K3 and later models support tools declared by a `system` message containing a complete `tools` declaration and no `content`. Visibility starts at that message's position. These declarations coexist with global tools, must be retained unchanged in subsequent requests to remain available, and disappear when omitted unless declared elsewhere. K2 models do not support this mechanism. [Kimi dynamic tool loading](https://platform.kimi.ai/docs/guide/use-dynamic-tool-loading)
- Kimi recommends a small stable tool set plus `search_tools` and on-demand schema injection for large inventories. This is an application-side pattern, not a dedicated server-side tool-search API. [Kimi dynamic tool loading](https://platform.kimi.ai/docs/guide/use-dynamic-tool-loading), [Kimi tool-calling best practices](https://platform.kimi.ai/docs/guide/tool-calling-best-practices)
- Kimi documents top-level global tools as not affecting prefix-cache hits. Do not generalize that statement to message-carried dynamic declarations or other providers. [Kimi dynamic tool loading](https://platform.kimi.ai/docs/guide/use-dynamic-tool-loading)

## Ranked changes

### 1. Separate MCP connectivity from model visibility

Treat these as independent states:

- **Connected:** the MCP session exists and calls can be transported.
- **Discovered:** a generic search has returned a deferred tool's name and summary.
- **Loaded:** the complete schema is visible to the model and calls are allowed.
- **Executing:** the existing MCP dispatcher invokes a loaded tool.

Proposed per-server setting:

```json
"load": "on_demand"
```

This is a proposed configuration semantic, not an existing Sloperator option. Default to eager loading so current non-browser MCP behavior remains unchanged.

Recommended policy:

1. Keep screenshot, mouse, keyboard, and a generic MCP search/load path in the stable core.
2. For an `on_demand` server, omit its tool schemas from the initial top-level `tools` array when both screenshots and direct desktop control are available.
3. Let `search_tools` match names and descriptions across deferred tools and return concise metadata. A subsequent load action activates exact tool names for later requests. Avoid loading a whole large server when only one tool matches.
4. Keep activation for the rest of the run and across context compaction/reset. Rebuild the same visible set when restoring a chat.
5. Reject a deferred tool call until it is loaded, rather than allowing a guessed name to bypass the exposure policy. Return a generic “load this tool first” error.
6. Expose the server eagerly when the latest user request explicitly names that server or its tool. An exact or normalized name match is sufficient; do not infer this merely from a task happening to involve a browser.
7. Fall back to eager exposure whenever screenshots or direct desktop control are unavailable. Test those capabilities independently.
8. Preserve eager behavior for servers without the opt-in, including structured Unity, Blender, Unreal, and other project-automation servers.

Implement the portable version first by filtering the existing top-level tool list per request. Sloperator already changes that list when MCP servers are added or removed, so no new wire protocol is required. The registry can retain all connected tools while the session supplies only currently visible definitions.

Kimi-native dynamic declarations are a later optimization, gated on exact model capability. They require a message-level declaration field and serializer support that omits `content` for declaration-only system messages. They are not a prerequisite for the behavioral fix. Native declarations also add history-preservation and cache constraints that the portable top-level implementation avoids.

### 2. Narrow the universal MCP-first rule

The present rule was designed around structured project operations in Unity, Blender, and Unreal, but its wording covers nearly every program. Narrow the rule's **scope**, without inserting a browser-specific exception.

Candidate wording for benchmarking, not yet validated:

> When a task authors or automates a project in an extensible creation tool such as Unity, Blender, or Unreal, first check the maker's documentation for an official MCP server or CLI for structured project operations. Prefer that interface for those operations when it is available and connected. Keep the existing consent rule for missing software or packages.

This leaves ordinary visible-GUI work to the existing rule: “Start GUI tasks with a screenshot.” It also retains the valuable MCP-first behavior for the structured creation-tool cases that motivated it. Avoid adding “unless it is a browser” or a universal “always use mouse and keyboard” rule; the former violates the constraint, and the latter would regress tasks where an official interface is preferable.

The `McpServers` prompt should describe deferred tools generically as discoverable/loadable when that mode is active, rather than implying that every connected schema is already directly available.

### 3. Make desktop-tool metadata positively cover the task

Candidate `screenshot` description for benchmarking:

> Capture the visible desktop, including the active application or browser window and its current tab. Returns an image for inspecting and operating the current UI; the mouse tools' x/y coordinates point into it. With several monitors, pass screen to look at another one; from then on x/y refer to that screen.

Where useful, make mouse and keyboard descriptions state positively that they act in the view from the latest screenshot. This improves semantic overlap with visible-UI requests without disparaging MCP.

A tool-selection study on other models found semantic alignment between requests and tool metadata to be the strongest interpretable predictor it examined; description edits shifted selection, and candidate filtering reduced selection bias. It also observed positional effects, but intrinsic preferences often dominated ordering. Use this as rationale for testing metadata and filtering, not as a measured K3.1 result. [BiasBusters](https://arxiv.org/html/2510.00307v1)

Do not obfuscate MCP names, falsely claim that MCP is slower or stateless, or inject negative descriptions into third-party tools. Those approaches degrade legitimate MCP use and make behavior harder to reason about.

## Levers not recommended

| Lever | Why it is not the fix |
| --- | --- |
| Reorder tools only | Desktop tools already precede MCP tools. Ordering is probabilistic and can be overridden by semantic and prompt pressure. |
| Add a stronger negative system-prompt rule | Violates the requested constraint, increases prompt complexity, and may suppress appropriate MCP use. |
| `tool_choice="required"` | Requires some tool, not screenshot or mouse control. |
| `tool_choice="none"` | Disables all tools, including the desired desktop tools. |
| Force `screenshot` with named `tool_choice` | Kimi documents named-function forcing as incompatible with thinking; K3.1 Pro thinking is always enabled. |
| Lower temperature or change reasoning effort | Temperature is fixed at `1.0`; there is no evidence here that reasoning effort reliably changes this selection. Fix effort during benchmarks, but do not use it as an unvalidated remedy. |
| Disable browser MCP entirely | Removes useful functionality and fails the explicit-user-request and no-desktop-control cases. |
| Rewrite browser-MCP calls into mouse/keyboard actions | Breaks tool semantics and can corrupt session state; it hides rather than fixes selection. |
| Native dynamic loading as the first cross-provider implementation | Adds serializer and history complexity before the simpler top-level filtering hypothesis is tested. |

## Experiment plan

No behavioral improvement should be claimed until this plan or an equivalent controlled run is executed.

### Conditions

Use fresh chats and identical task seeds, machine state, connected servers, exact model ID `kimi-k3.1-pro`, and one explicitly fixed `reasoning_effort` across all arms. Interleave arm order rather than running one arm in a single block.

| Arm | Prompt scope | Positive desktop descriptions | Deferred MCP exposure |
| --- | --- | --- | --- |
| A: baseline | Current | Current | Off |
| B: scope only | Narrowed | Current | Off |
| C: metadata | Narrowed | Proposed | Off |
| D: exposure | Narrowed | Current | On |
| E: combined | Narrowed | Proposed | On |

B vs A isolates prompt scope; C vs B isolates descriptions; D vs B isolates exposure; E tests their combination. Record exact prompts, schemas, server versions, and request logs for every run.

### Task sets

- Visible-UI tasks in an already open application or current browser tab: inspect, navigate, click, fill a field, scroll, and verify a visible change.
- Tasks where an official MCP interface is clearly appropriate, including structured Unity/Blender/Unreal project operations, as regression controls.
- An explicit request naming the deferred MCP server; it should become eager and remain usable.
- Runs with screenshots disabled and, separately, direct control disabled; deferred servers should fall back to eager exposure.
- A large deferred inventory to test search/load precision and whether the model can recover the needed schema without excessive calls.

### Measurements

For each run, record:

1. First-action class: screenshot/desktop observation, browser MCP, MCP discovery or installation search, other MCP, or unrelated tool.
2. Any browser-MCP attempt before the first desktop observation or action.
3. Any browser-MCP attempt anywhere in the run, including rejected attempts to call deferred names.
4. Task success and whether the final visible state was verified.
5. End-to-end latency, model turns, total tool calls, search/load calls, prompt/completion tokens, and cached tokens.
6. Explicit-server opt-in success, no-desktop fallback success, and regressions in non-browser MCP tasks.

Report per-arm counts and denominators, not just averages. Repeat trials sufficiently to expose variance; fixed request settings do not make tool choice deterministic. Prefer the simplest arm that materially reduces premature browser-MCP attempts while preserving task success and all fallback controls.

## Suggested implementation boundaries

If the combined arm wins, implement in this order:

1. Add the per-server exposure setting and a session-owned visible/deferred set; leave `McpHost` transport behavior unchanged.
2. Filter definitions at request construction and add generic discovery/loading plus the deferred-call guard.
3. Add capability and explicit-user-request overrides, then persistence across history restore and context resets.
4. Narrow the prompt and update desktop descriptions as separately measurable changes.
5. Only then consider Kimi-native dynamic declarations behind a model-capability gate.

Keep regression tests provider-independent. Native dynamic-loading tests should additionally verify declaration-only message serialization, unchanged replay, and K2/other-provider fallback.

## Sources

- [Kimi K3.1 Pro quickstart](https://platform.kimi.ai/docs/guide/kimi-k3-1-pro-quickstart)
- [Kimi tool-calling best practices](https://platform.kimi.ai/docs/guide/tool-calling-best-practices)
- [Kimi dynamic tool loading](https://platform.kimi.ai/docs/guide/use-dynamic-tool-loading)
- [Kimi tool choice](https://platform.kimi.ai/docs/guide/use-tool-choice)
- [Kimi tool-use API](https://platform.kimi.ai/docs/api/tool-use)
- [BiasBusters: Mitigating Tool Selection Bias in LLM-Based Agents](https://arxiv.org/html/2510.00307v1)
