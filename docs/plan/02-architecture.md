# Architecture

## 1. Layering and dependency rule

Dependencies point inward only. Nothing below `Application` knows WinUI; nothing below `Platforms.*` knows YouTube; nothing outside `Infrastructure.Adb` knows `adb.exe` exists.

```
                    +------------------------------+
                    |  AtomikSocialFlow.App (WinUI) |  XAML views, App.xaml, DI bootstrap, drag-drop glue
                    +---------------+--------------+
                                    |
                    +---------------v--------------+
                    | AtomikSocialFlow.Presentation |  ViewModels (CommunityToolkit.Mvvm), no WinUI refs
                    +---------------+--------------+
                                    |
   +--------------------------------v-----------------------------------+
   |                    AtomikSocialFlow.Application                     |  use cases, workflow engine, ports
   +---------+-------------------------+--------------------+-----------+
             |                         |                    |
   +---------v----------+   +----------v-----------+  +-----v-----------------------+
   | Infrastructure     |   | Infrastructure.Adb   |  | Platforms.Android            |  UiDriver, screen detection,
   | (Persistence,      |   | (IAdbClient impl,    |  | (generic Android automation) |  selectors engine, text input
   |  Media probe,      |   |  process runner,     |  +-----+------------------------+
   |  Logging, Diag)    |   |  UiAutomator parser) |        |
   +---------+----------+   +----------+-----------+  +-----v------------------------+
             |                         |              | Platforms.Android.YouTube     |  YouTube screens, selectors JSON,
             |                         |              | (IMobilePlatformAutomation)   |  music matcher, audio mixer
             |                         |              +-----+------------------------+
             |                         |                    |
   +---------v-------------------------v--------------------v-----------+
   |                       AtomikSocialFlow.Domain                        |  entities, value objects, state machine, results
   +----------------------------------------------------------------------+
```

`Platforms.Android` depends on `Infrastructure.Adb` abstractions only (`IAdbClient`, `UiHierarchy`), not on the process runner. Future `Platforms.Android.Instagram` / `Platforms.Android.TikTok` sit next to YouTube and reuse `Platforms.Android`.

## 2. Solution layout

```
AtomikSocialFlow.slnx
Directory.Build.props            # net10.0, nullable, analyzers, warnings-as-errors, deterministic
Directory.Packages.props         # central package versions
global.json                      # SDK 10.0.404 pin
.editorconfig  .gitignore  LICENSE  README.md  CONTRIBUTING.md  SECURITY.md
.github/workflows/ci.yml
src/
  AtomikSocialFlow.Domain/
  AtomikSocialFlow.Application/
  AtomikSocialFlow.Infrastructure/            # persistence, media probe, logging, diagnostics bundle writer, file system
  AtomikSocialFlow.Infrastructure.Adb/
  AtomikSocialFlow.Platforms.Android/
  AtomikSocialFlow.Platforms.Android.YouTube/ # includes Selectors/youtube.selectors.json (embedded + user override)
  AtomikSocialFlow.Presentation/
  AtomikSocialFlow.App/                       # WinUI 3, unpackaged, self-contained win-x64
tests/
  AtomikSocialFlow.Testing/                   # shared fakes + fixture loader (FakeAdbClient, FakeDevice, FakePlatformAutomation, FakeFileSystem, FakeMusicCatalog, FakeClock, FakeProcessRunner)
  AtomikSocialFlow.Domain.Tests/
  AtomikSocialFlow.Application.Tests/
  AtomikSocialFlow.Infrastructure.Tests/
  AtomikSocialFlow.Infrastructure.Adb.Tests/
  AtomikSocialFlow.Platforms.Android.Tests/
  AtomikSocialFlow.Platforms.Android.YouTube.Tests/
  AtomikSocialFlow.Presentation.Tests/
  AtomikSocialFlow.Integration.Tests/          # real adb.exe, no device required (server start, empty device list, arg quoting round-trip via `adb shell echo` when a device exists is skipped)
  AtomikSocialFlow.Hardware.Tests/             # [Trait("Category","Hardware")] requires a real device; excluded in CI
  Fixtures/youtube/<app-version>/<screen>.xml  # recorded UI dumps + .png + activity.txt
docs/
  plan/01-requirements-and-risks.md ... 06-agents-and-roadmap.md   (planning baseline)
  architecture.md  adb-setup.md  android-setup.md  youtube-automation.md  adding-a-platform.md  updating-selectors.md  diagnostics.md
tools/
  record-fixture.ps1                           # wraps diagnostic mode capture for contributors
```

## 3. Technology choices

| Concern | Choice | Reason |
|---------|--------|--------|
| Runtime | .NET 10 (LTS), `net10.0-windows10.0.19041.0` for App/Presentation/Infrastructure (WinRT probe); plain `net10.0` for Domain/Application/Adb/Platforms | Installed; long support. Domain-side projects stay platform-neutral. |
| UI | WinUI 3 (Windows App SDK 2.5.x), unpackaged (`WindowsPackageType=None`), self-contained | Local dev app, simplest install. MSIX later. |
| MVVM | CommunityToolkit.Mvvm (source generators) | Standard, testable. |
| DI / hosting | Microsoft.Extensions.DependencyInjection + Options | Standard. |
| Logging | Serilog (file sink, rolling daily, 14 files) via `Microsoft.Extensions.Logging` abstractions | Structured, local. Application code only uses `ILogger<T>`. |
| Persistence | JSON files via `System.Text.Json`, `schemaVersion` field, migration pipeline; atomic write (temp + rename) | Simplest with a clean upgrade path. SQLite postponed until the catalog needs querying. |
| Video probe | WinRT `VideoProperties` primary, ffprobe optional backend | No mandatory external tool. |
| Tests | xUnit v3 on Microsoft.Testing.Platform (opt-in in global.json), Shouldly, NSubstitute (sparingly; hand-written fakes preferred), Microsoft.Testing.Extensions.CodeCoverage, FsCheck for escaping/matching properties | Permissive licenses; MTP is mandatory for `dotnet test` on the .NET 10 SDK. |
| Static analysis | .NET analyzers `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`, `TreatWarningsAsErrors`, `dotnet format` in CI | |
| CI | GitHub Actions `windows-latest`: restore, build, test (non-hardware), format check, coverage artifact | |

