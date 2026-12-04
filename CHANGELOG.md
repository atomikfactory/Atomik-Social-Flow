# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.1] - 2026-12-04

### Changed

- Updated the .NET SDK to 10.0.404, the Windows App SDK to 2.7.0, and other packages to their latest minor and patch
  versions. No changes to features.

## [0.1.0] - 2026-12-03

First release. Tested on a Pixel 11 Pro and a Pixel 8 with Android 17; see `docs/hardware-test-log.md`.
Scheduled YouTube release has not been tested on a phone yet.

### Fixed

- **YouTube 21.47.483 (auto-updated) failed every run at "Open app"**: Create now opens the gallery sheet directly and
  skips the Shorts camera. Both routes are accepted. Verified on the Pixel 11 Pro.
- **A phone lying on its side failed the YouTube run at the details page**, which rotated to landscape and pushed "Show
  more" off screen. The phone is now kept in portrait while the app drives it, and the user's rotation setting is put back
  when the run ends or pauses (after a crash or a pulled cable, the next run puts it back).
- Opening a platform app no longer turns the phone's auto-rotate on: `monkey`, which did, is replaced by `am start`.
- Copies of the same video no longer pile up on the phone: a transfer removes earlier copies that are at least 24 hours
  old, only inside the app's own folder. Younger copies are kept, because another platform may still be uploading them.
- **TikTok 47.1.3 (auto-updated on 2026-09-25) failed every run at music**: "Selector 'sound.searchButton' did not
  resolve against the current screen". The sound sheet's search icon lost its "Search" label, the search box and
  the selected-row icons changed their short ids or lost their labels, and opening the sheet now makes TikTok attach
  a sound by itself. The search icon is found by its place at the end of the tab row, the search box as the screen's
  only text field, and the selected row by its icons, none of them relying on TikTok's short ids, which change every
  release. Verified on the Pixel 11 (TikTok 47.1.3): search, OCR match, audio mix, caption and visibility left at
  TikTok's default ("Everyone").

- **A locked phone failed the run, and in a multi-platform run the only way on was Continue, which skipped to the
  next platform** (YouTube locked, the batch went on to TikTok). The run now checks for the lock screen before every
  step on the phone. If the phone is locked, or locks during a step, the run pauses with ACTION REQUIRED "Unlock your
  phone" instead of failing. After unlocking, "I did it — continue" retries the exact step it was on, on the same
  platform. The app still never unlocks the phone itself.
- **Instagram muted the video's own audio as soon as music was added**, so a Reel prepared with a track lost
  its narration; the clip's Volume option then greys out and opens nothing (the survey's "I9"). The mixer now
  unmutes the video track from its audio toggle at the timeline start, then sets the clip volume and reads it
  back (Pixel 11 Pro, Instagram 448).
- Instagram's volume slider moves by the drag distance wherever the drag starts, and the mixer started every drag
  on the slider's exclusive right edge, where it missed the slider: the music volume never changed. Drags now
  start inside the slider and learn its pixels-per-point scale from the first read-back.
- Instagram's main feed was never recognised as Home (the catalog expected `InstagramMainActivity`; the real feed
  is `.activity.MainTabActivity` with a tab bar), so every Instagram run failed at "Open app". Home is now defined
  by its tab bar, from a recording.
- Instagram's first timeline of an account opens under a full-window "Swipe up or down to adjust preview size /
  Got it" hint that hides the timeline from the screen dump; it is now recognised and dismissed.
- Instagram left its caption editor open (keyboard up, "OK" in the action bar; Back only hides the keyboard,
  which comes back), and a caption ending in a hashtag kept a suggestion dropdown open that swallowed the next
  tap. The caption is now closed with "OK" after ending a trailing tag with a space.
- TikTok's hashtag suggestion list covers the post page when the caption ends with a hashtag; the tap meant for
  "Who can view this post" picked a suggestion instead ("#TextToSpeech" became "#Text To Speech") and the
  visibility was never set. A trailing tag now gets a space first, which closes the list.
