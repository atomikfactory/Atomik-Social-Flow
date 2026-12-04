# Diagnostics

Two related but distinct things live under this name: the **diagnostics page** (a developer/debug
UI you drive by hand) and the **automatic failure bundle** (written by the workflow engine itself
whenever a step fails). Both talk to the phone only through the same `IAdbClient` everything else
uses — there is no separate "diagnostics protocol".

## Privacy warning: this shows the phone

Everything captured here — screenshots, UI hierarchy dumps, the current activity, workflow state
— comes from **your actual phone at that moment**: your YouTube account name and avatar, video
thumbnails, whatever was on screen. Nothing leaves your machine on its own (this is a local-only
app, see the README), but the moment you attach a bundle to a GitHub issue or share it with
someone else, you are sharing that content. Review and redact before you do.

## 1. The diagnostics page

Backed by `DiagnosticsViewModel` (`src/AtomikSocialFlow.Presentation/DiagnosticsViewModel.cs`),
every command targets the currently selected device serial and shows its result inline:

| Action | What it does | Backing call |
|---|---|---|
| Take screenshot | Captures a PNG of the current screen | `IAdbClient.TakeScreenshotAsync` |
| Dump hierarchy | Captures and flattens the UI tree into a table (class, resource-id, text, content-desc, bounds, clickable) | `IAdbClient.DumpUiHierarchyAsync` |
| Show current activity | Displays the resumed Android activity string | `IAdbClient.GetCurrentActivityAsync` |
| Test tap | Sends a tap at an X/Y you type in | `IAdbClient.SendTapAsync` |
| Test swipe | Sends a swipe between two X/Y points | `IAdbClient.SendSwipeAsync` |
| Test text | Sends typed text to whatever field is focused | `IAdbClient.SendTextAsync` |
| Launch YouTube | Launches `com.google.android.youtube` from a cold or backgrounded state | `IAdbClient.LaunchActivityAsync` |
| Record fixture | Captures `hierarchy.xml` + `screenshot.png` + `activity.txt` under a screen name you type, versioned by YouTube's own `versionName` | `IFixtureRecorder.RecordAsync` (`FixtureRecorder` in `src/AtomikSocialFlow.Infrastructure/Diagnostics/FixtureRecorder.cs`) |
| Test transfer | Pushes a local file through the same `IVideoTransferService` the real workflow uses, as a smoke test independent of a full "Prepare Short" run | `IVideoTransferService.TransferAsync` |

"Record fixture" writes to
`<targetRootFolder>\<youtube-versionName>\<ScreenName>\{hierarchy.xml, screenshot.png,
activity.txt}` — the same three-file shape the automatic failure bundle uses, minus the
workflow-state/summary/log files that only make sense for a failure. This is the same operation
`tools/record-fixture.ps1` performs from the command line without needing the app running at all;
see `docs/updating-selectors.md` for what to do with a recorded fixture afterward.

None of these commands are gated behind the workflow engine — they talk to the device directly,
which is exactly why this page exists: to debug or extend the automation without running a full
"Prepare Short" workflow each time.

## 2. The automatic failure bundle

Whenever any `IWorkflowStep` reports `Failed`, `PrepareShortWorkflow.FailAsync`
(`src/AtomikSocialFlow.Application/PrepareShortWorkflow.cs`) calls `IDiagnosticsCollector
.CaptureAsync` **before** the failure is reported to the caller, so the bundle reflects the exact
moment things went wrong, not some time later. The concrete implementation,
`DiagnosticsBundleWriter` (`src/AtomikSocialFlow.Infrastructure/Diagnostics/
DiagnosticsBundleWriter.cs`), writes to:

```
%LOCALAPPDATA%\AtomikSocialFlow\diagnostics\<yyyyMMdd-HHmmss>-<Step>\
  screenshot.png         current screen, from IAdbClient.TakeScreenshotAsync
  hierarchy.xml           current UI dump, from IAdbClient.DumpUiHierarchyAsync
  activity.txt             resumed activity string, from IAdbClient.GetCurrentActivityAsync
  workflow-state.json      run id, failing step, device serial, failure reason, and the latest
                           persisted WorkflowSnapshot (if any)
  adb-log.txt              recent log lines from the in-memory ring buffer (command arguments,
                           durations, exit codes — never command *output*; see docs/adb-setup.md)
  summary.md               human-readable index of what succeeded/failed to capture
```

