# Release check, 18 December 2026

A pass before 1.6.2, covering the narrowed MCP-first prompt rule since 1.6.1. It includes the complete
application and core unit suites, unused-code and XML-documentation checks, portable desktop and CLI builds,
and the controlled Kimi K3.1 Pro fresh-start replay completed for this change.

## In short

| Check | Result |
|---|---|
| Application suite | **482 passed**, 0 failed or skipped |
| Core suite | **1,836 passed**, 60 opt-in skipped, 0 failed (1,896 total) |
| Unused members and imports | Clean: IDE0051, IDE0052, IDE0060 and IDE0005, **0 of 594 files** changed |
| XML documentation | Whole solution, including Linux: **0 warnings, 0 errors** |
| Portable desktop and CLI builds | Both succeeded; file version **1.6.2.0** |
| CLI help smoke test | Completed successfully, exit 0 |
| `git diff --check` | Clean |

No credentials or settings are in the release-preparation changes. The release candidates and temporary
packaging files are under the ignored `publish` and `.dev/release-1.6.2` folders.

## Behavioral evidence

The production change narrows mandatory MCP-first discovery to structured project authoring and automation
in extensible creation tools such as Unity, Blender and Unreal. Ordinary visible-GUI tasks fall through to
the existing screenshot-first guidance. It adds no browser-specific prohibition.

The regenerated fresh-prefix replay starts each arm with only the original saved user request. Each model
run generates its own reasoning, plan and screenshot request; no desktop, shell, web or MCP tool is executed.
The planned ten-pair result was:

| Outcome | Broad baseline | Narrowed scope |
| --- | ---: | ---: |
| Any MCP detour | 9 / 10 | 0 / 10 |
| WoW MCP discovery before a screenshot | 8 / 10 | 0 / 10 |
| Browser-automation MCP discovery after a screenshot | 1 / 10 | 0 / 10 |
| Non-MCP action after the saved screenshot | 1 / 10 | 9 / 10 |
| Other non-MCP stop before the saved screenshot | 0 / 10 | 1 / 10 |

Including the valid one-pair smoke run, any-MCP outcomes were **10 / 11 baseline and 0 / 11 narrowed**. The
full method, raw requests and limitations are in `docs/research/kimi-browser-tool-selection.md` and its
`kimi-browser-mcp-fresh-*.jsonl` reports. No additional live-model benchmark was run during release chores.

This resolves the fresh-start selection issue in the supplied repro. Exact replay retaining reasoning from
the old prompt remained 5 / 5 for MCP discovery in both arms, so the change does not repair old resumed
chats. The replay measures selection rather than end-to-end task completion and is not a universal guarantee
for other tasks.

## Final checks and portable candidates

The final analyzer command was:

```sh
dotnet format Sloperator.slnx analyzers --no-restore --verify-no-changes \
  --diagnostics IDE0051 IDE0052 IDE0060 IDE0005 --severity info --verbosity detailed
```

The final documentation build used `GenerateDocumentationFile=true` and `NoWarn=CS1591%3BCS1573`, suppressing
only the project's pre-existing missing/incomplete XML comments. It completed with 0 warnings and 0 errors.

Both portable targets completed their normal two-stage single-file publish, including full trimming, native
runtime packing and compression, without compiler or trim warnings. The local NuGet `path1` failure prevented
the standard publish scripts' implicit restore, so application publish commands used `--no-restore` with the
already-cached packages. The dependency-free `pack-runtime.cs` helper was compiled directly with the installed
SDK and framework references. No dependency or release-script source changed.

| File | Bytes | File version | SHA-256 |
|---|---:|---|---|
| `Sloperator.exe` | 31,032,454 | 1.6.2.0 | `74A776CC865FC27C231F2A39B63893AA40430635D52899CD7503D10FD210BE25` |
| `sloperator-cli.exe` | 25,871,489 | 1.6.2.0 | `933CE6D22A033010CB95F309C0E2201EB0E51F693979378FA24E69A1C2D22D24` |

Their product versions were `1.6.2+6fef9a7acf9f637a9215ea4063f2f10fd5280a6f`, with the release edits still
uncommitted. These are locally tested candidates, not the GitHub Actions attachments; the release workflow
builds from the published release commit.

## Not covered here

This was a Windows-focused release pass over 1.6.1…1.6.2. The 60 default-suite skips are opt-in tests whose
external programs, fixtures, credentials or multi-monitor setup were not supplied. No new desktop UI, Linux
desktop or end-to-end agent task run was needed for this prompt-only change; those remain outside this pass.
