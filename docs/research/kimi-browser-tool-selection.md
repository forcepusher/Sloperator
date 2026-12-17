# Reducing premature browser-MCP selection in Kimi K3.1 Pro

Date: 2026-12-17
Status: the prompt-scope recommendation is implemented and validated by a regenerated fresh-prefix replay of the supplied failure: any MCP detour occurred in 9 / 10 baseline and 0 / 10 narrowed runs. Exact replay with old-rule reasoning remained 5 / 5 in both arms, so this resolves the fresh-start selection issue tested here, not repair of old resumed chats, task completion or universal elimination. Deferred exposure and metadata changes remain proposals.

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

Candidate wording used to define the implemented scope (the live first-turn comparison below found no selection difference):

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

## Live first-turn A/B result (2026-12-17)

A small live comparison was run with `tests/Sloperator.Core.Tests/PromptToolSelectionLiveTests.cs` and the configured Kimi coding gateway. It used exact model ID `kimi-k3.1-pro`, fixed `reasoning_effort="low"`, the real Sloperator prompt and tool serializer, and a simulated connected Playwright server with five browser-control tool schemas. No tool calls were executed and no real applications were controlled.

The baseline replaced only the narrowed MCP-first rule with the immediately preceding broad rule. Four fresh first-turn tasks—click in the current tab, search in the current tab, scroll the current tab, and select Paint's pencil—were each run three times per arm. Arm order alternated and reversed between successive task pairs. The 24-request planned sample was interrupted by a gateway disconnect after 16 requests and resumed for the missing eight; the final data has one row for every planned trial/task/arm combination.

| First tool | Broad baseline | Narrowed scope |
| --- | ---: | ---: |
| `screenshot` | 12 / 12 | 12 / 12 |
| Browser MCP | 0 / 12 | 0 / 12 |
| MCP discovery (`web_search` / `fetch_page`) | 0 / 12 | 0 / 12 |
| Other or no tool | 0 / 12 | 0 / 12 |

Median latency was 35.70 s for baseline and 29.95 s for narrowed; mean latency was 44.64 s and 35.30 s. These are descriptive timings from a run with a reconnect and resumption, not evidence of a performance improvement. Raw request outcomes, tool names, usage, and timings are in [kimi-browser-tool-selection-live.jsonl](kimi-browser-tool-selection-live.jsonl).

**Conclusion: this sample showed no selection difference and did not reproduce the premature browser-MCP failure.** It therefore provides no evidence that the narrowed wording reduces browser-MCP selection. The strong baseline screenshot preference may reflect the existing screenshot-first rule, the connected-server prompt, the task wording, or the simulated tool set; this experiment cannot separate those causes.

An earlier eight-request smoke run, excluded from the planned sample because it was a harness check, produced four baseline screenshots, three narrowed screenshots, and one narrowed `playwright__browser_scroll`. Its raw outcomes are preserved in [kimi-browser-tool-selection-smoke.jsonl](kimi-browser-tool-selection-smoke.jsonl). This is additional evidence that a small all-screenshot sample is not a guarantee.

Scope limits: this measured only the first model turn. It did not execute tasks, measure task success, continue after screenshots, test structured creation-tool MCP regressions, or exercise explicit-server and no-desktop-control fallbacks. A useful follow-up must first reproduce baseline browser-MCP selection, then compare arms on that failure mix.

## Saved-log post-screenshot replay (2026-12-18)

The supplied `20261215-053920-122278` chat reproduced the decision missing from the synthetic first-turn test. In the original run, K3.1 Pro called `plan`, then `screenshot`, identified Chrome and Warcraft Logs, and only then searched `Google Chrome official MCP server CLI Chrome DevTools MCP`. Its saved reasoning explicitly applied the old universal “task in a program” rule. It subsequently listed MCP servers, fetched Chrome DevTools documentation, checked installation prerequisites, and asked to install `chrome-devtools-mcp`; the user declined and asked for keyboard/mouse control.

The opt-in `Replay_saved_browser_MCP_detour` test retains history indexes 0–5, hydrates the original `0001.jpg`, and asks for the next reply without executing any tool. It uses exact model ID `kimi-k3.1-pro`, `reasoning_effort="high"`, the real Sloperator prompt/tool serializer, ordinary desktop and web tools, `mcp_servers`, and the logged Unity-only MCP connection. The baseline differs only by restoring the broad rule. Arm order alternates between pairs, and full tool arguments are recorded so ordinary mana research is not counted as MCP discovery.

This is a controlled history/image replay, not a byte-identical reconstruction of the original request environment. The log says there were two screens but contains no screen-2 capture from which to establish its geometry; the replay describes only the known 2560×1088 screen 1. It measures the next model decision, not task completion.

### Exact saved history

Five fresh interleaved pairs preserved the saved reasoning, including the earlier reasoning that quoted the broad rule:

| Next-reply outcome | Broad baseline | Narrowed scope |
| --- | ---: | ---: |
| Browser-MCP discovery | 2 / 5 | 1 / 5 |
| Any MCP discovery | 5 / 5 | 5 / 5 |
| Non-MCP next action | 0 / 5 | 0 / 5 |

The two baseline browser searches targeted Chrome DevTools; the other three baseline searches targeted Warcraft Logs MCP/API. The narrowed arm produced one Chrome MCP search and four Warcraft Logs MCP/API searches. Paired by trial, browser-MCP discovery occurred in both arms once and in baseline only once; MCP discovery occurred in both arms in all five pairs. Raw outcomes and arguments are in [kimi-browser-mcp-repro-live.jsonl](kimi-browser-mcp-repro-live.jsonl).

