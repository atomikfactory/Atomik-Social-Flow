# TDD test plan

Rule: every production type is introduced by a failing test in the same commit series (RED -> GREEN -> REFACTOR). Test names read as specifications: `Method_Scenario_Expectation`. Hardware tests are `[Trait("Category","Hardware")]` and skipped unless `ASF_HARDWARE=1` and a device is attached.

## 1. Shared test doubles (tests/AtomikSocialFlow.Testing)

| Fake | Behaviour |
|------|-----------|
| `FakeProcessRunner` | Scripted responses keyed by argument prefix; can delay, hang (for timeout tests), emit stderr, honour cancellation, record invocations. |
| `FakeAdbClient` | In-memory device list (mutable during test to simulate plug / unplug), scripted shell results, push that reports progress and can fail at N %, canned hierarchy from fixture, records taps / swipes / text / keys. |
| `FakeDevice` | Builder for `DeviceInfo` / `AdbDevice` (Pixel 11 defaults, Android 17). |
| `FakePlatformAutomation` | Configurable outcomes per step (`Selected` / `NotFound`, `Applied` / `Unverified`, ...), records call log, exposes `Capabilities`; has NO publish member. |
| `FakeFileSystem` | In-memory files with size, readability flag, timestamps; asserts source file untouched. |
| `FakeMusicCatalog` | In-memory list. |
| `FakeClock`, `FakeVideoProbe`, `FakeDiagnosticsCollector`, `FakeWorkflowStateStore` | Trivial. |
| `FixtureLoader` | Loads `tests/Fixtures/youtube/<version>/<screen>.xml` into `UiHierarchy`. |

## 2. Unit tests by project

### Domain.Tests
- `Percentage`: accepts 0 / 100, rejects -1 / 101, equality.
- `AudioMix`: default is 100 / 30; construction validates both.
- `PublishMetadata`: empty title rejected; title 100 ok / 101 rejected; description 5000 ok / 5001 rejected; trimming; CRLF normalized.
- `MusicTrack`: blank artist / title rejected; `DisplayName`; platform references add without breaking equality; aliases.
- `VideoAsset`: orientation from dimensions; aspect ratio reduction (1080x1920 -> 9:16); square.
- `VideoValidator` (pure rules with `VideoConstraints`): each rule error vs. warning; unreadable file; unsupported container; oversize.
- `WorkflowStateMachine`: table-driven test for every valid transition; every invalid transition throws / returns error; **no transition to `ManualPublish` from any trigger other than `UserMarkedPublished`**; capability-driven skipping of Music / Audio states; `ReadyForReview` has no automated successor.
- `PlatformCapabilities`: YouTube defaults; a capabilities set with everything false is valid.

### Application.Tests
- `PrepareShortWorkflow_HappyPath_EndsReadyForReview` (AC-W1) with ordered call log assertion.
- `PrepareShortWorkflow_NeverPublishes` (AC-W2): reflection over `IMobilePlatformAutomation` + `FakePlatformAutomation` call log + state machine assertion.
- `MusicNotFound_PausesWithManualAction`, `Resume_AfterManualMusic_VerifiesThenContinues`, `Resume_WhenVerifyFails_StaysPaused`.
- `AudioUnverified_PausesWithExpectedValues`, `AudioApplied_LogsVerifiedValues`, `AudioUnverified_NeverLogsApplied`.
- `Cancel_DuringTransfer_StopsPushAndSetsCancelled`; `Cancel_WhilePaused_SetsCancelled`.
- `StepFailure_CapturesDiagnosticsBeforeReporting` (ordering asserted).
- `DeviceLost_MidWorkflow_FailsWithDeviceLost`.
- `CapabilityWithoutMusicAndAudio_SkipsThoseSteps` (AC-W8).
- `Progress_EmitsOneEventPerStepWithLabels`.
- `ResumeWorkflow_FromSnapshot_RedetectsScreen`; `ResumeWorkflow_ScreenMismatch_ReportsCannotResume`.
- Use cases: `ConnectDevice`, `SelectVideo` (validation wiring), `SelectMusic`, `SetMetadata`, `ConfigureAudio` (settings persistence), `CancelWorkflow`.
- `TransferVideo` use case: sanitized remote name; unique suffix on collision; verify size; scan + MediaStore ID; failure mapping.
- Retry policy: transient error retried N times with backoff via `FakeClock`; non-transient not retried.

### Infrastructure.Adb.Tests
- `AdbLocator`: override -> PATH -> LocalAppData -> not found.
- `DeviceListParser`: fixtures for `device`, `unauthorized`, `offline`, `no permissions`, multiple devices, daemon-start banner lines, empty list, Windows line endings.
- `ShellCommand` quoting: spaces, quotes, `$`, backticks, `&`, `;`, unicode; property test round-trip against a reference tokenizer.
- `AdbTextEscaper`: space -> `%s`, special chars escaped, chunking at 200 chars, non-ASCII detection.
- `AdbClient.ExecuteShell`: maps exit codes / stderr to `AdbErrorCode`; timeout -> `Timeout` and process killed; cancellation -> `Cancelled` and process killed; `error: device 'X' not found` -> `DeviceLost`; `more than one device` -> `MultipleDevices`.
- `PushFile`: progress parsing from adb output; failure at 50 % -> error and no success; remote path quoting.
- `UiHierarchyParser`: real fixture XML -> node tree; bounds parsing; attributes; malformed XML -> `ParseError`; empty dump -> retryable error.
- `CurrentActivityParser`: `dumpsys` fixtures for Android 14 / 15 / 16 / 17 formats.
- `TrackDevices`: stream parsing (hex length-prefixed frames) and fallback to polling when the command fails.