`adb-log.txt` is fed by the same pipeline as the file log under `logs\` (`docs/configuration.md`),
which runs at `Debug` by default — so it normally shows the step-by-step `adb` trace leading up to
the failure, not just the one line that finally went wrong. If the file log itself couldn't be
opened for this run (a previous session's file sink still closing, an antivirus scan, ...),
`adb-log.txt` will contain a line saying so and naming the fallback file `logs\` actually used
instead, since the ring buffer records that regardless of what happened to the file sink.

Every individual capture is independently fault-tolerant: if the device disconnected mid-failure,
`screenshot.png`/`hierarchy.xml`/`activity.txt` simply won't exist and `summary.md` will say so
(`[FAILED] screenshot.png: no device connected`) — `CaptureAsync` itself is designed to never
throw, so a diagnostics failure never masks or replaces the original workflow failure. The
`WorkflowError` surfaced to the UI carries this folder's path (`DiagnosticsPath`), and the UI
links to it directly.

### Reading `summary.md` and `hierarchy.xml`

`summary.md` is the fastest way to see what's actually in the bundle — start there. It lists the
run id, the step that failed, the device serial, the UTC timestamp, the failure reason, and one
line per capture (`[ok]` or `[FAILED]: <reason>`). If a capture failed, don't expect the
corresponding file to exist.

`hierarchy.xml` is the raw UIAutomator dump — the same format the fixture files under
`tests/Fixtures/youtube/<version>/<Screen>/` use. To find what selector should have matched (or
what unexpectedly did), grep it the same way `docs/updating-selectors.md` §2 describes:

```bash
grep -o 'resource-id="[^"]*"' hierarchy.xml | sort -u
grep -o 'content-desc="[^"]*"' hierarchy.xml | sort -u
```

Cross-reference against `activity.txt` (which Android activity was actually resumed) and
`workflow-state.json` (which `WorkflowState`/step the engine thought it was in) to see whether the
automation was even looking at the screen it expected.

## 3. Attaching a redacted bundle to a "YouTube UI changed" issue

The `.github/ISSUE_TEMPLATE/youtube_ui_changed.yml` template asks for exactly what a contributor
needs to fix a broken selector without owning the same device or account: the YouTube version,
Android version/SDK, device model, which workflow step failed, what happened instead, the
`hierarchy.xml` contents pasted inline, and (optionally but very helpfully) a **redacted**
screenshot. Before attaching anything from a diagnostics folder to that issue (or any public
issue, PR, or discussion):

1. **Never attach the folder as-is.** Open each file first.
2. **`hierarchy.xml` and `activity.txt`** are structural UI data (element classes, resource-ids,
   bounds, the resumed activity name) and don't usually need redaction — but skim them anyway:
   if you typed a real title/description during the run that ended up in an `EditText`'s `text`
   attribute, and you don't want that text public, redact that specific value before pasting.
3. **`screenshot.png`** is the one that actually shows your phone: crop or blur your account
   name/avatar, any video thumbnails, and anything else on screen you don't want public, before
   attaching it. If you can't redact it adequately, don't attach it — `hierarchy.xml` alone is
   usually enough for a contributor to fix a selector.
4. **`workflow-state.json`** may contain your `PublishMetadata` (title/description) and file
   paths from your machine — check it before pasting if it isn't obviously already covered by
   step 2's `EditText` check.
5. **`adb-log.txt`** logs command arguments/durations/exit codes only, never command output, so it
   is generally safe to attach as-is — but it's still local data, so a quick skim costs nothing.

This mirrors `SECURITY.md`'s stronger version of the same rule for anything shared with
maintainers through a private channel, and the README's privacy section. If in doubt, share less:
a contributor fixing a selector almost always only needs `hierarchy.xml` and the workflow step
name.
