# Domain model, state machine and interfaces

Signatures below are design sketches (the contract), not implementation. Agents may add members only through the orchestrator.

## 1. Domain model (AtomikSocialFlow.Domain)

```
Platform            : enum { YouTube, Instagram, TikTok }        // Instagram/TikTok values reserved, no implementations
PlatformCapabilities: record (Platform, SupportsMusicSelection, SupportsAudioMixing, SupportsTitle, SupportsDescription,
                              SupportsDrafts, SupportsManualReview, TitleMaxLength, DescriptionMaxLength, VideoConstraints,
                              RestrictsVisibility = false)   // FR-14 (2026-09-22, "keep it private if in doubt"): true = the automation forces the platform's most private visibility before review; false only when the platform offers no such control
VideoConstraints    : record (AllowedContainers, MaxDuration, MaxFileSizeBytes, MinShortSide, PreferredAspectRatio,
                              RequireVertical:bool)              // YouTube v1: mp4/mov/webm/3gp, 180 s, 9:16 preferred, vertical=warning
VideoAsset          : record (FilePath, FileName, SizeBytes, Duration, Width, Height, Container, Orientation, AspectRatio)
VideoValidationResult: record (IsValid, Errors: [ValidationIssue], Warnings: [ValidationIssue])
MusicTrack          : record (TrackId, Artist, Title, PlatformReferences: Map<Platform, PlatformTrackReference>, Aliases:[string],
                              Album?, Notes?)                    // PlatformTrackReference(PlatformTrackId?, Url?) — extension point
MusicSelection      : record (Track: MusicTrack, Mode: Automatic|ManualAssisted, Query: string)  // Query = "Artist Title" by default
AudioMix            : record (OriginalVolume: Percentage, AddedMusicVolume: Percentage)  // Percentage value object 0..100; Default = (100,30)
PublishMetadata     : record (Title, Description) with validation against PlatformCapabilities
DeviceInfo          : record (Serial, Model, Manufacturer, AndroidVersion, SdkLevel, State: DeviceState, TransportId)
DeviceState         : enum { Device, Unauthorized, Offline, NoPermissions, Unknown }
DeviceVideoReference: record (RemotePath, MediaStoreId?, ContentUri?, SizeBytes)
ShortDraft          : aggregate (Platform, VideoAsset, MusicSelection?, AudioMix, PublishMetadata) — validated input to PrepareShort
WorkflowState       : enum (see §2)
WorkflowStatus      : enum { Idle, Running, Paused, Completed, Failed, Cancelled }
ManualActionRequest : record (Kind, Title, Instructions, ExpectedValue?, ResumeState)  // Kind: SelectMusic | SetAudioMix | ConfirmScreen | EnterText
WorkflowError       : record (Code, Message, Step, DiagnosticsPath?)
WorkflowSnapshot    : record (RunId, State, Status, Draft, DeviceSerial, DeviceVideo?, PendingAction?, UpdatedAt)
Result<T> / Result  : lightweight result type used at all boundaries; exceptions only for programmer errors
```

Invariants (tested):
- `Percentage` rejects < 0 or > 100.
- `PublishMetadata` rejects empty title, title > `TitleMaxLength`, description > `DescriptionMaxLength`; trims whitespace; normalizes line endings.
- `MusicTrack` requires non-blank Artist and Title; `DisplayName` = `"{Artist} - {Title}"`.
- `VideoAsset.Orientation` derives from Width/Height; `AspectRatio` reduces to lowest terms.

## 2. Workflow state machine

States (in canonical order):

```
Disconnected -> DeviceConnected -> VideoSelected -> VideoTransferred -> YouTubeOpened(*) -> ShortsCreatorOpened(*)
-> VideoSelectedInYouTube(*) -> MusicSelection -> AudioConfiguration -> MetadataEntry -> ReadyForReview  ||  ManualPublish (user-recorded only)
                                                                                                        ||  DraftSaved (FR-13, only when the run was started with Finish = SaveDraft)
```

(*) Platform-neutral names in code: `PlatformAppOpened`, `CreatorOpened`, `VideoSelectedInPlatform`. The UI shows platform-specific labels ("Opening YouTube...").

Transition table (pure, in `WorkflowStateMachine`):

