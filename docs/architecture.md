# Architecture

This is the as-built companion to `docs/plan/02-architecture.md` (the original design contract,
which this document does not replace — it explains how the shipped code realizes it). Where the
two disagree in a way that looks unintentional, it is called out explicitly below rather than
silently "corrected".

## 1. Layers and the dependency rule

Dependencies point inward only. Nothing below `Presentation` knows WinUI exists; nothing below
`Application` knows a workflow is driven by a phone at all; nothing outside `Infrastructure.Adb`
knows `adb.exe` exists; nothing outside a given `Platforms.Android.<Platform>` project knows what
that platform's own UI looks like.

```
                    +------------------------------+
                    |  AtomikSocialFlow.App (WinUI) |  XAML views, App.xaml, CompositionRoot (DI
                    +---------------+--------------+  bootstrap), drag-drop glue, WinUI-only
                                    |                  adapters (IFilePicker, IShellLauncher,
                    +---------------v--------------+   IFixtureRecorder, IDispatcher)
                    | AtomikSocialFlow.Presentation |  ViewModels (CommunityToolkit.Mvvm), no
                    +---------------+--------------+  WinUI references
                                    |
   +--------------------------------v-----------------------------------+
   |                    AtomikSocialFlow.Application                     |  use cases, PrepareShortWorkflow /
   +---------+-------------------------+--------------------+-----------+  PrepareBatchWorkflow engines, ports
             |                         |                    |
   +---------v----------+   +----------v-----------+  +-----v------------------------+
   | Infrastructure     |   | Infrastructure.Adb   |  | Platforms.Android             |  UiDriver, selector
   | (Persistence,      |   | (IAdbClient impl,    |  | (generic Android automation)  |  engine, screen
   |  Diagnostics,      |   |  process runner,     |  +---+-----------+-------------+  detection, text input
   |  Logging, video    |   |  UiAutomator parser) |      |           |             |
   |  probe)            |   +----------+-----------+      |           |             |
   +---------+----------+              |         +--------v-+  +-----v---+  +------v-----+
             |                         |         | .YouTube |  |.Instagram| |  .TikTok    |  each an
             |                         |         +--------+-+  +-----+---+  +------+-----+  IMobilePlatform
             |                         |                  |          |             |         Automation, its
             |                         |                  |          |             |         own selectors
             |                         |                  |          |             |         JSON, matcher,
             |                         |                  |          |             |         and mixer
   +---------v-------------------------v------------------v----------v-------------v---------+
   |                       AtomikSocialFlow.Domain                                            |  entities, value
   +--------------------------------------------------------------------------------------------+  objects, state
                                                                                                      machine, Result<T>
```

`Platforms.Android` depends only on `Infrastructure.Adb`'s public `Abstractions` (`IAdbClient`,
`UiHierarchy`, `AndroidIntent`, `ShellCommand`, ...), never on the concrete process runner. This is
what lets `Platforms.Android.Instagram` and `Platforms.Android.TikTok` sit next to
`Platforms.Android.YouTube` and reuse `UiDriver`, the selector engine, and the screen detector
unchanged — see `docs/adding-a-platform.md`, now a worked example with two real siblings rather than
a hypothetical one.

Composition happens in exactly one place: `src/AtomikSocialFlow.App/CompositionRoot.cs`. Every
other project exposes an `IServiceCollection` extension method and nothing wires itself up:

| Project | Extension method |
|---|---|
| `Application` | `AddApplicationCore()` |
| `Infrastructure` | `AddInfrastructureLogging(paths, minimumLevel)` (call first), `AddInfrastructure(paths)` |
| `Infrastructure.Adb` | `AddAdbInfrastructure(configure)` |
| `Platforms.Android.YouTube` | `AddYouTubeAndroid(configure)` |
| `Platforms.Android.Instagram` | `AddInstagramAndroid(configure)` |
| `Platforms.Android.TikTok` | `AddTikTokAndroid(configure)` |
| `Presentation` | `AddPresentation()` |

`CompositionRoot.Configure` calls them in that order (Application core, Presentation, logging,
infrastructure, ADB, then all three platform automations back to back), then registers the App
project's own WinUI-only adapters (`WinUiFilePicker`, `DispatcherQueueDispatcher`, `ShellLauncher`,
`FixtureRecorderAdapter`) and overrides `Presentation`'s default `ImmediateDispatcher` with the
real UI-thread dispatcher.

```csharp
services.AddYouTubeAndroid(options => { options.SelectorOverrideDirectory = paths.SelectorsDirectory; ... });
services.AddInstagramAndroid(options => { options.SelectorOverrideDirectory = paths.SelectorsDirectory; ... });
services.AddTikTokAndroid(options => { options.SelectorOverrideDirectory = paths.SelectorsDirectory; ... });
```

Each of these three calls registers its own selector catalog (a distinct `YouTubeSelectorCatalog` /
`InstagramSelectorCatalog` / `TikTokSelectorCatalog` wrapper type, loaded from that project's own
embedded JSON resource, honouring that platform's own override file — `docs/updating-selectors.md`
§1), its own `IMusicMatcher`/`IAudioMixer` implementation, and its own `IMobilePlatformAutomation`.
`IUiDriverFactory` and `IPlatformAutomationRegistry`, however, are genuinely shared cross-platform
infrastructure: every `AddXxxAndroid` method registers both with `TryAddSingleton`, so whichever
platform is registered first wins the single shared instance and the later two calls are no-ops for
those two services (`AddInstagramAndroid_CalledAfterAddYouTubeAndroid_DoesNotRegisterASecondUiDriverFactoryOrRegistry`-style
tests pin this per platform). `IPlatformAutomationRegistry` (`PlatformAutomationRegistry`) builds its
`Platform` -&gt; `IMobilePlatformAutomation` map from *every* `IMobilePlatformAutomation` registered
in the container at the time it is first resolved, which is why three `AddXxxAndroid` calls "just
work" together with no registry-specific wiring — the same design the plan called out before a second
platform existed (§4 below). Adding a fourth platform is one more `services.AddXxxAndroid(...)` call
here; nothing else in `CompositionRoot` changes.