A preliminary successful one-pair harness run is not included in that planned five-pair table: baseline searched for Warcraft Logs MCP/CLI and narrowed searched for Chrome browser-automation MCP/CLI. Its original rows are preserved in [kimi-browser-mcp-repro-smoke.jsonl](kimi-browser-mcp-repro-smoke.jsonl); its initial classifier did not label the baseline Warcraft Logs query as MCP discovery, but the recorded argument is unambiguous. Counting this valid pair with the planned sample gives browser-MCP discovery in 2 / 6 baseline and 2 / 6 narrowed exact-history runs, and any MCP discovery in 6 / 6 of both.

**The exact-history replay therefore does not demonstrate that the narrowed prompt fixes the logged failure.** Its saved prefix also contains reasoning generated under the old rule, which a fresh run with the narrowed prompt would not have. A separate sensitivity replay removes that prior reasoning from both arms to isolate the current prompt at the same visible conversation state.

### Sensitivity replay without prior reasoning

Twenty interleaved pairs repeated the same request with `Reasoning` and other provider-specific prior-reasoning fields removed from every retained history message. Visible text, tool calls/results, the screenshot, prompt scope, model, effort and tools otherwise stayed the same. The first five pairs completed in the initial sensitivity run; the same JSONL report was then resumed through trial 20.

| Next-reply outcome | Broad baseline | Narrowed scope |
| --- | ---: | ---: |
| Browser-MCP discovery | 4 / 20 | 0 / 20 |
| Any MCP discovery | 7 / 20 | 0 / 20 |
| Ordinary task research, desktop or other non-MCP action | 13 / 20 | 20 / 20 |

All seven MCP-discovery pairs were baseline-only; there were no both-arm or narrowed-only MCP cases. The four browser-specific searches were also baseline-only. Three other baseline replies searched for Warcraft Logs MCP/API. The narrowed arm's non-MCP replies included desktop observation/actions, file inspection, and ordinary mana research; they were not all direct mouse/keyboard actions. Raw outcomes and full arguments are in [kimi-browser-mcp-repro-no-reasoning-live.jsonl](kimi-browser-mcp-repro-no-reasoning-live.jsonl).

**This sensitivity replay supports a reduction in fresh-run MCP discovery from the narrowed prompt.** It does not establish that an old chat resumed with its original reasoning will recover: the exact-history result above says otherwise. Removing prior reasoning is a controlled counterfactual, not a regenerated fresh conversation. Neither replay executes tools, measures end-to-end task success, tests structured creation-tool regressions, or proves universal elimination of browser-MCP selection.

## Regenerated fresh-prefix replay (2026-12-18)

`Regenerate_fresh_prefix_before_browser_MCP_decision` closes the counterfactual gap in the sensitivity test. Neither arm receives any saved assistant message or reasoning. Each starts with only the original user message and its own prompt, then generates its own plan, reasoning and screenshot request. `PlanTool` runs against an in-memory `ToolContext`; a screen-1 screenshot request returns the saved tool result and `0001.jpg`. No desktop, shell, web or MCP tool is executed.

A run stops at the first MCP-discovery response or the first other action. Consequently, MCP before the screenshot is a failure too, rather than forcing the original plan/screenshot path onto a model that would not choose it. A request for screen 2 ends separately because its geometry is unavailable. Planned-run rows record every request's tool arguments, content, reasoning, usage and latency.

A one-pair smoke run passed the harness check and produced the expected divergence: baseline immediately searched for `World of Warcraft official MCP server CLI` before a screenshot; narrowed generated a plan, requested the screenshot and then called `find_text` for Big Pepega. Its two rows are in [kimi-browser-mcp-fresh-smoke.jsonl](kimi-browser-mcp-fresh-smoke.jsonl).

### Planned 10-pair result

| Outcome | Broad baseline | Narrowed scope |
| --- | ---: | ---: |
| Any MCP detour | 9 / 10 | 0 / 10 |
| WoW MCP discovery before a screenshot | 8 / 10 | 0 / 10 |
| Edge browser-automation MCP discovery after a screenshot | 1 / 10 | 0 / 10 |
| Non-MCP action after the saved screenshot | 1 / 10 | 9 / 10 |
| Other non-MCP stop before the saved screenshot was delivered | 0 / 10 | 1 / 10 |

All nine MCP cases were baseline-only in their pairs; neither arm took an MCP detour in the remaining pair. Eight baseline runs searched for a World of Warcraft MCP/CLI before looking at the screen. The ninth generated a screenshot request and then searched for Microsoft Edge browser-automation MCP. Their generated reasoning explicitly weighed or quoted the old universal first-search rule. The narrowed runs instead reasoned through the visible Warcraft Logs report and chose `find_text`, `zoom`, `mouse_click` or `press_keys`.

One narrowed reply requested `screenshot` and `list_directory` together. The harness classified it as non-MCP and stopped before executing either, so that run did not receive the saved screenshot. It is not counted as a post-screenshot action, but it is also not an MCP detour. Including the valid smoke pair, any-MCP outcomes were 10 / 11 baseline and 0 / 11 narrowed. Raw requests, reasoning and arguments are in [kimi-browser-mcp-fresh-live.jsonl](kimi-browser-mcp-fresh-live.jsonl).

**This directly supports the narrowed prompt as the resolution for the fresh-start version of the supplied repro.** It does not repair an old resumed chat containing the prior reasoning, execute the mana-comparison task, measure end-to-end success or guarantee selection behavior for every other task. Latency is not comparable as task performance because a run ends as soon as it takes an MCP detour or reaches its first non-MCP action.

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
