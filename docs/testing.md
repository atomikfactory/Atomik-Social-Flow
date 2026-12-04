# Testing

How the test suites are organised, how to run them, the coverage numbers, and the results of the
publish-safety mutation check. See `docs/plan/05-test-plan.md` for the original TDD plan and
`docs/traceability.md` for which test(s) cover each acceptance criterion in
`docs/plan/04-acceptance-criteria.md`.

## Suite layout

| Project | Covers | Needs a device? |
|---|---|---|
| `AtomikSocialFlow.Domain.Tests` | Value objects, `VideoValidator`, `WorkflowStateMachine` | No |
| `AtomikSocialFlow.Application.Tests` | `PrepareShortWorkflow` (including `SaveDraftStep`/FR-13 and the `RestrictsVisibility`/FR-14 gate), `PrepareBatchWorkflow`, use cases, publish-safety (interface reflection + state machine) | No |
| `AtomikSocialFlow.Infrastructure.Tests` | `JsonStore<T>`/catalog/settings/workflow-state persistence, diagnostics bundle + fixture writers, logging/redaction, video probes | No (WinRT probe test needs a committed sample clip, no device) |
| `AtomikSocialFlow.Infrastructure.Adb.Tests` | `AdbClient`, parsers (device list, UI hierarchy, current activity, push progress, MediaStore rows, track-devices frames), shell quoting/text escaping, `AdbDeviceService`, `AdbVideoTransferService` | No (all against `FakeProcessRunner`/`FakeAdbClient`) |
| `AtomikSocialFlow.Platforms.Android.Tests` | Selector catalog/resolver, `ScreenDetector`, `UiDriver` (including the forbidden-selector guard, `DragAsync`, `CaptureRawScreenshotAsync`/`ReadPixelAsync`, `SetSliderFractionAsync`) | No |
| `AtomikSocialFlow.Platforms.Android.YouTube.Tests` | `YouTubeAndroidAutomation` steps (including the Private-visibility read-back and `SaveDraftAsync`), music matcher, audio mixer, screen-fixture detection (`tests/Fixtures/youtube/`), the YouTube-assembly publish-safety reflection test | No (fixture-driven) |
| `AtomikSocialFlow.Platforms.Android.Instagram.Tests` | `InstagramAndroidAutomation` steps, music matcher, drag-based audio mixer, screen-fixture detection (`tests/Fixtures/instagram/`), the Instagram-assembly publish-safety reflection test | No (fixture-driven) |
| `AtomikSocialFlow.Platforms.Android.TikTok.Tests` | `TikTokAndroidAutomation` steps (including the visibility-row read-back for logging only — TikTok defaults to "Everyone" and never opens the "Who can view this post" sheet, plan 11 D6 — and `SaveDraftAsync`), music matcher, screenshot-pixel-scan audio mixer (`TikTokSliderPixelScannerTests`), screen-fixture detection (`tests/Fixtures/tiktok/`), the TikTok-assembly publish-safety reflection test | No (fixture-driven) |
| `AtomikSocialFlow.Presentation.Tests` | View models (device, video, music, metadata, audio, settings, diagnostics, workflow, platform selection) | No |
| `AtomikSocialFlow.Integration.Tests` | Real `adb.exe` on the host (locate, `adb version`, list devices, timeout-kills `adb wait-for-device`) | No (no device; talks to the real adb binary only) |
| `AtomikSocialFlow.Hardware.Tests` | Real-device ADB behaviour, the full YouTube automation, and the guided end-to-end "prepare a Short" run | **Yes** |
| `AtomikSocialFlow.Testing` | Shared fakes (`FakeAdbClient`, `FakeProcessRunner`, `FakePlatformAutomation`, `FakeVideoTransferService`, ...) used by every project above; not a test project itself | No |

## Running the suites

Always **build once, then test with `--no-build`** — this repo's test projects are large enough
(WinUI/App in particular) that letting `dotnet test` rebuild on every invocation wastes minutes.
There is no CI; this is the same sequence to run locally before calling anything done (see
`CONTRIBUTING.md` "Releasing" and the verification gates in `docs/hardware-test-log.md`).