## 2. Solution layout

```
AtomikSocialFlow.slnx
Directory.Build.props            net10.0, nullable, warnings-as-errors, deterministic builds
Directory.Packages.props         central package versions
global.json                      .NET SDK 10.0.400 pin; opts into Microsoft.Testing.Platform
src/
  AtomikSocialFlow.Domain/                     entities, value objects, WorkflowStateMachine, Result<T>
  AtomikSocialFlow.Application/                use cases, PrepareShortWorkflow/PrepareBatchWorkflow, ports
  AtomikSocialFlow.Infrastructure/             JsonStore-backed persistence, diagnostics bundle
                                                writer, fixture recorder, Serilog logging, video probes
  AtomikSocialFlow.Infrastructure.Adb/         IAdbClient implementation, process runner, parsers
  AtomikSocialFlow.Platforms.Android/          UiDriver, selector engine, screen detector, text input
  AtomikSocialFlow.Platforms.Android.YouTube/  YouTube screens/selectors, music matcher, audio mixer
  AtomikSocialFlow.Platforms.Android.Instagram/ Instagram Reels screens/selectors, music matcher, mixer
  AtomikSocialFlow.Platforms.Android.TikTok/   TikTok screens/selectors, music matcher, mixer
  AtomikSocialFlow.Presentation/               ViewModels (CommunityToolkit.Mvvm), no WinUI refs
  AtomikSocialFlow.App/                        WinUI 3, unpackaged, self-contained win-x64
tests/
  AtomikSocialFlow.Testing/                    shared fakes + FixtureLoader
  AtomikSocialFlow.<Project>.Tests/             one test project per src project
  AtomikSocialFlow.Integration.Tests/          real adb.exe, no device required
  AtomikSocialFlow.Hardware.Tests/             [Trait("Category","Hardware")], needs a real device
  Fixtures/youtube/<app-version>/<Screen>/     hierarchy.xml + activity.txt (screenshot.png is
                                                git-ignored; see docs/diagnostics.md)
  Fixtures/instagram/<app-version>/<Screen>/   same shape, Instagram Reels
  Fixtures/tiktok/<app-version>/<Screen>/      same shape, TikTok
docs/
  plan/                          the original design contract (treated as authoritative baseline)
  architecture.md, adb-setup.md, android-setup.md, youtube-automation.md, instagram-automation.md,
  tiktok-automation.md, updating-selectors.md, adding-a-platform.md, diagnostics.md, configuration.md,
  traceability.md, README.md (index)
tools/
  record-fixture.ps1             contributor-facing fixture capture (no app build required)
```

This matches `docs/plan/02-architecture.md` §2 with two differences worth noting explicitly: the
plan's fixture path used `<screen>.xml` directly; the shipped layout is one directory per screen
(`<Screen>/hierarchy.xml`, `activity.txt`, and locally-only `screenshot.png`), because a screen
fixture is more than one file. `docs/configuration.md` and `docs/diagnostics.md` are additions
beyond the plan's original doc list, added because both areas (settings-file shape, and the
failure-bundle contract) turned out to need their own reference once implemented. The two sibling
platform projects (`Platforms.Android.Instagram`, `Platforms.Android.TikTok`) and their docs
(`docs/instagram-automation.md`, `docs/tiktok-automation.md`) are Phase 14 additions
(`docs/plan/09-tiktok-instagram.md`), following exactly the shape `docs/adding-a-platform.md`
prescribed for a new platform when only YouTube existed.

## 3. The workflow engine and state machine