- YouTube 21.37.42 on the Pixel 11 opens the Shorts editor straight after the gallery's Next, with no trim
  screen; the run waited 15 s for a trim screen and failed. Either screen is now accepted.
- Screens with a playing video preview (Instagram's Reels timeline, YouTube's trim screen, TikTok's feed) make
  `uiautomator dump` give up ("could not get idle state"), which left the automations tapping blind; on
  Instagram's timeline the blind tap closed the timeline. When uiautomator is not idle, the on-device helper
  (`asf.Dump`, same dex as the clipboard helper) now reads the hierarchy without the idle wait.
- The on-device helper was re-pushed only when its size changed; it is now compared by SHA-256, so an older
  helper of the same size can never stay in place.
- Every app instance left its `adb track-devices` process running after it closed (the device watcher was started
  with no cancellation). The window now cancels it on close, and the process runner places that long-lived process
  in a kill-on-close Windows job object, so it also dies if the app crashes (silent breakaway keeps the shared adb
  server out of the job). The UI end-to-end test asserts no adb process outlives the app.
- The Debug file log recorded the clipboard helper's argument, which is the typed text base64-encoded; it is now
  redacted like `input text` chunks.
- YouTube could not find the transferred video in its gallery ("Node not found after 3 scroll
  attempts", first seen on a Pixel 11 Pro): `adb push` keeps the PC file's modification time, and
  YouTube's "Recents" grid sorts by it, so a Short rendered days before the run sorted below every
  newer photo on the phone. The transfer now resets the file's time on the phone before MediaStore
  indexes it, so the video is always the newest item, and a gallery miss now names the video.
- The field log could go completely silent for an entire run: Serilog swallows a file sink's open
  failure internally, so if `logs\app-YYYYMMDD.log` happened to be held open by something else (a
  previous session's sink still closing, an antivirus scan, ...) at the exact moment a run started,
  every file-logged line for that run was silently lost while the run itself worked fine — a real
  reinstalled-app session logged nothing from 08:36 to 08:50 even though its in-memory ring buffer
  had the events all along. `LoggingSetup` now probes whether today's file can actually be opened
  before wiring up the file sink and, if not, falls back to a distinctly-named file for that run,
  recording why in the ring buffer (and hence in any diagnostics bundle) so the fallback is never
  itself silent. The file log also now runs at `Debug` by default instead of `Information` — almost
  everything the platform automations log is at `Debug`, so a field log without it said nothing
  about why a step failed — with `adb shell input text <chunk>`'s typed-text argument always redacted
  in the trace, and the file bounded by both size and count so the extra verbosity can't grow
  unbounded. See `docs/configuration.md` ("The file log") and `docs/diagnostics.md`; overridable via
  the new `ASF_LOG_LEVEL` environment variable.
- `CompositeVideoProbe`'s primary (WinRT) probe rejected any video path built with forward slashes
  (`C:/Users/.../clip.mp4`) with "the specified path is invalid", even though `File.Exists` and
  every other .NET file API on that same path work fine — `StorageFile.GetFileFromPathAsync` needs a
  normalized Windows path, so such paths always fell through to the slower `ffprobe`. `WindowsMediaVideoProbe` now normalizes with `Path.GetFullPath` before calling into WinRT.
- **TikTok's volume sliders mis-set on a Pixel 11 Pro**: a live run asked to set Original=100%/Sound=30%
  and got back "Slider scan read 50%/50%" — Original stayed at 50%, Sound landed near 29%. Two bugs
  compounded: `TikTokSliderPixelScanner` classified the empty track's light grey as the thumb (indistinguishable
  from a plain "near-white" check), so every scan read ~50% regardless of the real thumb position; and the
  tap itself was computed from the raw `SeekBar`'s bounds rather than its *drawn* track, which Android
  insets from those bounds by the widget's own padding — at fraction 1.0 this also put the tap exactly one
  column past the right edge of the screen, where it was silently dropped. The scanner now classifies only
  the red fill and the grey empty track, inferring the thumb as the gap between them and reporting its
  position as a fraction of the drawn track (not the raw bounds); `TikTokAudioMixer` scans a fresh
  screenshot for the drawn track's real extents before every tap (falling back to a documented per-device
  heuristic if the scan fails) and clamps every tap inside both the track and the screen. Verified against
  a real Pixel 11 Pro screenshot fixture (`tests/Fixtures/tiktok/46.9.3/VolumeSheet/pixel-scan.txt`), which
  now reads back Original ≈50% / Sound ≈29% — the same capture the old scanner misread as "50%/50%".
- A run started with **no track** ("None — the video keeps its original audio") hung on "Running"
  for ever: the music step still ran, handed the null selection to the YouTube automation, and the
  resulting exception escaped the workflow loop into the async command. The engine now skips the
  music and audio-mix steps when the draft has no track, and any step that throws ends the run as
  `Failed` (`Workflow.StepCrashed`) with diagnostics instead of leaving it running. The Prepare
  page's step list mirrors the skip.
- The track chosen for the run was silently cleared by any catalog change (add, edit, remove) or
  search keystroke: the picker dialog's list was bound two-way to the selection, and every rebuild
  of the filtered list pushed a null selection into the model, even while the dialog was closed.
  The list now only forwards real picks. Found because the UI test's catalog tour left the run with
  no track. The catalog page's "Add" also no longer selects the new track (that is the picker's
  "Add and use this track"); managing the list must not change what Prepare is about to use.
