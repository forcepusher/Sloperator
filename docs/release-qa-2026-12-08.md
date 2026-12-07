# Release check, 8 December 2026

A pass before 1.6.1, covering the changes since 1.6.0 on `develop`. It includes the complete unit suites,
unused-code and XML-documentation checks, real Qwen runs through the portable app and CLI, and desktop-driven
checks of Settings, running-program tracking and long-chat History. The restart defect found during this pass
was fixed and retested before publication.

## In short

| Check | Result |
|---|---|
| Application suite on the final source | **481 passed**, 0 failed or skipped |
| Core suite on the final source | **1,835 passed**, 57 opt-in skipped, 0 failed (1,892 total) |
| Real Windows process-tracking tests | **3 passed**: ordinary tracking, restart recovery, recycled-pid rejection |
| Unused members and imports | Clean: IDE0051, IDE0052, IDE0060 and IDE0005, **0 of 593 files** changed |
| XML documentation | Whole solution, including Linux: **0 warnings, 0 errors** |
| Portable desktop and CLI builds | Both succeeded; version **1.6.1.0** |
| Desktop Settings, History and kept programs | Passed, including a real app restart |
| CLI help, argument errors and real Qwen task | Passed; exact answer, exit 0, 0 tool errors |
| `git diff --check` | Clean |

No credentials are in the release changes or this report. All desktop and CLI data was under the ignored
`.dev/release-1.6.1` folder. The exact tested executables were copied to that folder with matching hashes.

## Restart defect found and fixed

The first desktop pass verified the new running-program chip, its per-process Stop button, Stop all, and the
Stop/Keep question when leaving a chat. Keeping two Qwen-started PING processes and reopening their chat in the
same run restored the chip. Closing and relaunching Sloperator initially did not.

A native reproduction isolated the cause. After the last handle to a named Windows job was closed, the associated
process remained alive and `IsProcessInJob` still reported a job, but `OpenJobObjectW` failed with error 2. Thus
the original plan of reopening the job by name after an app restart could not work. The existing Unicode P/Invoke
declaration was not the problem.

`ChatJobs` now keeps each live program's pid and UTC start-time ticks in
`SloperatorData/programs/<chat>.programs`, replaced atomically as the chat is inspected. A later run combines
still-valid remembered processes with the current job's processes. A remembered pid whose process start time no
longer matches is ignored, preventing a reused pid from listing an unrelated program. Empty state is removed on
the next lookup. New commands still use job objects, and remembered programs count as present before a new command
when determining what that command left running.

`ChatProgramsTests` now closes the first platform's job handles, proves the PING survives, and finds and stops it
from a fresh platform. Another test gives a live PING a deliberately wrong remembered start time and checks that
it is not listed. All three real Windows tests in that class passed.

The packaged 1.6.1 app then repeated the actual failure scenario:

1. Qwen made one `run_shell` call and started PING pid **123720** with `-n 3600 127.0.0.1`.
2. The chip showed **1 program running · 4 MB** and the state file contained that pid and its start time.
3. Sloperator closed. The old job name returned error 2, while pid 123720 remained alive.
4. After relaunch, History reopened the chat and restored the chip. Its expanded list showed the correct pid,
   full command line and Stop button.
5. **New chat** displayed the correct “left 1 program running (PING), 4 MB” question. **Stop it** ended pid
   123720 and dismissed the question.

## Other desktop and persistence checks

The real portable UI also verified:

- **Updates** is the first section in Settings → General. **Check for updates** reported
  **“Version 1.6.1 · Up to date.”**
- **Text recognition** is the last visible section in Settings → Advanced, with its languages and
  **Add a language** control intact; **Screenshots** remains first.
- Three Qwen-started processes appeared together with their pids, command lines and memory. Stopping one removed
  only that process; **Stop all** ended the other two. A second two-process scenario restored its chip after
  **Keep running** and History in the same run.
- The persistence regression creates 405 tool entries, trims to 400, and preserves the original and later user
  prompts exactly once. A matching isolated 400-entry saved-chat fixture was then opened through the real History
  UI. It displayed the original prompt once, the later prompt once, 200 + 197 folded tool calls, and the final
  response. Leaving the chat kept 400 entries and both prompts exactly once in its JSON.

## CLI checks

The portable CLI printed its complete help and exited 0. An unknown option and an empty task each printed the
appropriate usage error and exited 2; a missing attachment was also checked earlier in the same release pass.
The real quiet Qwen run beside the desktop data completed in 23 seconds with one model call, no tool calls and no
errors, printing only its log path, the exact answer **“CLI 1.6.1 RESTART FIX OK”**, and the completion summary.
The separate `runtime` and `cli-runtime` folders coexist with their own native libraries.

## Cleanup and portable candidates

The final unused-code/import command was:

```sh
dotnet format Sloperator.slnx analyzers --no-restore --verify-no-changes \
  --diagnostics IDE0051 IDE0052 IDE0060 IDE0005 --severity info --verbosity detailed
```

It formatted 0 of 593 files. The final solution documentation build used `GenerateDocumentationFile=true`, with
the project's broad pre-existing CS1591 and CS1573 suppressions, and completed with 0 warnings and 0 errors.
Both `scripts/publish.ps1` and `scripts/publish.ps1 -Cli` completed without compiler or trim warnings. An earlier
publish in this pass repeated the known NU1903 advisory for the temporary packaging tool's
`Microsoft.DotNet.ILCompiler` 10.0.13 (`GHSA-p3jp-9v83-76w9`); no package dependency changed.

These are the exact **locally tested candidate binaries**, not the GitHub Actions attachments:

| File | Bytes | File version | SHA-256 |
|---|---:|---|---|
| `Sloperator.exe` | 31,031,942 | 1.6.1.0 | `AF3137C67D6FC6954409981B4D750A79B229E23254FDAF21FC20D733831C8194` |
| `sloperator-cli.exe` | 25,871,489 | 1.6.1.0 | `B0D9011855F88E2BF99132A11EB290712CBCB502F7644010AB001CA47DF88DE2` |

Their product versions were `1.6.1+1b9784c06874614e04b2b6c0f7a41971b2a15d8b`, with the release edits and
restart fix still uncommitted. The release workflow builds from the published release commit instead; its
`Sloperator.exe` is attached by the workflow and is checked there rather than replaced with either local file.

## Not covered here

This was a Windows-focused pass over 1.6.0…1.6.1, not a repeat of the 1.6.0 four-provider media and Unity 2048
runs. WSL/Linux was unavailable, so the Linux OOM isolation and KDE pixel-precision changes have their automated
regression and solution-build coverage but no new Linux desktop run. The 57 default-suite skips are opt-in tests
whose external programs, fixtures, credentials or multi-monitor setup were not supplied in this pass.