`WorkflowState` (`src/AtomikSocialFlow.Domain/WorkflowState.cs`) is an ordered enum of milestones —
`Disconnected`, `DeviceConnected`, `VideoSelected`, `VideoTransferred`, `PlatformAppOpened`,
`CreatorOpened`, `VideoSelectedInPlatform`, `MusicSelection`, `AudioConfiguration`,
`MetadataEntry`, `ReadyForReview`, `ManualPublish`, and `DraftSaved` — always reflecting the last
state actually *achieved*. `WorkflowStatus` (`Idle`, `Running`, `Paused`, `Completed`, `Failed`,
`Cancelled`) is orthogonal and carries the run's current disposition. `WorkflowStateMachine.Next(state,
trigger, capabilities)` is a pure, table-driven function: capability flags decide whether
`MusicSelection` and `AudioConfiguration` are visited at all (a platform with
`SupportsMusicSelection == false` transitions straight past it); there is no trigger into
`ManualPublish` other than the user-initiated `WorkflowTrigger.UserMarkedPublished` (nothing in
`PrepareShortWorkflow` or any `IWorkflowStep` ever raises it); and the only trigger into `DraftSaved`
is `WorkflowTrigger.DraftSaved`, reachable only from `ReadyForReview` and only when
`capabilities.SupportsDrafts` is true (FR-13, §7).

`PrepareShortWorkflow` (`src/AtomikSocialFlow.Application/PrepareShortWorkflow.cs`) is the step
runner:

- `BuildSteps(capabilities)` assembles an ordered `IWorkflowStep` list — `TransferVideoStep`,
  `OpenAppStep`, `OpenCreatorStep`, `SelectVideoInPlatformStep`, conditionally
  `MusicSelectionStep` and `AudioConfigurationStep`, then `MetadataEntryStep`, then, only when
  `ShortDraft.Finish == RunFinish.SaveDraft` (validated against `SupportsDrafts` at draft-creation
  time by `ShortDraft.Create`), a final `SaveDraftStep` — once per `RunAsync` call, from the resolved
  `IMobilePlatformAutomation`'s `Capabilities` and the draft's own `Finish`.
- Each step's `ExecuteAsync` returns a `StepOutcome`: `Completed`, `CompletedWithWarning`,
  `ManualActionRequired(ManualActionRequest)`, `StillPending(ManualActionRequest)`, or
  `Failed(WorkflowError)`. `PumpAsync` applies the outcome, advances `State` through
  `WorkflowStateMachine.Next` on completion, or sets `Status = Paused` with `PendingAction` set on
  a manual action.
- `ResumeAsync()` never trusts the user blindly: it calls the paused step's own `VerifyAsync`
  before continuing, so "Continue" re-checks the device state first.
- A locked phone is a pause, never a failure. Before every attempt (a step's `ExecuteAsync`, or a
  resume's `VerifyAsync`) the engine asks `IDeviceService.IsLockedAsync` (`dumpsys window`, read by
  `KeyguardState`). If the phone is locked, it pauses on `ManualActionKind.UnlockDevice` without
  touching anything. It also pauses there when a step fails and the phone turns out to be locked
  (it locked mid-step, e.g. on screen timeout), or when the step failed with
  `Automation.DeviceLocked`. No diagnostics are captured and `LastError` stays empty. The next
  `ResumeAsync()` retries exactly what the lock interrupted: the same step from its start, or the
  verification of the same manual action. It never moves to the next step. In a batch this is an
  ordinary `BatchStatus.Paused`, so the batch can only continue on the same platform (field report
  2026-09-23: the old failure bar's Continue skipped YouTube and started TikTok). An unreadable
  lock state lets the step run and report its own error. The app never unlocks the phone itself.
- `CancelAsync()` cancels the linked `CancellationTokenSource`; an in-flight step observes the
  token, the pump loop catches `OperationCanceledException`, records `Status = Cancelled`, and
  saves a snapshot — the device itself is left untouched.
- Every `Failed` outcome calls `IDiagnosticsCollector.CaptureAsync` *before* `Status` is set to
  `Failed` and the error surfaces to the caller (`FailAsync`) — *except* the one described next.
- **A failed music step does not stop the run** (docs/plan/11, user decision 2026-09-28: "if
  [music selection] failed, it should not stop the workflow and move to the next step"). When
  `MusicSelectionStep`'s `ExecuteAsync`, or its `VerifyAsync` after a `SelectMusic` manual pause, or
  a thrown exception turned into `Workflow.StepCrashed`, ends `Failed` — and `AttemptAsync` did
  *not* already turn it into the `UnlockDevice` pause described above, and the error is not a lost
  device (`Device.Lost` / a code containing `DeviceLost`, which still fails exactly as before) —
  `TryContinueAfterMusicFailureAsync` takes over: it captures one diagnostics bundle for the
  *original* error (used either way below), re-checks the lock (the recovery itself still taps the
  phone, so a lock discovered only now still pauses on `UnlockDevice` instead, and resuming retries
  the music step itself), then calls `IMobilePlatformAutomation.LeaveMusicPickerAsync`. Unsupported
  (YouTube's default — it never overrides the member, so its behaviour is unchanged) or a failed
  `LeaveMusicPickerAsync` itself fails the run with the *original* music error — same code, message,
  state, and the diagnostics path already captured, never a second bundle. `BackInEditor` or
  `BackInEditorWithSound(soundLabel)` instead: `SkipMusicAsync` logs a `Warning`, appends
  `"Music not added on {Platform}: {original error message} Add \"{track}\" on the phone before
  publishing."` (plus, for `BackInEditorWithSound`, `" {Platform} kept the sound \"{soundLabel}\" —
  replace or remove it before publishing."`) to the run's own `Warnings`, fires
  `WorkflowTrigger.MusicSkipped` (`WorkflowStateMachine`: `MusicSelection -> MetadataEntry`
  unconditionally — `AudioConfigurationStep` is skipped too, whatever `SupportsAudioMixing` says,
  since there is no added music left to balance), advances `_stepIndex` past that step (and past
  `AudioConfigurationStep` too when this run has one), saves the snapshot, and emits a `"Skipped"`
  progress message for each skipped step's `LabelKey` so the UI shows it as skipped rather than
  done. The pump loop then simply continues into `MetadataEntryStep` as it would after any other
  completed step. `StepOutcome.CompletedWithWarning` messages (from any step) are also appended to
  `Warnings` rather than dropped, and `PrepareShortWorkflow.Warnings` is cleared at the start of
  every `RunAsync`. D1 (docs/plan/11): `NotFound`/`Ambiguous` music outcomes are unaffected — they
  still pause on `ManualActionKind.SelectMusic` as before. TikTok and Instagram implement
  `LeaveMusicPickerAsync`; the contract and its two other cases live in
  `PlatformAutomationOutcomes.cs`'s `MusicPickerExit`.
- After every transition, a `WorkflowSnapshot` (run id, state, status, draft, device serial,
  device video, pending action, timestamp) is persisted through `IWorkflowStateStore`, which is
  what `ResumeWorkflowUseCase` reads back after an app restart — including a snapshot saved right
  after a music skip (`State = MetadataEntry`, `Status` still `Running` at that instant), which
  resumes exactly like any other `MetadataEntry`-state snapshot once that step itself pauses.

`PrepareShortWorkflow.Progress` fires twice per step under normal execution — once
(`"Started"`) right before the step runs, once with the outcome — which is what the WinUI
progress panel and the ACTION REQUIRED panel (manual action title/instructions/expected value,
Continue/Cancel) render from. A skipped music/audio step (above) is the one case with a *third*
kind of message (`"Skipped"`) on an otherwise still-`Running` status, letting
`WorkflowViewModel`/`PlatformSectionViewModel` show that row as `StepStatus.Skipped` — a distinct
look from `Done` — without treating it as a pause or a failure. `PrepareBatchWorkflow`'s own
`BatchPlatformResult` carries a `Warnings` snapshot of the inner run's `Warnings` at the moment each
platform's outcome was recorded, so a batch's per-platform summary and its overall completion text
can mention a skipped platform's warning even after later platforms have reset it.