- YouTube recovery on a dirty phone: the "Discard edits / Save as draft" sheet's selectors resolved by
  resource id first, and on YouTube 21.37.47 those ids point the other way round, so the "discard
  existing drafts" setting would have tapped **Save as draft**. Both selectors now resolve by
  content-desc only, pinned by fixture tests. The camera-close sheet ("Delete / Save and exit /
  Cancel") that follows "Discard edits" is now recognised and handled the same way.
- Music catalog page: the per-row **Edit** and **Remove** buttons did nothing. Their commands were
  bound with `{Binding ..., ElementName=Root}` inside the ListView item template, which WinUI 3
  does not resolve (the template has its own namescope). The buttons now raise `Click` handlers in
  the page code-behind that forward the row's track to `MusicViewModel`'s commands. The UI
  end-to-end test now adds, edits and removes a throwaway track through those row buttons.
- Typing a real title/description always fell back to "ACTION REQUIRED: enter it yourself" on every
  platform: `adb shell input text` cannot deliver non-ASCII characters (it throws on Android 17 for
  anything outside printable ASCII), and the WinUI multi-line description box writes a lone `\r` for
  Enter, which `AdbTextEscaper` also rejected outright. `PublishMetadata.Create` and
  `AdbClient.SendTextAsync` now normalize `\r\n`/a lone `\r` to `\n`, and non-ASCII text (accents,
  curly quotes, em dashes, emoji, ...) is typed by setting the device's clipboard through a small
  on-device helper (`tools/android-helper`, embedded as a ~3 KB dex, pushed to
  `/data/local/tmp/asf-clip.dex` once per device per run) run with `app_process` as the shell user,
  then `KEYCODE_PASTE` — see `docs/adb-setup.md` and `docs/youtube-automation.md` for details. The
  plain-ASCII `input text` path is unchanged.
- TikTok music selection could only ever match a track already surfaced by the sound sheet's
  Favorites/Recent/For You tabs: TikTok's own search results render no text anywhere in the
  accessibility tree (survey T5), so a track not yet favourited always fell through to a manual
  action. `SelectMusicAsync` now falls back to TikTok's search when the tabs find nothing: it types
  the query, then reads each visible result row's text column with Windows' offline OCR (validated
  against a real screenshot — masking a small note-glyph icon that otherwise OCRs as a stray
  character) and matches it the same way a tab's rows are matched, including a truncated-title prefix
  match for titles TikTok's UI cuts short with an ellipsis. The fallback is only active when an OCR
  engine is registered (the shipped WinUI app); without one, behaviour is unchanged.

### Added

- **Scheduled YouTube release (FR-20)**: pick a date and time on the Prepare page and the app schedules the Short in
  YouTube, verifies the time twice, then taps "Upload Short" itself. Opt-in per run; other platforms still stop for you.
  Not yet verified on a phone.
- **Instagram is private by default too (FR-14)**: before the review screen the share screen's "Audience" row is
  set to **Close Friends**, the most restrictive audience a reel offers, and read back from its radio and the row
  (`InstagramCapabilities.RestrictsVisibility` is now true; if it cannot be confirmed the run pauses).
- `PlatformRunHardwareTests`: runs one platform's whole prepare flow on the attached phone with a Debug log file,
  replayable real metadata (`ASF_HARDWARE_METADATA`) and track (`ASF_HARDWARE_TRACK`), never discarding drafts
  unless asked. The UI end-to-end test can now drive a multi-platform batch (`ASF_UI_PLATFORMS`) with real
  title/description text (`ASF_UI_TITLE`, `ASF_UI_DESCRIPTION_FILE`).
- **Instagram Reels and TikTok platforms** (`AtomikSocialFlow.Platforms.Android.Instagram`,
  `AtomikSocialFlow.Platforms.Android.TikTok`), registered next to YouTube. Both open their editor
  directly on the transferred clip through the share intent; Instagram searches and selects audio,
  sets the music volume by dragging its slider and reading the value back, enters the caption and
  stops on the "New reel" screen with the share button visible; TikTok matches a sound from the
  sound sheet's Favorites / Recent / For You tabs (its search results are not exposed to automation),
  sets the volume sliders with a pixel read-back, enters the description, sets "Who can view this
  post" to **Only you** and stops on the post page with Post visible. Post / Share / "Your Story"
  controls are forbidden at the selector level. Selectors were written from fixtures recorded on the
  Pixel 8 (TikTok 46.9.3, Instagram 447.0.0.55.81); unit-tested, hardware verification pending.
- **`IScreenTextRecognizer`**, an offline-OCR abstraction for UI state that carries no text anywhere in
  the accessibility tree (`AtomikSocialFlow.Infrastructure.Adb.Abstractions`), implemented with
  `Windows.Media.Ocr` in `AtomikSocialFlow.Infrastructure` (`AddInfrastructure`) and consumed today by
  TikTok's sound-search fallback (above); `UiDriver.TapPointAsync` for tapping controls that are
  `clickable="false"` at every level of the tree, discovered by this same fallback.
- **Platform choice on the Prepare page**: chips for every registered platform, cards that follow
  the selected platform's capabilities (Title vs Caption, music, audio mix), platform-aware step
  labels, remembered in settings (`lastPlatforms`).
- **Save as draft** as an optional run finish (`lastFinish`): after the review screen is confirmed
  the automation taps the platform's own Save-draft control (YouTube "Save draft", Instagram "Save
  draft", TikTok "Drafts") and ends the run in `DraftSaved`. Saving a draft is not publishing; the
  publish controls stay forbidden.
- **Private by default**: before the review screen the automation sets the platform's most private
  visibility and reads it back (YouTube: Private, confirmed by screenshot pixels because the picker
  exposes no state; TikTok: Only you). If it cannot confirm it, the run pauses instead of reporting
  "Ready for review".
- **Several platforms in one push** (`PrepareBatchWorkflow`): the selected platforms run one after
  the other; with the stop-at-review finish the batch pauses after each platform for the user to
  publish on the phone; with Save as draft there is no pause. (Multi-select UI lands in the next entry.)
- Shared infrastructure for the new platforms: `AndroidIntent.ShareVideo`, raw-pixel screenshots
  (`IAdbClient.CaptureRawScreenshotAsync`), `UiDriver.DragAsync` / `ReadPixelAsync`, and one selector
  catalog per platform (`UiDriverFactory.Create(serial, catalog)`).

- YouTube 21.37.47 fixtures `CameraCloseSheet` and a re-recorded `DiscardEditsPrompt`; visibility-picker
  fixtures under `tests/Fixtures/youtube-pending/` for the planned "always Private" rule (FR-14).
- `docs/plan/09-tiktok-instagram.md`: read-only UI survey of TikTok 46.9.3 and Instagram
  447.0.0.55.81 on the Pixel 8 with recorded fixtures under `tests/Fixtures/tiktok/` and
  `tests/Fixtures/instagram/`, and the implementation plan for both platforms (awaiting validation).
- Project scaffolding: solution skeleton, `Directory.Build.props`, central package
  management, `global.json`, `.editorconfig`, `.gitignore`, `.gitattributes`.
- Design contract under `docs/plan/`: requirements and risks, architecture, domain and
  interfaces, acceptance criteria, test plan, and agent/roadmap breakdown.
- Open-source project files: `LICENSE` (GPL-3.0-or-later), `README.md`, `CONTRIBUTING.md`,
  `SECURITY.md`, `CODE_OF_CONDUCT.md`.
- Issue templates (bug report, YouTube UI changed) and a pull request template.
- `docs/README.md` index of the documentation set.
- Domain layer: value objects and entities (`Percentage`, `AudioMix`, `PublishMetadata`,
  `MusicTrack`, `VideoAsset`/`VideoConstraints`/`VideoValidator`, `PlatformCapabilities`,
  `DeviceInfo`), the table-driven `WorkflowStateMachine`, and `Result<T>`.
- Application layer: the `PrepareShortWorkflow` step engine (transfer -> open app -> open
  creator -> select video -> music -> audio -> metadata -> ready for review), every use case
  (`ConnectDevice`, `SelectVideo`, `TransferVideo`, `SelectMusic`, `ConfigureAudio`,
  `SetMetadata`, `CancelWorkflow`, `ResumeWorkflow`), the platform/ADB/persistence ports, and
  `RetryPolicy`.
- ADB infrastructure (`AtomikSocialFlow.Infrastructure.Adb`): `IAdbClient`/`AdbClient`,
  `AdbLocator` (override -> PATH -> `%LOCALAPPDATA%\Android\Sdk\platform-tools` ->
  `%ANDROID_HOME%`/`%ANDROID_SDK_ROOT%` -> legacy Program Files location), the process runner,
  device-list/UI-hierarchy/current-activity parsers, `AdbDeviceService`, and
  `AdbVideoTransferService` (push, MediaStore scan and verification, sanitized remote naming).
- Persistence, logging, and diagnostics (`AtomikSocialFlow.Infrastructure`): JSON-backed
  `ISettingsStore`/`IMusicCatalog`/`IWorkflowStateStore` with schema versioning and
  corrupt-file backup/recovery, Serilog rolling-file logging with a ring-buffer sink,
  `DiagnosticsBundleWriter` (automatic failure-bundle capture), `FixtureRecorder`, and
  WinRT/ffprobe video probing.
- Generic Android automation (`AtomikSocialFlow.Platforms.Android`): `UiDriver`, the JSON
  selector catalog and strategy resolver, `ScreenDetector` (including stacked-layer priority),
  Android text input handling, and the forbidden-selector guard
  (`ForbiddenActionException`).
- YouTube automation (`AtomikSocialFlow.Platforms.Android.YouTube`): the full
  `IMobilePlatformAutomation` implementation and page objects for every screen from `Home`
  through `UploadDetailsReadyForReview`, `youtube.selectors.json`, `YouTubeMusicMatcher`
  (normalized, weighted token-overlap scoring with an ambiguity margin),
  `YouTubeAudioMixer` (tap-by-fraction with read-back correction), the `CreateButtonEntry`
  strategy, and the selector-override directory for iterating without a rebuild.
- Publish-safety architecture: no publish/post/submit/upload member on
  `IMobilePlatformAutomation`, `forbidden`-flagged selectors enforced by `UiDriver` before any
  ADB call, no automated state-machine transition into `ManualPublish`, and a reflection test
  (`PublishSafetyReflectionTests`) that fails the build on any new publish-shaped public name.
- WinUI 3 app (`AtomikSocialFlow.App`) and `AtomikSocialFlow.Presentation`: device panel,
  video drop zone/picker, music catalog editor, audio mix and metadata entry, the workflow
  progress list with an ACTION REQUIRED (manual action) panel, settings, and a diagnostics
  page (screenshot, UI dump/element list, current activity, test tap/swipe/text, launch
  YouTube, record fixture, test transfer) — unpackaged, self-contained `win-x64`, composed in
  `CompositionRoot`.
- Hardware test suite (`AtomikSocialFlow.Hardware.Tests`, `[Trait("Category","Hardware")]`,
  excluded from CI, gated on `ASF_HARDWARE=1`/`ASF_HARDWARE_SERIAL`/`ASF_HARDWARE_VIDEO`) and
  `docs/hardware-test-log.md`.
- Recorded YouTube UI fixtures for every screen in the v1 flow
  (`tests/Fixtures/youtube/21.37.42/`) from the Phase 13 hardware survey
  (`docs/plan/07-youtube-ui-survey.md`).
- New documentation: `docs/adb-setup.md`, `docs/android-setup.md`,
  `docs/youtube-automation.md`, `docs/updating-selectors.md`, `docs/architecture.md`,
  `docs/adding-a-platform.md`, `docs/diagnostics.md`, `docs/configuration.md`, and
  `tools/record-fixture.ps1`.
- Windows installer: `installer/AtomikSocialFlow.iss` (Inno Setup; per-user install without
  admin rights, Start Menu shortcut, in-place upgrade that removes the previous version first,
  uninstall that asks before deleting `%LOCALAPPDATA%AtomikSocialFlow`), built by
  `tools/build-installer.ps1` (self-contained win-x64 publish, pinned Inno Setup compiler fetched
  from NuGet when not installed, portable zip, `SHA256SUMS.txt`), smoke-tested by
  `tools/test-installer.ps1`, and produced for every `v*` tag by the `Release` workflow as a
  draft GitHub release. User guide: `docs/installing.md`.
- Visual Studio publish profile `win-x64.pubxml` matching the installer's publish output.

### Changed

- **A failed music step no longer stops the run** (user decision 2026-09-28, `docs/plan/11`). When TikTok or
  Instagram cannot select the music because of an automation error (a control not found, a timeout, a crash), the
  run saves a diagnostics bundle, leaves the music picker (removing any sound the app attached by itself), skips the
  volume step and goes on to the caption. The step rail shows both steps as skipped (violet), and the review message
  and the batch summary say "Music not added on …" with the track to add by hand before publishing. "Not found" and
  "ambiguous" still pause so you can pick the sound on the phone; a locked phone still pauses on "Unlock your phone";
  YouTube is unchanged (a YouTube music failure still fails the run).
- **TikTok keeps its own default visibility** (user decision 2026-09-28, plan 11 D6): the run no longer opens
  "Who can view this post" or picks "Only you"; the post stays at TikTok's default ("Everyone can view this post"),
  read back for the log only. YouTube (Private) and Instagram (Close Friends) still set their most private option.
- README rewritten from a "planned features" list to the current, hardware-verified state:
  what works today, the quick-start commands, and an explicit distinction between
  hardware-verified and unit/fixture-tested behavior.
- `docs/README.md` index updated to point at the now-existing operational docs instead of
  "(coming)" placeholders.

### Removed

- **CI/CD**: `.github/workflows/ci.yml` and `.github/workflows/release.yml` (2026-09-28, user
  decision). Building, testing, formatting, coverage thresholds, and producing a release are now
  manual steps a maintainer runs locally; see `CONTRIBUTING.md` "Releasing" and `docs/testing.md`.

### Fixed

Three issues were found only once the automation ran against a real, unscripted device
session (`docs/hardware-test-log.md`, 2026-09-21/22) and are now handled:

- **Trim-screen preview/idle race**: `uiautomator dump` never idles while the trim screen's
  video preview is animating (survey S3), and dump retries at the ADB layer multiplied an
  already-long wait. The preview is now paused *before* the dump is attempted (not after
  detecting the screen), and `AdbClient` no longer retries a not-idle dump itself — `UiDriver`
  decides.
- **Duplicated, prematurely-detected sound search results**: the results screen was detected
  as soon as the (still-empty) results list existed, and every result row appeared twice in
  the dump (an outer non-clickable container plus a clickable inner row with the same
  description), causing two copies of the best match to tie into `Ambiguous`. Screen
  detection now waits up to 15 s for at least one parsable row, and rows are deduplicated by
  description, preferring the clickable node.
- **Unhandled "Continue your draft video?" prompt**: an interrupted prior run left a draft, and
  entering the creator showed an Android alert the automation didn't recognize, landing on an
  `Unknown` screen. A `DraftPrompt` screen and fixture were added; by default the automation
  stops and asks the user (discarding a draft is destructive), with an opt-in
  `DiscardExistingDraftOnEntry` option to tap "Start over".
- **Published app crashed at startup** (`dotnet publish`, and therefore anything built from its
  output, including the installer): the WinUI targets only add the compiled XAML (`*.xbf`) to the
  build's copy-to-output items and the PRI targets write `AtomikSocialFlow.App.pri` straight into
  the build folder, so neither reached the publish output and the app died in
  `Microsoft.UI.Xaml.dll` with `0xC000027B` before any managed code ran. The App project now has
  a `PublishWinUIXamlPayload` target that mirrors those files into the publish output;
  `tools/test-installer.ps1` checks they are installed and that the installed app starts.
- **"No device connected" although `adb devices` listed the phone**: `adb track-devices` on
  Windows separates serial and state with a TAB and writes CRLF line endings while its frame
  length header counts LF-only bytes. `DeviceListParser` split on spaces only (every device was
  dropped) and `AdbClient` consumed exact header lengths (one stray `\r\n` per line then broke the
  stream after the first frame). Both fixed, with a test built from the real captured stream.
- **View models mutated UI-bound state from background threads**: every `await` in the
  Presentation layer used `ConfigureAwait(false)`, so `ObservableCollection` and observable
  property updates after it (catalog reload at startup, "Add track", video validation, settings,
  workflow resume check) ran off the UI thread, which WinUI rejects; the fire-and-forget startup
  task then failed silently and the "Add track" flyout appeared to do nothing. View models now
  stay on the UI thread's synchronization context; only `DeviceViewModel` (device stream) and
  `WorkflowViewModel` (progress events) marshal explicitly through `IDispatcher`. A source-scan
  test in `Presentation.Tests` keeps `ConfigureAwait(false)` out of the other view models.

### Added (UI)

- **Video preview**: the drop zone shows the selected video in a `MediaPlayerElement` with compact
  transport controls (play/pause/seek) once it has been validated.
- `docs/plan/08-ui-redesign.md`: the proposed modern UI redesign, to be validated before
  implementation.
- **Device picker never connected**: choosing a device in the ComboBox only set the selection; the
  service binding, status line and Prepare guard were wired to a command the UI never invoked, so
  Prepare stayed disabled. Every list refresh also cleared and refilled the rows (the picker
  "blinked" each time adb re-scanned a stale emulator slot) and rows had no text when adb had not
  reported a model. Now: one usable device is selected automatically even next to offline or
  unauthorized entries; several usable devices show a picker whose selection connects, survives
  refreshes, and is remembered across runs; rows read "Model · serial · state".
- **adb path override was never applied**: the Settings value was saved but the locator was
  composed without it. It is now read at startup (a restart applies a change, and Settings says so
  after saving).

### Added (second end-user feedback round)

- Video preview: explicit Play/Pause button (label follows the real playback state), tap-to-toggle
  on the video, looping, and "Open in player" for a full-size check in the default video app.
- "To prepare: connect a device · choose a valid video · enter a title" shown next to the disabled
  Prepare button, mirroring its guard exactly; "Remove selected" for catalog tracks; a placeholder
  making it clear that music is optional; "N characters left" counters.
- Launch with a video path argument to pre-select it; `ASF_DATA_ROOT` to redirect the data folder.
- `tests/AtomikSocialFlow.Ui.Tests`: UI Automation end-to-end test of the built app (device, preview
  playback, add track, metadata, Prepare, and optionally the full run to "Ready for review" on the
  phone). See `docs/testing.md` "UI end-to-end tests".
- **Prepare stayed disabled with everything filled in**: the view models were registered as
  transients, so `WorkflowViewModel` composed its own private copies of the Device/Video/Music/
  AudioMix/Metadata view models while the page bound to `MainViewModel`'s copies; the Prepare
  guard never saw the user's input. Found by the UI end-to-end test on the published build (the
  unit tests build the view models by hand and could not see it). They are singletons now, with a
  DI-level test that types a title and checks the guard reacts.