| From | Trigger | To |
|------|---------|----|
| Disconnected | DeviceDetected | DeviceConnected |
| DeviceConnected | VideoValidated | VideoSelected |
| VideoSelected | TransferCompleted | VideoTransferred |
| VideoTransferred | AppOpened | PlatformAppOpened |
| PlatformAppOpened | CreatorOpened | CreatorOpened |
| CreatorOpened | VideoPicked | VideoSelectedInPlatform |
| VideoSelectedInPlatform | MusicStepEntered (if SupportsMusicSelection) else skip | MusicSelection / AudioConfiguration / MetadataEntry |
| MusicSelection | MusicSelected (auto or manual-confirmed) | AudioConfiguration (or MetadataEntry if !SupportsAudioMixing) |
| AudioConfiguration | AudioConfigured (verified or manual-confirmed) | MetadataEntry |
| MetadataEntry | MetadataEntered | ReadyForReview |
| ReadyForReview | UserMarkedPublished | ManualPublish |
| ReadyForReview | DraftSaved (raised by `SaveDraftStep` only when `ShortDraft.Finish == RunFinish.SaveDraft` and `SupportsDrafts`) | DraftSaved |
| MusicSelection | MusicSkipped (raised only by the engine, docs/plan/11 2026-09-28: a failed music step recovered by leaving the platform's music picker instead of stopping the run) | MetadataEntry, unconditionally — AudioConfiguration is skipped too, whatever `SupportsAudioMixing` says |
| any active | DeviceLost / StepFailed | (status Failed, state unchanged) |
| any active | Cancelled | (status Cancelled) |

Orthogonal `WorkflowStatus` carries Running / Paused (with `ManualActionRequest`) / Failed / Cancelled so the state itself always reflects the last *achieved* milestone. There is no trigger from any automated step to `ManualPublish` and no state after it. `DraftSaved` (added 2026-09-22) is a terminal state reachable only from `ReadyForReview`, so the review screen is always confirmed before a draft control is tapped; `ShortDraft` carries `RunFinish Finish` (`StopAtReview` default, `SaveDraft`).

`WorkflowTrigger.MusicSkipped` (added 2026-09-28, docs/plan/11) is raised only by `PrepareShortWorkflow` itself — never by a step's own `Triggers` list — when a failed `MusicSelectionStep` recovers by asking `IMobilePlatformAutomation.LeaveMusicPickerAsync` to leave whatever music/sound screen is showing instead of stopping the run (user decision 2026-09-28: "if [music selection] failed, it should not stop the workflow and move to the next step"). Unlike the ordinary `MusicSelected` transition, `(MusicSelection, MusicSkipped) -> MetadataEntry` ignores `SupportsAudioMixing` entirely: the engine also advances past `AudioConfigurationStep` when this run has one, since there is no added music left to balance. A lost device, a locked phone, or a platform that reports `MusicPickerExit.Unsupported` (or fails `LeaveMusicPickerAsync` itself) never fire this trigger — those keep the pre-2026-09-28 behaviour (fail with the original error, or pause on `UnlockDevice`) unchanged. See `docs/architecture.md` §3 for the full recovery sequence.

## 3. Platform interfaces (Application contracts)

```csharp
public interface IMobilePlatformAutomation
{
    Platform Platform { get; }
    PlatformCapabilities Capabilities { get; }

    Task<Result<PlatformSession>> OpenAppAsync(DeviceInfo device, CancellationToken ct);
    Task<Result> OpenCreatorAsync(PlatformSession s, DeviceVideoReference video, CancellationToken ct);   // may use video for intent entry
    Task<Result> SelectVideoAsync(PlatformSession s, DeviceVideoReference video, CancellationToken ct);
    Task<Result<MusicSelectionOutcome>> SelectMusicAsync(PlatformSession s, MusicSelection selection, CancellationToken ct);
    Task<Result<MusicVerification>> VerifyMusicSelectedAsync(PlatformSession s, MusicSelection selection, CancellationToken ct);
    Task<Result<MusicPickerExit>> LeaveMusicPickerAsync(PlatformSession s, CancellationToken ct);   // docs/plan/11 (2026-09-28): default interface member, called only after a Failed music step; default returns Unsupported (YouTube keeps failing as before)
    Task<Result<AudioMixOutcome>> ConfigureAudioMixAsync(PlatformSession s, AudioMix mix, CancellationToken ct);
    Task<Result<AudioMixVerification>> VerifyAudioMixAsync(PlatformSession s, AudioMix mix, CancellationToken ct);
    Task<Result<MetadataOutcome>> EnterMetadataAsync(PlatformSession s, PublishMetadata metadata, CancellationToken ct);
    Task<Result<ReviewReadiness>> NavigateToReviewAsync(PlatformSession s, CancellationToken ct);  // stops where Publish is visible, never taps it
    Task<Result<DraftOutcome>> SaveDraftAsync(PlatformSession s, CancellationToken ct);            // FR-13: only after ReviewReadiness.Ready; taps the platform's own Save-draft control, never Publish
    Task<Result<PlatformScreen>> DetectCurrentScreenAsync(PlatformSession s, CancellationToken ct); // for resume + diagnostics
}

MusicSelectionOutcome : Selected(matchedLabel, score) | NotFound(query, candidates) | Ambiguous(candidates) | Unsupported
MusicPickerExit       : BackInEditor | BackInEditorWithSound(soundLabel) | Unsupported   // docs/plan/11 (2026-09-28): TikTok/Instagram implement BackInEditor(WithSound); YouTube never overrides the member, so it always reports Unsupported
AudioMixOutcome       : Applied(verifiedMix) | Unverified(reason, observed?) | Unsupported
MetadataOutcome       : Entered(verifiedTitle, verifiedDescription, verifiedVisibility?) | PartiallyEntered(missing)   // FR-14: platforms whose capabilities declare RestrictsVisibility must report the confirmed most-private option ("Private", "Close Friends", ...) or list "visibility" among the missing items. TikTok does not declare RestrictsVisibility (plan 11 D6, 2026-09-28) and leaves verifiedVisibility null.
ReviewReadiness       : Ready(screenName) | NotReady(reason)
DraftOutcome          : Saved(screenAfter) | Unverified(reason) | Unsupported     // Unverified = control tapped but the platform did not leave the creation flow as expected

public interface IPlatformAutomationRegistry { IMobilePlatformAutomation Get(Platform p); IReadOnlyList<PlatformCapabilities> All(); }
public interface IMusicMatcher  { MatchResult Match(MusicTrack track, IReadOnlyList<MusicCandidate> candidates); }   // pure, testable
public interface IAudioMixer    { Task<Result<AudioMixOutcome>> ApplyAsync(UiDriver ui, AudioMix mix, CancellationToken ct); }
```

Deliberately absent: `PublishAsync`, `PostAsync`, `UploadAsync`, `SubmitAsync`. `SaveDraftAsync` was added on 2026-09-22 (user decision, FR-13); it is the **only** member allowed to act on a control that sits next to a publish control, and it must return `Unsupported` immediately when `Capabilities.SupportsDrafts` is false.

## 4. ADB interfaces (Infrastructure.Adb, abstraction consumed by Platforms.Android and Application adapters)

```csharp
public interface IAdbClient
{
    Task<Result<IReadOnlyList<AdbDevice>>> ListDevicesAsync(CancellationToken ct);
    IAsyncEnumerable<IReadOnlyList<AdbDevice>> TrackDevicesAsync(CancellationToken ct);      // adb track-devices; falls back to polling
    Task<Result<DeviceInfo>> GetDeviceInfoAsync(string serial, CancellationToken ct);          // getprop ro.product.model, ro.build.version.release/sdk
    Task<Result<ShellResult>> ExecuteShellAsync(string serial, ShellCommand cmd, AdbOptions? o, CancellationToken ct);
    Task<Result<PushResult>> PushFileAsync(string serial, string localPath, string remotePath, IProgress<TransferProgress>? p, AdbOptions? o, CancellationToken ct);
    Task<Result> PullFileAsync(string serial, string remotePath, string localPath, AdbOptions? o, CancellationToken ct);
    Task<Result> LaunchActivityAsync(string serial, AndroidIntent intent, CancellationToken ct);
    Task<Result<Screenshot>> TakeScreenshotAsync(string serial, CancellationToken ct);         // exec-out screencap -p
    Task<Result<UiHierarchy>> DumpUiHierarchyAsync(string serial, CancellationToken ct);       // exec-out uiautomator dump /dev/tty, parsed
    Task<Result<string>> GetCurrentActivityAsync(string serial, CancellationToken ct);         // dumpsys activity / window
    Task<Result> SendTapAsync(string serial, Point p, CancellationToken ct);
    Task<Result> SendSwipeAsync(string serial, Point from, Point to, TimeSpan duration, CancellationToken ct);
    Task<Result> SendTextAsync(string serial, string text, CancellationToken ct);              // escaping handled inside
    Task<Result> PressKeyAsync(string serial, AndroidKey key, CancellationToken ct);
}

AdbDevice     : record (Serial, State: DeviceState, Product?, Model?, Device?, TransportId?)
ShellCommand  : value object built from argument list; quoting is its responsibility (never string concat at call sites)
ShellResult   : record (ExitCode, StdOut, StdErr, Duration)
AdbOptions    : record (Timeout, RetryPolicy?)
AdbException  : never thrown across the boundary; failures are Result errors with AdbErrorCode { AdbNotFound, NoDevices, Unauthorized, Offline, MultipleDevices, Timeout, Cancelled, CommandFailed, DeviceLost, ParseError }

internal interface IAdbProcessRunner   // the only type that starts adb.exe; faked in tests
{ Task<ProcessResult> RunAsync(string adbPath, IReadOnlyList<string> args, TimeSpan timeout, Stream? stdoutSink, CancellationToken ct); }

public interface IAdbLocator { Result<string> Locate(); }   // settings override -> PATH -> %LOCALAPPDATA%\Android\Sdk\platform-tools -> Program Files
```

`UiHierarchy` is a parsed tree of `UiNode` (class, resourceId, text, contentDesc, bounds, clickable, enabled, scrollable, index, children) with query helpers used by `UiDriver`. Parsing is pure and fixture-tested.

## 5. Selector format (data contract for R1)

```json
{
  "schemaVersion": 1,
  "app": "com.google.android.youtube",
  "appVersionRange": ">=19.0",
  "selectors": {
    "home.createButton":   { "strategies": [ { "contentDesc": "Create" }, { "resourceId": "com.google.android.youtube:id/fab" } ] },
    "sound.searchField":   { "strategies": [ { "className": "android.widget.EditText", "textRegex": "Search.*" } ] },
    "details.publishButton": { "forbidden": true, "strategies": [ { "textRegex": "^(Upload|Publish|Post)$" } ] }
  },
  "screens": {
    "ShortsEditor": { "activityRegex": ".*Shorts.*|.*Creation.*", "requiredSelectors": ["editor.addSoundButton"], "anySelectors": ["editor.nextButton"] }
  }
}
```