### The batch engine: several platforms in one push

`PrepareBatchWorkflow` (`src/AtomikSocialFlow.Application/PrepareBatchWorkflow.cs`,
`docs/plan/09-tiktok-instagram.md` §0 decision 4, §5.1) drives the *same* `PrepareShortWorkflow`
instance sequentially over an ordered list of `ShortDraft`s, one platform at a time — the phone can
only show one app's review screen at once, so it never starts a second platform's run before the
current one reaches a terminal or paused state. Its own `BatchStatus` (`Idle`, `Running`, `Paused`,
`AwaitingUserPublish`, `AwaitingUserDecision`, `Completed`, `Cancelled`) is a batch-level concept
layered on top of the unchanged per-platform state machine — it does not add a new `WorkflowState`:

- With `Finish == StopAtReview`, each platform's run ends `Completed` at `ReadyForReview`, and the
  batch stops at `BatchStatus.AwaitingUserPublish` until `ContinueAsync()` (publish or don't, then
  move on), `SkipCurrentAsync()`, or the batch's own `CancelAsync()` is called; a `Paused` inner run
  (a manual action) surfaces as `BatchStatus.Paused` and is resumed with `ResumeAsync()`; a `Failed`
  inner run surfaces as `BatchStatus.AwaitingUserDecision`, offering `RetryCurrentAsync()`.
- With `Finish == SaveDraft`, each platform's run ends `Completed` at `DraftSaved` and the batch
  advances to the next platform automatically — no pause, matching §5.2/§5.3's "queue with drafts".
- `Results` (`IReadOnlyList<BatchPlatformResult>`) reports every platform's `BatchPlatformOutcome`
  (`NotStarted`, `ReadyForReview`, `DraftSaved`, `Skipped`, `Failed`) at any point during or after a
  run, so a failure or skip on one platform never hides the outcome already recorded for another.
- Publish safety is unchanged and, if anything, easier to see: `PrepareBatchWorkflow` never calls a
  member of `IMobilePlatformAutomation` directly — every device interaction happens inside the inner
  `PrepareShortWorkflow` run, and the only thing that ever advances the queue is the user pressing
  Continue/Skip/Retry after publishing (or not) by hand on the phone.

Two v1 simplifications, stated plainly rather than glossed over: the video transfer happens once
**per platform** (no shared single-transfer optimisation yet), and the batch is **in-memory only** —
unlike a single `PrepareShortWorkflow` run, it has no `WorkflowSnapshot`-style persistence, so a batch
interrupted by a crash or a locked phone cannot be resumed across an app restart. Both are documented
in `PrepareBatchWorkflow`'s own doc comment as known follow-up work, not silent gaps. A third: as of
this writing, `PrepareBatchWorkflow` is exercised by `Application.Tests/PrepareBatchWorkflowTests`
only — nothing in `Presentation`/`App` constructs or drives it yet (`PreparePage.xaml`'s platform
picker is a single-select radio group; see `docs/traceability.md` AC-P3/AC-P4 for exactly what is and
is not wired up).

## 4. Platform abstraction and capabilities

`IMobilePlatformAutomation` (`src/AtomikSocialFlow.Application/IMobilePlatformAutomation.cs`) is
the contract every platform implements: `OpenAppAsync`, `OpenCreatorAsync`, `SelectVideoAsync`,
`SelectMusicAsync` + `VerifyMusicSelectedAsync`, `ConfigureAudioMixAsync` +
`VerifyAudioMixAsync`, `EnterMetadataAsync`, `NavigateToReviewAsync`, `SaveDraftAsync`, and
`DetectCurrentScreenAsync`. It deliberately has **no** `PublishAsync`/`PostAsync`/`SubmitAsync`
member — see §7. `SaveDraftAsync` (FR-13) is the one deliberate exception to "no member acts on a
publish-adjacent control": it is the *only* member allowed to, and it must return
`DraftOutcome.Unsupported` immediately when `Capabilities.SupportsDrafts` is false.

`PlatformCapabilities` (`src/AtomikSocialFlow.Domain/PlatformCapabilities.cs`) is a plain record:
`Platform`, `SupportsMusicSelection`, `SupportsAudioMixing`, `SupportsTitle`,
`SupportsDescription`, `SupportsDrafts`, `SupportsManualReview`, `TitleMaxLength`,
`DescriptionMaxLength`, `VideoConstraints`, and `RestrictsVisibility` (FR-14, default `false`).
`YouTubeCapabilities.Value`, `InstagramCapabilities.Value`, and `TikTokCapabilities.Value` are the
three concrete instances registered today:

| | YouTube | Instagram | TikTok |
|---|---|---|---|
| Music / audio mixing | yes / yes | yes / yes | yes (sheet tabs only) / yes (set-only) |
| Title vs. caption | Title + Description | single Caption (2,200 chars) | single Caption (4,000 chars) |
| `SupportsDrafts` | true (`details.saveDraftButton`, no longer `forbidden`) | true (`share.saveDraftButton`) | true (`post.draftsButton`) |
| `RestrictsVisibility` | true (Private, screenshot pixel read-back) | false (no control found yet, I-Q1) | false (defaults to Everyone; user decision 2026-09-28, plan 11 D6 — was true/"Only you" until then) |

Saving a draft (FR-13) is no longer excluded from scope — see §7. `IPlatformAutomationRegistry`
(`PlatformAutomationRegistry` in `Platforms.Android`) resolves an `IMobilePlatformAutomation` by
`Platform` from whatever was registered in DI; asking for a platform nothing registered (there is
none today — YouTube, Instagram and TikTok are all registered by `CompositionRoot`) returns a
`Result` failure (`Platform.NotRegistered`), not an exception — an expected outcome, not a bug.

## 5. The ADB abstraction and error codes