- **"Discard edits / Save as draft" sheet blocked every run** (YouTube 21.37.47): pressing Back to
  reach Home from an interrupted Shorts session shows that sheet, and Back on it only cancels, so
  the recovery loop never reached Home ("Screen 'Home' was not reached … 'Unknown'"). New
  `DiscardEditsPrompt` screen (fixture recorded from the device) handled like the draft prompt:
  stop with guidance by default, tap "Discard edits" with the "discard existing drafts" setting.
- **Home unreachable from the previous run's review screen**: launched there, YouTube walks through
  screens the catalog does not know and exits to the launcher after five Back presses. Open-app
  recovery now ends with a last resort: with the "discard existing drafts" setting, YouTube is
  force-stopped and relaunched cold on Home; without it, the run stops with guidance telling the
  user to bring YouTube to Home.
- Hardware test classes share one xunit collection (`[Collection("Phone")]`) so they run one at a
  time: they all drive the same phone, and the end-to-end run's recovery force-stopped YouTube
  under the open-app test while the classes ran in parallel.

### Changed (UI redesign, docs/plan/08-ui-redesign.md, validated 2026-09-22)

- New shell: custom title bar with the device status pill always visible, **top navigation**
  (Prepare · Music catalog · Diagnostics · Settings), a dark **synthwave palette** (navy-to-purple
  background, hot-pink primary action, cyan status, violet emphasis, yellow warnings), flat cards
  with thin borders, Segoe Fluent Icons; minimum window 960×720.