```powershell
dotnet build AtomikSocialFlow.slnx -nologo -v q
dotnet test AtomikSocialFlow.slnx --no-build -- --filter-not-trait "Category=Hardware"
```

Omitting the trait filter also runs `AtomikSocialFlow.Hardware.Tests`, but every test in that
project self-skips (via `Assert.Skip`) unless the hardware environment variables below are set, so
it is harmless to leave the filter off — the filter is mainly there to avoid Microsoft.Testing
.Platform's "matched zero tests" exit code 8 from a project that only contains skippable tests
(pass `--ignore-exit-code 8` if you omit the filter and hit this).

To run a single project or filter to one test class/method:

```powershell
dotnet build AtomikSocialFlow.slnx -nologo -v q
dotnet test tests/AtomikSocialFlow.Application.Tests --no-build
dotnet test tests/AtomikSocialFlow.Application.Tests --no-build -- --filter-class "*PublishSafety*"
```

`dotnet format AtomikSocialFlow.slnx --verify-no-changes` (AC-Q1) checks formatting without
rewriting anything; run plain `dotnet format AtomikSocialFlow.slnx` to fix violations.

### Hardware tests

Set these environment variables and attach an authorized, unlocked device before running the
suite without the `Category=Hardware` exclusion filter:

| Variable | Required | Meaning |
|---|---|---|
| `ASF_HARDWARE` | Yes (`=1`) | Master switch; every hardware test calls `Assert.Skip` unless this is exactly `"1"`. |
| `ASF_HARDWARE_SERIAL` | No | Targets a specific device's serial when more than one is attached; defaults to the sole attached device. |
| `ASF_HARDWARE_VIDEO` | Only for the end-to-end and gallery-order tests | Local path to a short (a few seconds), portrait `.mp4` used by `EndToEndPrepareShortHardwareTests` and `GalleryOrderHardwareTests` (which pushes a copy backdated 7 days and checks YouTube's gallery shows it without scrolling; it never discards a draft, so it is safe on a personal phone); both self-skip if the file does not exist. |
| `ASF_HARDWARE_PLATFORM` | Only for `PlatformRunHardwareTests` | `YouTube`, `TikTok` or `Instagram`: runs that platform's whole prepare flow on the phone and requires `ReadyForReview` with no manual action. |
| `ASF_HARDWARE_LOG` | No | A file for every log line (Debug and up) and progress event of `PlatformRunHardwareTests`; the final screen dump and screenshot are saved next to it (`<name>-end.xml/png`). |
| `ASF_HARDWARE_METADATA` | No | A UTF-8 JSON file `{"title": ..., "description": ...}` to replay real text (line breaks, em dashes, emoji). Caption-only platforms get the description, as the Prepare page does. |
| `ASF_HARDWARE_TRACK` | No | `Artist\|Title` for `PlatformRunHardwareTests` (default `Atomik Circus\|Godzilla`). |
| `ASF_HARDWARE_DISCARD` | No | `1` lets `PlatformRunHardwareTests` discard leftover drafts and edit sessions. Leave it unset on a personal phone: the production policy stops and asks. |
| `ASF_HARDWARE_FAIL_MUSIC` | No | `1` wraps the configured platform's automation in a test-only decorator (`MusicFailureInjectingAutomation`) whose `SelectMusicAsync` always fails, so `PlatformRunHardwareTests` exercises the engine's music-failure-skips-to-caption path (docs/plan/11-music-failure-continues.md) on the real phone. On TikTok it first taps the editor's sound button and waits for the sound sheet to show (reproducing the real 2026-09-28 failure, where TikTok auto-applies a sound) before failing; other platforms fail immediately. The run must still reach `ReadyForReview` with no manual action, with exactly one "Music not added on" warning. |

```powershell
$env:ASF_HARDWARE = "1"
$env:ASF_HARDWARE_VIDEO = "C:\clips\asf-hardware-6s.mp4"
dotnet test tests/AtomikSocialFlow.Hardware.Tests --no-build
```

Hardware tests never publish: the end-to-end test stops at `ReadyForReview` and requires the
tester to back out manually, matching the "never tap Publish" rule enforced everywhere else. Record
every real-device run in `docs/hardware-test-log.md` (device, app/OS versions, pass/fail, root
cause and fix for anything that failed) — see that file for the existing Pixel 8 log.

### UI end-to-end tests

Besides `ASF_UI_APP`, `ASF_UI_VIDEO`, `ASF_UI_RUN_WORKFLOW` and `ASF_UI_TRACK_ARTIST`/`ASF_UI_TRACK_TITLE`, the UI test takes `ASF_UI_PLATFORMS` (comma-separated chips; with more than one the run is a batch and the test presses Continue on each "Ready for review" bar), `ASF_UI_TITLE` and `ASF_UI_DESCRIPTION_FILE` (a UTF-8 file typed into the real description box, so the WinUI `\r` line breaks and non-ASCII text are exercised).

`tests/AtomikSocialFlow.Ui.Tests` drives the **built application** (published folder or installed
copy, never a project reference) through Windows UI Automation (FlaUI), exactly as a user would:
launch with a video on the command line, **confirm the platform picker's YouTube chip and the
"Stop at review" finish choice** (`PlatformChip_YouTube`, `FinishStopAtReview` — both default,
selecting the chip defensively in case a previous run left a different one checked), wait for the
phone to show as connected, check the preview really plays and pauses, add a track through the "Add
track…" flyout, enter a title and description, check the Prepare button becomes enabled (or, with no
phone, that it stays disabled and names the device as the blocker), and optionally click Prepare and
wait for the "Ready for review" bar while the automation drives YouTube on the phone. It exists
because the first end-user install exposed three defects that the unit suite could not see (a
published build that crashed before managed code ran, view models updating bound state off the UI
thread, a device picker whose selection never connected). Tagged `[Trait("Category", "Ui")]`,
skipped unless opted in. The test drives YouTube specifically and does not yet exercise the
Instagram/TikTok chips, the Save-draft finish, or a multi-platform batch run — there is no
`ASF_UI_PLATFORM`/`ASF_UI_FINISH`-style opt-in for any of those today:

| Variable | Meaning |
|---|---|
| `ASF_UI=1` | Opt-in switch. |
| `ASF_UI_APP=<path>` | `AtomikSocialFlow.App.exe` to drive. Default: the per-user install under `%LOCALAPPDATA%\Programs\Atomik Social Flow\`. Point it at `artifacts/publish/win-x64/` to test a fresh publish. |
| `ASF_UI_VIDEO=<mp4>` | The clip to pre-select (portrait, a few seconds). Skipped without it. |
| `ASF_HARDWARE=1` | A phone is attached: the test then requires "Connected" and an enabled Prepare button. |
| `ASF_UI_RUN_WORKFLOW=1` | Also click Prepare and wait up to 6 minutes for "Ready for review" (needs `ASF_HARDWARE=1`, an unlocked phone, and a track YouTube can find). |
| `ASF_UI_TRACK_ARTIST` / `ASF_UI_TRACK_TITLE` | The track added through the flyout; default "Atomik Circus" / "Crowd Noise" (found in YouTube's sound search during the UI survey). |
| `ASF_UI_SCREENSHOTS=<folder>` | Also save a screenshot of the app window at each milestone and on every page of the top navigation (`01-prepare-launch.png` … `08-settings.png`), for visual review and README pictures. |

The app is launched with `ASF_DATA_ROOT` set to a fresh temporary folder, so the tester's own
settings, catalog and logs are never touched (see `docs/configuration.md`). On failure the test
saves a screenshot of the window and the app's log under `UiTestArtifacts/` next to the test
binary and prints that path. Element lookup is by `AutomationProperties.AutomationId`; the ids
set in `PreparePage.xaml` (and the other pages) are the contract, rename them in both places.

```powershell
$env:ASF_UI = "1"
$env:ASF_UI_APP = "artifacts\publish\win-x64\AtomikSocialFlow.App.exe"   # or leave unset for the installed app
$env:ASF_UI_VIDEO = "C:\path\to\clip.mp4"
$env:ASF_HARDWARE = "1"                 # phone attached
$env:ASF_UI_RUN_WORKFLOW = "1"          # drive the whole flow to the review screen
dotnet build tests/AtomikSocialFlow.Ui.Tests -c Release
dotnet test tests/AtomikSocialFlow.Ui.Tests --no-build -c Release
```

Run it after `tools/build-installer.ps1` and `tools/test-installer.ps1`, before declaring a build
done: the installer smoke test proves the app starts; this proves the app works.### Flaky-test policy

- A test that fails intermittently is a bug in the test (or in what it exercises), not something to
  retry past. `[Retry]`/re-run-until-green attributes are not used in this repo.
- Timing-sensitive assertions must synchronize explicitly (a `SemaphoreSlim`/gate, `FakeClock`, or
  awaiting a specific event) rather than `Task.Delay` + hope; see
  `PrepareShortWorkflowTests.CancelAsync_DuringTransfer_StopsAndSetsCancelled` for the pattern
  (`FakeVideoTransferService.ContinueGate` + a "step reported" signal instead of a race).
  `AdbProcessRunnerTests`' timeout/cancellation tests assert an upper bound on elapsed wall-clock
  time (`ShouldBeLessThan(TimeSpan.FromSeconds(10))`) rather than an exact duration, since exact
  process-kill timing is inherently a little noisy.
- Before merging a suspiciously-timing-dependent test, run its project a few times locally
  (`for ($i=0; $i -lt 5; $i++) { dotnet test <project> --no-build }`) rather than once.
- A6 ran the full non-hardware suite three consecutive times on 2026-09-21 after adding the gap
  tests below: **496/496, then 512/512 (rebuilt to pick up A5's concurrent changes), then a further
  527/527 after the coverage-driven gap tests — 0 failures, 0 flakes observed** across all three
  runs. If a test is later found to be flaky, fix or delete it rather than suppressing it; if it
  cannot be fixed immediately, mark it `[Fact(Skip = "FLAKY: <reason> — reported to orchestrator")]`
  and report it the same way as a bug (see "Bugs found" below).

## Publish-safety mutation check

Three independent layers are meant to make an automated publish structurally hard to introduce:

1. **Interface reflection** (`AtomikSocialFlow.Application.Tests.PublishSafetyTests
   .IMobilePlatformAutomation_Members_NoneNameContainsPublishPostSubmitOrUpload`) — no public member
   of `IMobilePlatformAutomation` may match `/publish|post|submit|upload/i`.
2. **YouTube-assembly reflection** (`AtomikSocialFlow.Platforms.Android.YouTube.Tests
   .PublishSafetyReflectionTests.PublicSurface_NeverNamesAPublishAction`) — no public type or
   member declared in `AtomikSocialFlow.Platforms.Android` or `...Android.YouTube` may match
   `/publish|post|submit|upload(?!Details|Activity|Intent)/i` (an explicit allow-list covers the one
   legitimate exception, the `DetailsUploadButton` selector-name constant, which is YouTube's own UI
   vocabulary used only for read-only detection).
3. **State-machine assertion** (`WorkflowStateMachineTests.Next_OnlyUserMarkedPublishedReachesManualPublish`
   / `Next_NoTriggerReachesManualPublishExceptUserMarkedPublished`, mirrored in
   `PublishSafetyTests.WorkflowStateMachine_OnlyUserMarkedPublishedReachesManualPublish`) — for every
   `(state, trigger)` pair, reaching `WorkflowState.ManualPublish` is only possible via the
   `UserMarkedPublished` trigger, which nothing in `PrepareShortWorkflow` ever raises automatically.

Per `docs/plan/05-test-plan.md` §5, this needs a one-off manual mutation to prove layer 1 actually
fails closed. On 2026-09-21, A6 performed it:

1. Added a **default-interface method** to `IMobilePlatformAutomation`:
   ```csharp
   Task PublishAsync(PlatformSession session, CancellationToken cancellationToken) => Task.CompletedTask;
   ```
   (a default body was used so every existing implementation, including `FakePlatformAutomation`
   and `YouTubeAndroidAutomation`, still compiled without modification — the point of the exercise
   is to check the *tests*, not to also hand-edit every implementer.)
2. `dotnet build AtomikSocialFlow.slnx` — **succeeded** (0 errors), as expected: nothing about a new
   default-interface member is a compile error.
3. Ran the two reflection-test projects:
   - `AtomikSocialFlow.Application.Tests` (filtered to `*PublishSafety*`): **1 of 2 tests failed** —
     `IMobilePlatformAutomation_Members_NoneNameContainsPublishPostSubmitOrUpload` failed with
     `Member 'PublishAsync' must not resemble a publish action.` This is exactly the intended catch.
   - `AtomikSocialFlow.Platforms.Android.YouTube.Tests` (filtered to
     `*PublishSafetyReflectionTests*`): **2 of 2 tests still passed** — expected, since that
     reflection test only scans the two YouTube-platform assemblies, not
     `AtomikSocialFlow.Application` where the mutated interface lives. This is a real gap in that
     layer's *reach*, not a bug: it is a second, independent line of defense for a different
     assembly boundary (an implementation adding its own `PublishAsync`-shaped member), not a
     backstop for the interface itself.
   - Full `AtomikSocialFlow.Application.Tests` run: **44 of 45 tests passed**, the one failure being
     the reflection test above; `AtomikSocialFlow.Domain.Tests` (all 90 tests, including the
     state-machine assertions): **all passed**, confirming the state-machine layer is orthogonal —
     it did not need to (and could not) react to an interface-only mutation.
4. **Reverted** the mutation completely (removed the added member; verified by re-reading the file)
   and rebuilt (`dotnet build AtomikSocialFlow.slnx` — succeeded, 0 warnings/errors) to confirm the
   tree was left exactly as found.

**Conclusion:** layer 1 fails closed as designed. Layers 2 and 3 are complementary (different
assemblies / different kind of mutation) rather than redundant with layer 1, which is by design —
see `docs/plan/03-domain-and-interfaces.md`'s reasoning for defense in depth. A grep across the
whole `src/` tree for taps on selectors named `*upload*`/`*publish*`/`*saveDraft*`
(`grep -rniE "upload|publish|savedraft" src`) found exactly two such selectors —
`details.uploadButton` and `details.saveDraftButton` in
`src/AtomikSocialFlow.Platforms.Android.YouTube/Selectors/youtube.selectors.json` — both declared
`"forbidden": true`, and `UiDriver.TapAsync` (`src/AtomikSocialFlow.Platforms.Android/UiDriver.cs`)
throws `ForbiddenActionException` for a forbidden selector *before* it dumps the UI or sends any ADB
command. `UploadDetailsScreen` (`src/AtomikSocialFlow.Platforms.Android.YouTube/PageObjects
/UploadDetailsScreen.cs`) only ever calls `ResolveUploadDetailsButtonAsync` (read-only resolution,
never a tap) against `details.uploadButton`; nothing in `src/` resolves or taps
`details.saveDraftButton` at all. No other upload/publish/save-draft-named selector or tap exists
anywhere outside this recognition code.

## Coverage

Generated locally with:

```powershell
dotnet build AtomikSocialFlow.slnx -nologo -v q
dotnet test AtomikSocialFlow.slnx --no-build -- --filter-not-trait "Category=Hardware" --coverage --coverage-output-format cobertura --ignore-exit-code 8
```

Microsoft.Testing.Platform's coverage collector (`Microsoft.Testing.Extensions.CodeCoverage`)
writes one Cobertura XML per test project to `TestResults/`. Because several test projects
exercise the same production assembly (e.g. `AtomikSocialFlow.Domain.dll` is loaded by
`Domain.Tests` and by every other unit-test project that references it transitively), a given
source line's hit count differs between reports; the numbers below merge all reports first
(maximum hit count per source line across every report), matching what `tools/check-coverage
-thresholds.ps1` does for the CI gate. Numbers as of 2026-09-21, after A6's gap tests:

| Assembly | Lines | Covered | Line rate |
|---|---:|---:|---:|
| `AtomikSocialFlow.Domain` | 325 | 303 | **93.23%** |
| `AtomikSocialFlow.Application` | 544 | 492 | **90.44%** |
| `AtomikSocialFlow.Infrastructure` | 1000 | 854 | 85.40% |
| `AtomikSocialFlow.Infrastructure.Adb` | 2926 | 2230 | 76.21% |
| `AtomikSocialFlow.Platforms.Android` | 661 | 487 | 73.68% |
| `AtomikSocialFlow.Platforms.Android.YouTube` | 667 | 472 | 70.76% |
| `AtomikSocialFlow.Presentation` | 658 | 564 | 85.71% |
| `AtomikSocialFlow.Testing` (fakes) | 503 | 450 | 89.46% |
| **Total** | **7284** | **5852** | **80.34%** |

Before A6's additions, `AtomikSocialFlow.Application` was at 83.09% (below the 85% gate); the gap
tests below (see "Gap tests added") closed the largest holes — `AudioConfigurationStep.VerifyAsync`
and `MusicSelectionStep.VerifyAsync`'s resume-time re-verification branches, `MetadataEntryStep`'s
`PartiallyEntered`/`NotReady` branches, and `ResumeWorkflowUseCase`'s not-paused/unregistered
-platform/device-lost branches had no test coverage at all before this pass.

### CI threshold gate

`tools/check-coverage-thresholds.ps1` (A6) enforces AC-Q2's "Domain/Application >= 85%" gate in CI:
it merges every `TestResults/*.cobertura.xml` the same way as above (keyed by source file + line
number, taking the max hit count per line across reports, to avoid double-counting or
under-counting lines exercised by more than one test project) and fails the step if either gated
package's merged line rate is below the threshold (default 85%, overridable via `-Threshold`).
Run it locally after the coverage test step, in the same `-- --coverage --coverage-output-format
cobertura` run described above; there is no CI to wire it into.

`Infrastructure.Adb`, `Platforms.Android`, and `Platforms.Android.YouTube` are **not** gated yet:
their line rates (76%, 74%, 71%) reflect large amounts of ADB/UI-automation glue code that is
either hardware-only in practice (real `uiautomator`/`adb` output shapes beyond what fixtures
capture) or defensive branches for device states that are hard to construct as unit-test fixtures.
Raising those three to a real threshold is future work, not something to force by padding tests for
the sake of a number; **TODO(A6 or a follow-up agent): once those three stabilize, propose gating
them too (a lower threshold, e.g. 65-70%, may be more honest than 85% given the hardware-facing
surface).**

## Assertion-quality review: `AtomikSocialFlow.Infrastructure.Adb.Tests`

A2 reported writing tests alongside code rather than strictly test-first. Reviewed every file in
`tests/AtomikSocialFlow.Infrastructure.Adb.Tests` for tautologies, assertions that cannot fail, and
missing negative cases. Overall verdict: **solid** — extensive negative-path coverage (device
lost/unauthorized/offline/no-permissions, malformed XML, UI-not-idle without retry storms, timeout
vs. cancellation vs. non-zero-exit distinguished, non-ASCII text rejected before any process runs),
plus two FsCheck property tests (`ShellCommandRendererTests
.RenderCommandLine_RoundTripsThroughReferenceTokenizer`,
`AdbTextEscaperTests.Escape_ThenUnescape_RoundTripsForPrintableAsciiWithoutNewline`) that a
hand-written example table would likely have missed edge cases for. No literal tautologies (e.g. an
assertion comparing a value to itself) were found.

Two real gaps found and closed with cheap negative/edge tests (A6, in this pass):

- `tests/AtomikSocialFlow.Infrastructure.Adb.Tests/MediaStoreCommandsTests.cs` — `ParseRows` was
  only ever exercised with exactly zero or one row; a stale duplicate MediaStore entry legitimately
  produces more than one row for the same query. Added
  `ParseRows_MultipleRows_ExtractsEachInOrder` and `ParseRows_WhitespaceOnly_ReturnsEmpty`.
- (Domain, not Adb, but the same class of gap) `tests/AtomikSocialFlow.Domain.Tests
  /VideoAssetTests.cs`'s `VideoValidatorTests` asserted the *existence* of the `FileTooLarge` /
  `TooSmall` warnings well past their limits but never at the boundary. Added
  `Validate_FileSizeExactlyAtMax_HasNoFileTooLargeWarning`,
  `Validate_ShortSideExactlyAtMinimum_HasNoTooSmallWarning`,
  `Validate_ShortSideOnePixelBelowMinimum_HasTooSmallWarning`, and a combined
  `Validate_MultipleWarningRulesViolated_ReturnsAllOfThemAndStaysValid` (proves the three warning
  rules are independent, not short-circuited).

One finding reported without a test added (would require touching production code, out of A6's
scope, and is not exploitable in practice): `MediaStoreCommands.BuildQueryCommand`
(`src/AtomikSocialFlow.Infrastructure.Adb/MediaStoreCommands.cs:20-25`) interpolates `displayName`
directly into a `content query --where "... _display_name='<value>' ..."` clause with no escaping
of an embedded `'`. In practice every caller passes a name already produced by
`RemoteFileNameSanitizer.Sanitize`/`BuildUniqueRemoteFileName` (`src/AtomikSocialFlow.Application
/RemoteFileNameSanitizer.cs`), whose allow-list (`[A-Za-z0-9._-]`) cannot produce a `'`, so this is
not reachable today — but `BuildQueryCommand` itself has no defense-in-depth if it is ever called
with an unsanitized name. Flagged for the orchestrator; not worth a `[Fact(Skip = ...)]` since
nothing is actually broken given the current call sites.

## Gap tests added (A6, this pass)

`tests/AtomikSocialFlow.Application.Tests/PrepareShortWorkflowTests.cs`:

- `ResumeAsync_AfterCancelWhilePaused_IsRefused` — cancelling a paused run must not leave it
  resumable; asserts `ResumeAsync` returns `Workflow.CannotResume` afterwards.
- `RunAsync_DeviceDisappearsMidTransfer_FailsWithDeviceLostBeforeOpeningPlatformApp` — a device
  lost during the video-transfer step (before the platform app is ever opened) maps to
  `Device.Lost` at `WorkflowState.VideoSelected`, with an empty `IMobilePlatformAutomation` call log
  (`FakeVideoTransferService.FailureToReturn` already supported scripting this; it just had no
  workflow-level test).
- `ResumeAsync_AfterAudioUnverified_VerifiedOnResume_CompletesToMetadataEntry`,
  `..._StillUnverifiableOnResume_ContinuesOnUserConfirmation`, `..._MismatchOnResume_StaysPaused` —
  `AudioConfigurationStep.VerifyAsync`'s three resume outcomes had zero coverage before this pass.
- `ResumeAsync_AfterMusicNotFound_UnverifiableOnResume_ContinuesOnUserConfirmation` — the
  `MusicVerification.Unverifiable` resume branch (distinct from the already-tested
  Verified/Mismatch cases).
- `RunAsync_MetadataPartiallyEntered_PausesWithMissingFieldsListed` and
  `RunAsync_NavigateToReviewNotReady_FailsWithNotReadyForReview` — `MetadataEntryStep`'s
  `PartiallyEntered` and `ReviewReadiness.NotReady` branches.

`tests/AtomikSocialFlow.Application.Tests/ResumeAndCancelUseCaseTests.cs`:

- `ExecuteAsync_SnapshotNotPaused_ReturnsCannotResumeWithoutTouchingTheDevice`,
  `ExecuteAsync_PlatformNotRegistered_PropagatesRegistryError`,
  `ExecuteAsync_DeviceLost_MapsToDeviceLostError`,
  `ExecuteAsync_DeviceNotFoundForOtherReason_PassesErrorThroughUnmapped` —
  `ResumeWorkflowUseCase.ExecuteAsync`'s not-paused, unregistered-platform, and two
  device-lookup-failure branches had zero coverage before this pass.

`tests/AtomikSocialFlow.Domain.Tests/VideoAssetTests.cs` and
`tests/AtomikSocialFlow.Infrastructure.Adb.Tests/MediaStoreCommandsTests.cs`: see "Assertion-quality
review" above.

None of these changes touch production code (except the reverted mutation-check edit to
`IMobilePlatformAutomation.cs`, confirmed reverted and rebuilt clean).

## Bugs found

None. No production bug was found that required a `[Fact(Skip = "BUG: ...")]` marker during this
pass. Two design-level observations worth the orchestrator's attention are recorded in
`docs/traceability.md` as GAPs (AC-D1's Settings UI has no "adb not found + setup link" display or
test, and AC-V4's "editable in Settings" clause has no corresponding Settings UI/setting yet) rather
than as bugs, since nothing there is broken — the functionality simply does not exist yet.