`IAdbClient` (`src/AtomikSocialFlow.Infrastructure.Adb/Abstractions/`) is the only thing that talks
to `adb.exe`, itself only ever invoked through the internal `IAdbProcessRunner` seam (argument
lists, never string-concatenated shell commands). Its surface: `ListDevicesAsync`,
`TrackDevicesAsync` (streams `adb track-devices`, falls back to polling), `GetDeviceInfoAsync`,
`ExecuteShellAsync`, `PushFileAsync`/`PullFileAsync`, `LaunchActivityAsync`,
`TakeScreenshotAsync` (`exec-out screencap -p`), `CaptureRawScreenshotAsync` (a *raw*, unencoded
`exec-out screencap` capture — added for FR-14's/TikTok's pixel read-backs, see below; distinct from
`TakeScreenshotAsync`'s PNG-encoded capture used by diagnostics), `DumpUiHierarchyAsync` (`exec-out
uiautomator dump /dev/tty`, parsed into a `UiHierarchy` tree), `GetCurrentActivityAsync`,
`SendTapAsync`, `SendSwipeAsync`, `SendTextAsync`, `PressKeyAsync`. Every failure is a `Result`
carrying an `AdbErrorCode` (`AdbNotFound`, `NoDevices`, `Unauthorized`, `Offline`,
`MultipleDevices`, `Timeout`, `Cancelled`, `CommandFailed`, `DeviceLost`, `ParseError`, ...) —
`AdbException` is never thrown across the boundary. `IAdbLocator`/`AdbLocator` resolves `adb.exe`'s
path in the order documented in `docs/adb-setup.md` (override -> `PATH` ->
`%LOCALAPPDATA%\Android\Sdk\platform-tools` -> `%ANDROID_HOME%`/`%ANDROID_SDK_ROOT%` -> the legacy
Program Files location).

`AndroidIntent` (`src/AtomikSocialFlow.Infrastructure.Adb/Abstractions/AdbTypes.cs`) grew a
`UriExtras` map and a `GrantReadUriPermission` flag alongside its existing `Component`/`Action`/
`MimeType`/`StringExtras`/`Categories`, and a new factory, `AndroidIntent.ShareVideo(component,
contentUri)`: an `android.intent.action.SEND` of `video/mp4` carrying the transferred clip's
MediaStore content URI as `EXTRA_STREAM` (rendered as `--eu android.intent.extra.STREAM <uri>`) with
`--grant-read-uri-permission` appended. `AdbClient.BuildAmStartTokens` renders both onto the same
`am start` command line used for `LaunchPackage`. This is the entry mechanism Instagram and TikTok
both use (`docs/instagram-automation.md`, `docs/tiktok-automation.md`) to land directly in their
editor with the transferred clip already loaded, instead of YouTube's gallery-picker path.

`Platforms.Android` layers on top of `IAdbClient` without depending on the process runner:
`UiDriver` (`TapAsync`, `TypeIntoAsync`, `WaitForAsync`, `WaitForAnyScreenAsync`, `ScrollUntilAsync`,
`ReadTextAsync`, `SetSliderFractionAsync` (tap a `SeekBar` at a horizontal fraction), `DragAsync` (an
`input swipe`, for sliders that ignore taps — Instagram's volume card), `TapPointAsync` (a raw-coordinate
tap, for controls that are `clickable="false"` at every level of the tree — TikTok's OCR'd sound-search
result rows, `docs/tiktok-automation.md`), `CaptureRawScreenshotAsync`/
`ReadPixelAsync` (added for FR-14: reading UI state that exposes no text or checked state anywhere in
the accessibility tree, such as YouTube's visibility picker or a TikTok volume slider — see
`docs/youtube-automation.md`/`docs/tiktok-automation.md`), `IsDeviceLockedAsync`, `ForceStopAppAsync`,
`HideKeyboardIfShownAsync`, `PausePreviewIfPresentAsync`), the `SelectorCatalog`/`ScreenDetector`
pair, and `AutomationErrorCodes` (`ScreenNotReached`, `SelectorNotFound`, `Forbidden`,
`UnsupportedText`, `CatalogInvalid`, `VerificationFailed`, `PlatformNotRegistered`,
`DraftPromptShown`, `DeviceLocked`).

`Infrastructure.Adb.Abstractions` also declares `IScreenTextRecognizer` (`RecognizeAsync(RawScreenshot,
region, maskRegions)` -&gt; recognized text lines), for UI state that exposes **no text at all**, not
even after a screenshot pixel scan — TikTok's sound-search result rows (T5) are bounded boxes in the
tree with genuinely empty `text`/`content-desc` attributes, Lynx-rendered outside the accessibility
layer entirely. It lives in `Infrastructure.Adb.Abstractions` rather than `Application` purely because
its signature is built from `RawScreenshot`/`UiBounds`, which live there and which `Application` cannot
see (dependencies point the other way). `WindowsOcrScreenTextRecognizer`
(`AtomikSocialFlow.Infrastructure`, Windows' offline `Windows.Media.Ocr`) is the only implementation,
registered by `AddInfrastructure`; `TikTokAndroidAutomation` takes it as an *optional* constructor
parameter, so the OCR-dependent fallback in `SelectMusicAsync` is simply absent — not broken, not a
different code path — wherever `AddInfrastructure` was never called alongside `AddTikTokAndroid` (every
platform test project, any non-Windows build). See `docs/tiktok-automation.md` "Music matching" for the
full fallback and its validation against a real screenshot.

## 6. Selector catalog, screen detection, and stacked layers

The selector catalog is a versioned JSON document per platform automation project — YouTube's is
`src/AtomikSocialFlow.Platforms.Android.YouTube/Selectors/youtube.selectors.json`, Instagram's and
TikTok's the sibling `Selectors/instagram.selectors.json`/`tiktok.selectors.json`, each embedded as a
resource in its own project — with two top-level maps:

- `selectors`: a logical name (`"home.createButton"`) to an ordered list of strategy objects
  (`resourceId`, `contentDesc`, `contentDescRegex`, `text`/`textRegex`, `className` + `index`,
  `nafRowIndex` + `containerResourceId` for not-accessibility-friendly rows, `minHeight`, ...). Every
  non-null field on one strategy is ANDed together; strategies are tried in order and the first that
  resolves wins. A selector can be `"forbidden": true` — see §7.
- `screens`: a screen name to `activityRegex`, `requiredSelectors` (all must resolve or the screen
  scores 0), `forbiddenSelectors` (all must be *absent* or the screen scores 0 — used to
  disambiguate near-identical siblings such as `ShortsEditor` vs. `ShortsEditorWithSound`),
  `anySelectors` (proportional confidence, up to 0.1), an optional `correspondingState` (a real
  `WorkflowState` member name), and — for screens that can appear stacked in the same UI dump — a
  `layerRootResourceId` and a `layerPriority`.

`youtube.screens.json` is not a separate file in the shipped catalog; screens live under the
`screens` key of the same `youtube.selectors.json` document (a simplification versus the plan's
mention of two files) — the same is true of Instagram's and TikTok's catalogs.

### One catalog per platform, not one per process

Each platform wraps its loaded `SelectorCatalog` in its own record type — `YouTubeSelectorCatalog`,
`InstagramSelectorCatalog`, `TikTokSelectorCatalog` — registered as a singleton by that platform's own
`AddXxxAndroid` extension, loaded by that platform's own `XxxSelectorCatalogLoader` (embedded resource
plus an optional override file, `docs/updating-selectors.md`). `IUiDriverFactory.Create(string serial,
SelectorCatalog catalog)` takes the catalog **per call** rather than owning one internally, so a
single shared `UiDriverFactory` instance (registered once, with `TryAddSingleton`, by whichever
`AddXxxAndroid` call runs first — §1) can hand out a `UiDriver` bound to any platform's catalog on
demand: `YouTubeAndroidAutomation`, `InstagramAndroidAutomation`, and `TikTokAndroidAutomation` each
call `_uiDriverFactory.Create(session.DeviceSerial, _catalog.Value)` with their *own* injected
catalog wrapper. This replaces an earlier, single-platform-only shape where the factory would have
had to own one catalog for the whole process — the limitation `docs/adding-a-platform.md` originally
flagged as something a second platform would need to resolve. `IMusicMatcher`/`IAudioMixer` are
likewise concrete, separate types per platform (`YouTubeMusicMatcher`/`YouTubeAudioMixer`,
`InstagramMusicMatcher`/`InstagramAudioMixer`, `TikTokMusicMatcher`/`TikTokAudioMixer`) registered
alongside each platform's automation — not shared instances, since each platform still parses its own
result-row format and drives its own slider mechanics, even though the normalize-and-score approach
they use is the same idiom copied across all three (`docs/adding-a-platform.md` §5 notes this could
be extracted into a shared type in `Platforms.Android` later, with the orchestrator's approval;
nothing has done so yet).

`ScreenDetector` evaluates every known screen against a fresh `UiHierarchy` and returns the
best-scoring match. The stacked-layer rule (survey finding S4 in
`docs/plan/07-youtube-ui-survey.md`) exists because a single UIAutomator dump can contain more
than one YouTube "layer" simultaneously — e.g. the sound picker's browse layer
(`reel_pivot_root_view`) and its search layer (`music_search_root`) both present, with the base
editor underneath either. A screen with a `layerRootResourceId` only competes against other
screens whose layer root is also present in the dump; among those, the higher `layerPriority`
wins regardless of document order (a browse-layer node was observed appearing *after* the search
layer's node in one capture, so order alone is not reliable). A screen with no
`layerRootResourceId` scores 0 whenever any known layer is active, so the base editor never wins
against an open picker or volume sheet. `docs/updating-selectors.md` is the full playbook for
adding or fixing a selector/screen entry; `docs/youtube-automation.md` explains the specific
screen-by-screen behavior this drives.

## 7. Publish-safety architecture (FR-12, R9)

Four independent layers, matching `docs/plan/02-architecture.md` §6, apply **unchanged** to every
platform's Upload/Publish/Post/Share/"Your Story" control — FR-13/FR-14 (below) add allowed actions
next to these controls; they do not weaken or bypass any of the four layers:

1. **No such method exists.** `IMobilePlatformAutomation` has no publish/post/submit/upload
   member — there is nothing to call even by mistake. (`SaveDraftAsync`, FR-13, is a distinct,
   deliberately-added member for a different, non-publishing action — see below.)
2. **The state machine has no automated path there.** `ManualPublish` is reachable only via
   `WorkflowTrigger.UserMarkedPublished`, which no `IWorkflowStep` or engine code raises; it is
   recorded purely as an after-the-fact, user-initiated note.
3. **The selector is poisoned at the data layer.** `details.uploadButton` (YouTube),
   `share.shareButton` (Instagram), and `post.postButton`/`editor.yourStory`/`editor.share`/
   `close.sendToFriends` (TikTok) all carry `"forbidden": true` in their selector catalogs.
   `UiDriver.TapAsync` (and `TypeIntoAsync`) check the `Forbidden` flag and throw
   `ForbiddenActionException` *before* any ADB call is made if a caller ever asks to act on one —
   proven by a unit test per platform (AC-Y8 and its Instagram/TikTok equivalents in
   `docs/traceability.md`). `NavigateToReviewAsync` only ever *resolves* each platform's publish
   button read-only, to confirm it is visible.
4. **A reflection test enforces the naming rule going forward.**
   `PublishSafetyReflectionTests.PublicSurface_NeverNamesAPublishAction` — one copy per platform
   assembly pair (`Platforms.Android`+`.YouTube`, `+.Instagram`, `+.TikTok`) — scans every exported
   type and public member against `/publish|post|submit|upload(?!Details|Activity|Intent)/i` and
   fails the build if a new name matches without being added to its documented allow-list (the
   `*UploadButton`/`*PostButton`-style selector-name constants, whose *values* are JSON keys
   describing a platform's own forbidden button, not an executable action; the regex does not match
   "draft", so `SaveDraftAsync`/`*saveDraftButton`/`*draftsButton` never needed an allow-list entry).

`FakePlatformAutomation` (`tests/AtomikSocialFlow.Testing`) additionally records every call it
receives so `Application.Tests` can assert no call name contains "publish" end-to-end
(AC-W2), independent of the reflection test.

### FR-13: saving a draft is an allowed, separate action

The user changed the rule on 2026-09-22: saving a draft is now **in scope** on every platform, as an
optional run finish (`RunFinish.SaveDraft`, `ShortDraft.Finish`) rather than something forbidden
outright. This is deliberately implemented as an *addition* next to the four layers above, not a
relaxation of any of them:

- `IMobilePlatformAutomation.SaveDraftAsync` is a distinct interface member — the **only** one
  allowed to act on a control that sits next to a publish control — and it is called exactly once,
  only after `ReviewReadiness.Ready` (`SaveDraftStep` re-runs `DetectCurrentScreenAsync` itself before
  tapping anything, rather than trusting the caller's belief about the current screen).
- Each platform's draft selector (`details.saveDraftButton`, `share.saveDraftButton`,
  `post.draftsButton`) resolves by **exact id/text strategies only** — no index, no bounds, no
  proximity — and a fixture test per platform proves it never resolves to the same node as the
  publish control beside it (R9's mitigation table in `docs/plan/01-requirements-and-risks.md`).
- `WorkflowStateMachine` only reaches `WorkflowState.DraftSaved` via `WorkflowTrigger.DraftSaved`,
  fired only from `ReadyForReview`, and only when `capabilities.SupportsDrafts` is true — the same
  "one specific trigger, nothing else reaches it" shape as `ManualPublish`.
- The publish/upload/post/share control beside the draft control keeps its `forbidden` flag and the
  `UiDriver` guard throughout; nothing about `RunFinish.SaveDraft` changes what `NavigateToReviewAsync`
  does or removes any selector's `forbidden` flag.

### FR-14: visibility is a separate, allowed safety net

*"Keep it private if in doubt"* (the user's rule): on a platform whose capabilities set
`RestrictsVisibility`, the automation sets the platform's most private visibility/audience option
**before** `NavigateToReviewAsync` is ever asked to confirm the review screen, and reads it back to
confirm — `MetadataOutcome.Entered.VerifiedVisibility`. `MetadataEntryStep`
(`src/AtomikSocialFlow.Application/MetadataEntryStep.cs`) is the platform-neutral gate: it refuses to
call `NavigateToReviewAsync` at all when `RestrictsVisibility` is true and `VerifiedVisibility` is
null or blank, instead returning `StepOutcome.ManualActionRequired` naming
`ManualActionKind.SetVisibility` — the run simply does not reach `ReadyForReview` until visibility is
confirmed private. This is additive safety on top of the four publish-safety layers, not a substitute
for them: even with visibility confirmed private, the Upload/Publish/Post/Share control stays
`forbidden` and untapped exactly as before. Per platform: YouTube reads back a screenshot pixel scan
of the "Set visibility" picker (its rows expose no text or checked state at all —
`docs/youtube-automation.md`); Instagram's `RestrictsVisibility` is `false` today because no audience
control was found on the confirmed review path (open question I-Q1). TikTok's
`RestrictsVisibility` is also `false` — user decision 2026-09-28 (plan 11 D6, superseding the
"Only you" behaviour described when this section was first written): the automation never opens
the "Who can view this post" sheet and leaves the post at its default **Everyone**; it still reads
the post page's visibility row back, but only for logging, not as a gate (`docs/tiktok-automation.md`).

## 8. Data flow of a "Prepare Short" run

1. **UI**: `MainViewModel`/`WorkflowViewModel` build a `PrepareShortRequest` (device serial,
   validated `VideoAsset`, optional `MusicSelection`, `AudioMix`, `PublishMetadata`, `Platform`)
   from the device panel, drop zone, catalog picker, audio sliders, and metadata fields, and call
   `PrepareShortWorkflow.RunAsync`. (A batch of several platforms repeats steps 2-9 once per
   platform, driven by `PrepareBatchWorkflow` instead — §3.)
2. **Device + platform resolution**: the engine calls `IDeviceService.GetInfoAsync` and
   `IPlatformAutomationRegistry.Get(Platform)`; either failing aborts before any step runs.
3. **Transfer** (`TransferVideoStep` -> `TransferVideoUseCase` -> `IVideoTransferService` ->
   `AdbVideoTransferService`): the file is pushed to `/sdcard/Movies/AtomikSocialFlow/` under a
   sanitized unique name (`RemoteFileNameSanitizer`), a MediaStore scan is triggered, and the scan
   is verified before the file is considered "transferred" — the workflow state only advances to
   `VideoTransferred` once that is confirmed.
4. **Open app / open creator / select video** (`OpenAppStep`, `OpenCreatorStep`,
   `SelectVideoInPlatformStep`): delegate straight to the resolved `IMobilePlatformAutomation`'s
   `OpenAppAsync`/`OpenCreatorAsync`/`SelectVideoAsync`. YouTube walks
   `Home -> ShortsCamera -> GalleryPicker -> GalleryPickerSelected -> TrimScreen -> ShortsEditor`
   through page objects built on `UiDriver` (`docs/youtube-automation.md`); Instagram and TikTok
   instead send an `AndroidIntent.ShareVideo` share intent that lands directly in their editor with
   the clip already loaded (`docs/instagram-automation.md`, `docs/tiktok-automation.md`, §5 above).
5. **Music** (`MusicSelectionStep`, capability-gated): `SelectMusicAsync` types the catalog
   track's query into the native picker (or, for TikTok, checks the sheet's own tabs — search is not
   accessible) and matches results via `IMusicMatcher`; `Selected` taps the row, `NotFound`/
   `Ambiguous` return without further taps and the step outcome becomes `ManualActionRequired`,
   pausing the engine with the exact expected `"Artist - Title"` shown to the user.
   `VerifyMusicSelectedAsync` is what `ResumeAsync` calls on Continue.
6. **Audio** (`AudioConfigurationStep`, capability-gated): `ConfigureAudioMixAsync` delegates
   slider mechanics to `IAudioMixer` (`YouTubeAudioMixer`: tap by bounds fraction, read back, small
   linear correction; `InstagramAudioMixer`: drag by fraction, same correction; `TikTokAudioMixer`:
   tap by fraction, read back via a screenshot pixel scan since the slider has no readable value) —
   only `Applied` with a verified read-back advances the state, anything else pauses with the exact
   target percentages shown.
7. **Metadata** (`MetadataEntryStep`): `EnterMetadataAsync` types and reads back the title/caption
   and description (where the platform has one); on a platform whose capabilities set
   `RestrictsVisibility`, it also sets and reads back the platform's most private visibility option
   (FR-14, §7) before this step will proceed to review. Any field (or the visibility) that could not
   be entered/verified yields `PartiallyEntered`/a null `VerifiedVisibility`, which becomes a manual
   action rather than a hard failure.
8. **Review** (`NavigateToReviewAsync`, no dedicated `IWorkflowStep` — invoked as the terminal
   check once `MetadataEntry` completes, and only once visibility is confirmed on a platform that
   restricts it): confirms the final screen by both screen detection and a read-only resolution of
   the (forbidden) publish button, returns `Ready`, and the engine sets `Status = Completed` at
   `WorkflowState.ReadyForReview` — unless `ShortDraft.Finish == RunFinish.SaveDraft` (below).
9. **Optional draft finish** (`SaveDraftStep`, FR-13, only present when `Finish == SaveDraft` on a
   drafts-capable platform): calls `SaveDraftAsync`, which re-confirms the review screen itself, taps
   the platform's own Save-draft control, and waits for the app to leave its creation flow; `Saved`
   advances the state to `WorkflowState.DraftSaved` (`Status = Completed`), `Unverified` pauses with
   a manual action asking the user to save the draft on the phone. Nothing after `ReadyForReview` (or
   `DraftSaved`) is automated in either case.
10. **Throughout**: every transition persists a `WorkflowSnapshot` via `IWorkflowStateStore`; any
    `Failed` outcome first calls `IDiagnosticsCollector.CaptureAsync` (see `docs/diagnostics.md`).

## 9. Fixtures and the survey approach to platform UI drift

The automation's idea of "what does each screen look like" is entirely data: each platform's
`<platform>.selectors.json` plus recorded fixtures under `tests/Fixtures/<platform>/<version>/<Screen>/`
(`hierarchy.xml` + `activity.txt`; `screenshot.png` is captured too but stays local and
git-ignored — see `docs/diagnostics.md`). This is deliberate (NFR-05): a UI change on any of the
three platforms is expected to be fixed by re-recording a fixture and editing that platform's
catalog, not by rewriting its automation project's code. YouTube's initial catalogue and its edge
cases (stacked layers, the video-preview idle problem, sound-result-row duplication, the
draft-continuation prompt, the two dirty-phone action sheets, the visibility-picker pixel read-back)
were established by a one-time hardware UI survey (`docs/plan/07-youtube-ui-survey.md`) and refined
by real end-to-end runs recorded in `docs/hardware-test-log.md`. Instagram's and TikTok's catalogues
followed the same survey approach in one combined pass instead of a per-platform one
(`docs/plan/09-tiktok-instagram.md`), but — unlike YouTube — neither has yet had its own end-to-end
hardware run; see `docs/instagram-automation.md`/`docs/tiktok-automation.md` "Hardware status".
`tools/record-fixture.ps1` and the app's own diagnostics page (`docs/diagnostics.md`) are what a
contributor uses to repeat a survey for a new app version without needing the original session;
`docs/updating-selectors.md` is the full edit-the-catalog playbook that follows a new recording, one
copy of the playbook serving all three platforms.

## 10. Where the code and the plan currently differ

Everything above matches `docs/plan/02-architecture.md`/`03-domain-and-interfaces.md` in
substance. The differences worth flagging (informational, not defects):

- The fixture layout is one directory per screen (`hierarchy.xml`, `activity.txt`,
  locally-only `screenshot.png`), not the plan's `<screen>.xml` single file.
- `youtube.screens.json` does not exist as a separate file; screen definitions live in the
  `screens` key inside `youtube.selectors.json` (and the Instagram/TikTok equivalents).
- `docs/plan/09-tiktok-instagram.md` §5.1 describes a multi-select platform picker ("All" chip,
  per-platform sections, `ContinueBatchButton`/`SkipPlatformButton`) driving `PrepareBatchWorkflow`
  from the UI. The engine (`PrepareBatchWorkflow`) and its tests exist; the UI does not yet — today's
  `PlatformSelectionViewModel`/`PreparePage.xaml` implement only the single-select "Phase 1" the plan
  describes as the first step, with the collection shape left ready for multi-select later (§3
  above; `docs/traceability.md` AC-P3/AC-P4).
- `InstagramAndroidAutomation`'s `OpenAppAsync`/`OpenCreatorAsync` do not implement the dirty-phone
  recovery (`SaveDraftSheet`/`GalleryPicker` detection, `DiscardExistingDraftOnEntry`) that YouTube's
  and TikTok's automations do, even though the catalog and the option exist for it — see
  `docs/instagram-automation.md` "Recovery from a dirty phone".
- `docs/configuration.md` and `docs/diagnostics.md` (this pass) and `docs/adding-a-platform.md`
  were "(coming)" placeholders in the plan/README and are filled in by this documentation pass;
  they were not present in the codebase before it.