- **Prepare page** replaces the Main page: six numbered step cards (Phone, Video, Music, Audio mix,
  Title and description, Prepare) with a check mark per satisfied step, a 9:16 drop zone that
  becomes the preview, chips for duration/resolution/orientation/size, sliders with live
  percentages and a reset, character counters, the blockers line, elapsed time, a progress rail
  with per-step glyphs, and the ACTION REQUIRED expected value in a copyable box. Music is picked
  through a dialog (search, list, or add-and-use), and clearly marked optional.
- **Music catalog page**: search, add, edit (artist/title, keeping id and aliases), remove,
  Import/Export JSON, empty state, track count.
- **Settings page**: the resolved `adb.exe` path as the app itself finds it (or the reason it is
  missing) with Open folder / Check again / Browse…, default mix sliders, the draft switch with a
  plain explanation, data folder with Open, About. The Prepare page shows an "adb.exe was not
  found" bar with a jump to Settings instead of a silent "No device connected".
- **Diagnostics page**: two-pane layout (screen and input tests left, elements and raw XML right),
  a command row on top, and the screenshot privacy note as an info bar.
- Presentation: `MusicViewModel` gained search/edit/import/export, `SettingsViewModel` adb status
  and folder commands, `DeviceViewModel` adb-missing state, `AudioMixViewModel` reset,
  `VideoViewModel` `HasAsset`/Clear, `WorkflowViewModel` elapsed time; `IFilePicker` gained JSON
  and executable pickers, `IShellLauncher` `OpenUrl`. 12 new unit tests.
- **Locked phone detected up front**: a phone that dozed off between runs made every screen
  detect as Unknown and the run fail after a minute; the open-app step now checks the keyguard
  first and stops with "wake and unlock the phone, then Retry" (same guidance path as the draft
  prompt).