## 4. Key runtime components

### 4.1 Application ports (interfaces owned by Application)

- `IDeviceService` — observe device list, get info, select active device. (Adapter: `AdbDeviceService`.)
- `IVideoValidator` + `IVideoProbe` — validation rules vs. `VideoConstraints`.
- `IVideoTransferService` — push + scan + verify, progress reporting. (Adapter: `AdbVideoTransferService`.)
- `IMusicCatalog` — CRUD + search over local tracks.
- `IPlatformAutomationRegistry` — resolve `IMobilePlatformAutomation` by `Platform`.
- `IWorkflowStateStore` — persist / load `WorkflowSnapshot`.
- `IDiagnosticsCollector` — capture failure bundle.
- `ISettingsStore`, `IClock`, `IFileSystem`.

### 4.2 Workflow engine (Application)

`PrepareShortWorkflow` is a platform-independent step runner:

- Input: `PrepareShortRequest` (device serial, `VideoAsset`, `MusicSelection?`, `AudioMix`, `PublishMetadata`, `Platform`).
- Steps are `IWorkflowStep` instances ordered by the state machine. Each returns `StepOutcome`: `Completed`, `ManualActionRequired(ManualActionRequest)`, `Failed(WorkflowError)`.
- The engine transitions `WorkflowState` via `WorkflowStateMachine` (pure domain, table-driven) and emits `WorkflowProgress` events for the UI.
- `ManualActionRequired` pauses the engine; `ResumeAsync()` re-runs the step's verification (`IWorkflowStep.VerifyAsync`) before continuing, so "Continue" never trusts the user blindly when it can check.
- `CancelAsync()` cancels the token, awaits step cleanup, records `Cancelled`.
- Every step failure triggers `IDiagnosticsCollector.CaptureAsync(context)` before the engine reports `Failed`.

### 4.3 Platform abstraction (Domain + Application contract, implemented in Platforms.*)

See `03-domain-and-interfaces.md`. Capability flags decide which steps the engine schedules: a platform without `SupportsMusicSelection` simply has no music step.

### 4.4 Android automation core (Platforms.Android)

- `UiDriver` — high-level operations over `IAdbClient`: `WaitForAsync(selector)`, `TapAsync(selector)`, `TypeAsync(selector, text)`, `ScrollUntilAsync`, `ReadTextAsync`, `CurrentScreenAsync(IScreenCatalog)`. Refuses selectors marked forbidden.
- `SelectorCatalog` — loads `*.selectors.json`; a selector = name + ordered strategies + optional `forbidden` flag + optional `appVersionRange`.
- `ScreenDefinition` — a screen is recognized by activity name and/or a set of required selectors; `ScreenDetector` evaluates a dump against all screens and returns the best match with confidence.
- `AndroidTextInput` — escaping rules, chunking, ASCII / non-ASCII policy.

### 4.5 YouTube (Platforms.Android.YouTube)

- `YouTubeAndroidAutomation : IMobilePlatformAutomation` orchestrates page objects: `YouTubeHomeScreen`, `CreateSheet`, `ShortsEditorScreen`, `GalleryPickerScreen`, `SoundPickerScreen`, `VolumeSheet`, `UploadDetailsScreen`.
- `youtube.selectors.json` and `youtube.screens.json` embedded resources; a copy in `%LOCALAPPDATA%\AtomikSocialFlow\selectors\` overrides them (hot-fix path without rebuild).
- `YouTubeMusicMatcher : IMusicMatcher` — normalizes and scores picker rows against `MusicTrack`.
- `YouTubeAudioMixer : IAudioMixer` — slider strategies with verification.
- `YouTubeEntryStrategy` — `ShareIntentEntry` and `CreateButtonEntry`.

### 4.6 Diagnostics

`DiagnosticsBundleWriter` writes `%LOCALAPPDATA%\AtomikSocialFlow\diagnostics\<yyyyMMdd-HHmmss>-<step>\` containing `screenshot.png`, `hierarchy.xml`, `activity.txt`, `adb-log.txt`, `workflow-state.json`, `summary.md`. The same writer records fixtures from diagnostic mode into the tests fixture layout when the developer asks.

## 5. Data locations

```
%LOCALAPPDATA%\AtomikSocialFlow\
  settings.json          # adb path override, defaults (audio mix), last device, validation overrides
  catalog.json           # music catalog, schemaVersion
  state\workflow.json    # last workflow snapshot for resume
  logs\app-YYYYMMDD.log
  diagnostics\...
  selectors\             # optional overrides of embedded selector files
```

## 6. Publish-safety architecture (FR-12, R9)

1. `IMobilePlatformAutomation` has no publish / post / submit member. A reflection test enforces the naming rule on every type in `Platforms.*` public surface.
2. `WorkflowStateMachine` has no transition into `ManualPublish` from any automated step; `ManualPublish` is only recordable through `MarkPublishedManually` (a user command from the UI, informational only).
3. Selectors for the Publish / Upload button exist only to *recognize* the final screen and carry `"forbidden": true`; `UiDriver.TapAsync` throws `ForbiddenActionException` for them; a unit test proves it.
4. `FakePlatformAutomation` records every call; the acceptance test asserts no call name contains "publish".