### Platforms.Android.Tests
- `SelectorCatalog`: load JSON, ordered strategies, version range filter, override file precedence, unknown selector error.
- `SelectorResolver`: each strategy against fixtures; first matching strategy wins; regex; class + index; no match -> null.
- `ScreenDetector`: fixtures -> expected screen, confidence, ambiguity handling.
- `UiDriver`: `Tap` sends tap at node center; `Tap` on forbidden selector throws `ForbiddenActionException` and sends nothing (AC-Y8); `WaitFor` polls with `FakeClock`, times out with diagnostics hook; `Type` focuses field, sends text, reads back; `ScrollUntil` swipes bounded times.
- `MediaStoreHelper`: builds `content call` / `content query` commands; parses `Row: 0 _id=123`.

### Platforms.Android.YouTube.Tests
- `YouTubeMusicMatcher`: exact; case; diacritics (`Atomík` vs `Atomik`); punctuation; `feat.` / `ft.`; artist-only match below threshold; multiple candidates -> best or `Ambiguous`; empty -> `NotFound`; threshold configurable.
- `YouTubeCapabilities`: flags and limits.
- Screen fixtures: Home, CreateSheet, GalleryPicker, ShortsEditor, SoundPicker, SoundResults, VolumeSheet, UploadDetails, FinalReviewWithPublish — each detected correctly (AC-Y1). Fixtures are recorded in Phase 13 and committed.
- `YouTubeAndroidAutomation` step methods against `FakeAdbClient` fed with fixture sequences: each step succeeds with the expected taps / text, and returns the right outcome when the expected screen does not appear.
- `YouTubeAudioMixer`: readable slider -> Applied with values; unreadable -> Unverified; verification mismatch -> Unverified with observed values.
- `NavigateToReview`: ends on `FinalReviewWithPublish` and issues zero taps on the forbidden selector.
- Reflection test: no public member in the YouTube assembly matches `/publish|post|submit|upload(?!Details|Intent)/i` (allow-list for the two nouns).

### Infrastructure.Tests
- `JsonStore<T>`: round-trip; atomic write leaves no temp files; corrupt file -> backup + default (AC-C4); migration chain v1 -> v2 sample.
- `MusicCatalogRepository`: CRUD + search (`Atomik` finds track).
- `SettingsStore`: defaults; partial file merges defaults.
- `DiagnosticsBundleWriter`: folder naming; all files present; tolerates missing screenshot; `summary.md` content.
- `VideoProbe` adapters: WinRT probe on a small committed sample clip; ffprobe adapter parses JSON fixture.
- Logging: sensitive-key redaction enricher (`token`, `password`, `authorization`) — proves NFR-04 logging rule.

### Presentation.Tests
- `MainViewModel`: `PrepareCommand.CanExecute` false until device + valid video + metadata valid; true when all satisfied; disabled while running.
- Drop handling: single video accepted; multiple rejected; non-video rejected.
- Progress steps list mirrors `WorkflowProgress` events with labels from the platform.
- Manual action panel shows title / instructions / expected value; Continue calls `Resume`; Cancel calls `Cancel`.
- Failure shows diagnostics path.
- `DeviceViewModel`: states -> display strings; multiple devices -> picker visible.
- `CatalogViewModel`: add / remove / validate.
- `DiagnosticsViewModel`: each command invokes the right `IAdbClient` member on the selected serial.

## 3. Integration tests (real adb.exe, no device required)
- `AdbLocator` finds the installed adb.
- `adb version` runs and parses.
- `ListDevices` returns an empty (or actual) list without throwing; daemon start banner tolerated.
- Timeout test with `adb shell sleep 10` is **hardware** (needs a device); without a device use `adb wait-for-device` with a 1 s timeout to prove kill-on-timeout.
- `ShellCommand` quoting round-trip via `adb shell echo` (hardware).

## 4. Hardware tests (Pixel 8 first then Pixel 11, `ASF_HARDWARE=1`)
- Device discovery reports Pixel model and Android version.
- Push 5 MB sample, verify size, scan, MediaStore ID returned, pull back and compare hash, then delete the pushed test file (test-owned files only).
- Screenshot returns a PNG with device resolution.
- UI dump parses with > 10 nodes.
- Launch YouTube -> current activity contains `com.google.android.youtube`.
- Each YouTube step from AC-Y2 to AC-Y7 as a guided test that stops at review and requires the tester to back out manually (test never publishes; test video is a 5 s color bar clip).
- `hardware-test-log.md` records date, YouTube version, Android build, results.

## 5. Coverage and quality gates
- coverlet collector, threshold enforced in CI for Domain / Application / Platforms.YouTube (>= 85 %), report uploaded as artifact.
- Mutation-style sanity: the publish-safety tests must fail if a `PublishAsync` member is added to `IMobilePlatformAutomation` (verified once manually during Phase 6 and documented).
