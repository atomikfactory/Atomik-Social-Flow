# Hardware test log

Each entry records a run of the hardware suite (`ASF_HARDWARE=1`) or a manual end-to-end run against a real phone. Keep entries factual: device, app versions, what passed, what failed, what changed as a result.

## 2026-09-21 / 22 — Pixel 8, first end-to-end runs

- Device: Google Pixel 8 (serial redacted), Android 17 (SDK 37), 1080x2400 @ 420 dpi, dark mode, en-US.
- YouTube app: 21.37.42. Windows host: Windows 11 Pro 26200, .NET SDK 10.0.400, adb 36.0.2.
- Test clip: 6 s, 1080x1920 H.264/AAC colour bars (5.25 MB) generated with ffmpeg.

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| ADB hardware suite (6 tests) | pass | — | — | — |
| E2E run 1 | fail after 3 m 39 s | `SelectVideoInPlatform`, waiting for `TrimScreen` | The trim screen opens with the preview playing; `uiautomator dump` never idles (11 s per attempt) and the code only paused the preview *after* detecting the screen. Client-level dump retries (4) multiplied the wait. | Pause the preview blindly before waiting for the trim screen; skip the tap when the "Play" overlay shows it is already paused; ADB client no longer retries not-idle dumps (the driver decides). |
| E2E run 2 | paused (manual action) at `MusicSelection` | Sound search results, `Ambiguous` | (a) The results screen is detected as soon as the empty results list exists, before rows load. (b) Every row appears twice in the dump (outer container + clickable inner row with the same description), so the two copies of the best match tied. | (a) Wait up to 15 s for at least one parsable row. (b) Deduplicate rows by description, preferring the clickable node. Also re-locate the tapped row by its "title, channel" prefix instead of exact bounds, because the clickable row shrinks when the add button appears. |
| E2E run 3 | fail at `OpenCreator` | After tapping Create: `Unknown` screen | Interrupted runs left a draft; YouTube showed "Continue your draft video?" (Continue / Start over). | New `DraftPrompt` screen + fixture. Default: stop with `Automation.DraftPromptShown` and tell the user (discarding a draft is destructive). Opt-in `DiscardExistingDraftOnEntry` taps "Start over"; the hardware test enables it. |
| E2E run 4 | **pass** (about 2 m) | `ReadyForReview` | — | — |

Run 4 verified on the phone afterwards: `UploadActivity` resumed, caption "ASF hardware run - do not publish", description with two lines, sound "Atomik Circus (2004) Trailer" replaced by the matched track, volume 100 % / 30 % read back by the mixer during the run, "Upload Short" visible and never tapped.

Observed timings (run 4): transfer 4 s, open app 4 s, open creator ~12 s, select video (gallery -> trim -> editor) ~30 s, music search + selection ~25 s, audio ~10 s, metadata ~20 s.

Open items from these runs:

1. The description row is still located by position (3rd NAF row); it worked on this account. Keep the `DescriptionEditor` verification.
2. The fallback preview tap point (540, 1200) is specific to 1080x2400. Re-derive on the Pixel 11.
3. Non-ASCII titles were not exercised (the run used ASCII only).
4. Unit-test coverage: no fixture-driven end-to-end test for `SelectVideoAsync` yet.

## 2026-09-22 (afternoon) — Pixel 8, first end-user install and second feedback round

- Device: Google Pixel 8 (serial redacted), Android 17 (SDK 37), awake and unlocked, dark mode, en-US.
- YouTube app: **21.37.47** (moved from 21.37.42 since the morning run). Windows host as above; adb 36.
- Test clip: 6 s, 1080x1920 H.264 + 440 Hz sine AAC (115 KB), `ffmpeg -f lavfi -i smptebars=size=1080x1920:rate=30 -f lavfi -i sine=frequency=440 -t 6`.
- adb also listed a stale `emulator-5562 offline` slot the whole time; `ASF_HARDWARE_SERIAL` was set.

Context: the user installed the app from the new installer and reported "Device not connected",
a dead "Add track" popup, no video preview, a "blinking" device picker and a permanently disabled
Prepare button. None of these were hardware-layer defects (see `CHANGELOG.md` for the fixes: the
`track-devices` parser, view models mutating bound state off the UI thread, the picker selection
never binding), but the hardware runs below found one more.

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| ADB hardware suite (6 tests) | pass | — | — | — |
| Automation suite run 1 (`DetectCurrentScreen`, `OpenApp`) + E2E run 1 | **fail** (both `OpenApp` and E2E) after ~1 min | `OpenApp`: `Screen 'Home' was not reached`, last detected `Unknown` | The phone was left inside the Shorts creator by an interrupted earlier session. Pressing Back there makes YouTube show the **"Discard edits / Save as draft / Cancel"** sheet; Back on the sheet only cancels it, so the recovery loop's five Back presses never reached Home and the sheet was not a known screen. | New `DiscardEditsPrompt` screen and `discardEdits.*` selectors (fixture recorded from this state, `tests/Fixtures/youtube/21.37.47/DiscardEditsPrompt`), handled in `OpenAppAsync`: default = stop with the same ACTION-REQUIRED guidance as the draft prompt; with `DiscardExistingDraftOnEntry` = tap "Discard edits". Two fixture tests + the detection matrix now cover both app versions. |
| E2E run 2 (production composition, discard on) | **pass** (2 m 33 s) | `ReadyForReview` | — | — |
| Automation suite run 2 `OpenApp` | fail, then fixed in the test | Stopped deliberately on the sheet (`Automation.DraftPromptShown`) because the test used the production default | Test phones only ever hold test leftovers | The hardware test now opts into discarding, like the E2E test. |
| UI end-to-end run 1 (`tests/AtomikSocialFlow.Ui.Tests`, published build) | fail at 16 s | "PreviewPlayer" not found | `MediaPlayerElement` has no UI Automation peer | Test observes the controls that share the preview's visibility and the real Play/Pause state instead. |
| UI end-to-end run 2 | fail at 18 s | Selected track not readable from the ComboBox | A WinUI ComboBox reports its header ("Track") as its UIA name | Added the "Will search YouTube for: Artist - Title" line under the picker (also a UX improvement); the test reads that. Device connected, video summary, preview play/pause, and the "Add track" flyout all passed through the real UI in this run. |
| UI end-to-end run 3 | fail at 19 s | Prepare disabled, blockers text still listed all three prerequisites although device, video and title were fine | **View models registered as transients**: `WorkflowViewModel` composed private copies of the Device/Video/Metadata view models, the page bound to `MainViewModel`'s copies; the guard never saw the user's input. Invisible to unit tests, which build the view models by hand. This is the user's original "Prepare stays disabled" report. | Singletons + a DI-level test that types a title and checks the guard. |
| UI end-to-end run 4 | drove the whole flow to the review screen (state file: `ReadyForReview`), then failed reading the success bar | `Name` is not a supported UIA property on `InfoBar` | Test reads descendants' text instead. |
| Hardware suite run 3 (right after UI run 4, phone on the review screen) | E2E **pass**; `OpenApp` fail at 1 m 04 s | Launched on the review screen, Back walks through unknown screens and exits to the launcher; and the two hardware classes ran **in parallel** against one phone, so the E2E's recovery force-stopped YouTube under the `OpenApp` test | Last-resort recovery added to `OpenAppAsync`: with the discard setting, force-stop and relaunch YouTube cold (validated live: review screen → Home in 33 s); without it, stop with guidance. Hardware assembly now runs one test at a time. |
| **UI end-to-end run 5** (published build, all fixes) | **pass** (2 m 36 s) | "Ready for review" bar shown in the app; phone on the review screen with the test Short, nothing published | — | — |
| **Hardware suite run 4** (one shared xunit collection, started from the review screen) | **9 / 9 pass** (3 m 05 s): ADB suite, screen detection, open-app recovery (review screen → force-stop → Home), and the end-to-end workflow to `ReadyForReview` | — | — | — |

Observed timings (E2E run 2): transfer 3 s, open app (with discard) ~10 s, creator ~12 s, select video ~30 s, music ~25 s, audio ~10 s, metadata ~20 s. The UI-driven run adds ~10 s of UI steps before Prepare.

Open items from these runs:

1. Back from the upload-details review screen goes through screens the catalog does not know (the force-stop fallback covers it; recording those screens as fixtures would let Back recovery work without a restart).
2. The stale `emulator-5562 offline` adb slot makes every device list two entries; the app now auto-selects the only usable device, but `adb kill-server` clears the slot for good.
3. YouTube moved a minor version mid-day without any selector breaking; the fixture set now spans two versions (21.37.42 and 21.37.47).

## 2026-09-22 (evening) — Pixel 8, UI redesign verification

- Same device and host as above; YouTube 21.37.47.

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| UI end-to-end run 6 (redesigned app, published build, with workflow) | UI steps **pass** (device pill, six step cards, preview play/pause, track dialog add-and-use, title, Prepare enabled, tour of Catalog/Diagnostics/Settings with screenshots); workflow **fail** at 1 m 13 s | `OpenApp`: `None of the screens [Home, DiscardEditsPrompt] was reached`, last detected `Unknown` | The phone had **dozed off and locked** between runs (`mWakefulness=Dozing`, `KeyguardShowing=true`); every dump was System UI's lock screen. The secure keyguard cannot be dismissed over adb. | `UiDriver.IsDeviceLockedAsync` (`dumpsys window` → `KeyguardShowing`) checked first in `OpenAppAsync`; the run now stops immediately with "wake and unlock the phone, then Retry" instead of a minute of Back presses. Unit-tested; the on-phone re-run needs the phone unlocked by its owner. |
| UI end-to-end run 7 (redesigned app, without workflow) | **pass** (9 s) | — | — | — |

Open item: keep the phone awake for unattended runs (Developer options → "Stay awake" while charging, or `adb shell svc power stayon usb`, which changes a phone setting and is therefore left to the owner).

After the owner unlocked the phone:

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| **UI end-to-end run 8** (redesigned app, published build, with workflow) | **pass** (2 m 48 s) | "Ready for review" bar in the app, "Took 2:26" on the Prepare card, all 13 rail steps Done; phone on the review screen, nothing published | — | — |
| **Hardware suite run 5** (right after, from the review screen) | **9 / 9 pass** (3 m 08 s) | — | — | — |

## 2026-09-22 (evening): visibility survey, discard-sheet ids, camera-close sheet

Pixel 8 (serial redacted), Android 17, **YouTube 21.37.47**, phone unlocked by the owner on request.

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| **Hardware E2E run 9** (`EndToEndPrepareShort`, 6 s colour-bars clip) | **pass** (2 m 28 s) | review screen, nothing published | — | — |
| Manual survey from the review screen: Visibility row → "Set visibility" | recorded | — | The picker's rows (Publish now / **Public** / **Unlisted** / **Private** / Schedule) are **NAF** ViewGroups like the details rows: no text, no `checked` state in the tree. The details row itself shows "Visibility / Private" plus a lock icon on screen only. | Read-back by screenshot: the selected option's radio centre pixel at x=94 is bright (241,241,241), the others dark (15,15,15), before and after selecting Private. Fixtures `VisibilityPicker`, `VisibilityPickerPrivate`, `UploadDetailsPrivate` under `tests/Fixtures/youtube-pending/21.37.47/` until the `VisibilityPicker` screen exists in the catalog (FR-14, `docs/plan/09` §5.3). |
| Back-out from the review screen (survey clean-up) | reached the "Discard edits / Save as draft / Cancel" sheet | — | **Resource ids were the opposite of the catalog's assumption**: `close_bottom_sheet_reshoot` carries desc "Discard edits", `close_bottom_sheet_exit` carries "Save as draft". `discardEdits.discard` resolved by id first, so `DiscardExistingDraftOnEntry` would have tapped **Save as draft** (saving a draft, never publishing). | Both selectors now resolve by content-desc only; `SelectorCatalog_DiscardEditsSheet_DiscardAndSaveDraftResolveToDifferentNodesByDescription` and a tap-bounds assertion in `OpenAppAsync_DiscardEditsSheetShowing_WithDiscardOption_TapsDiscardEditsAndReachesHome` pin it. Fixture `DiscardEditsPrompt` (21.37.47) re-recorded from this sheet. |
| Camera close after "Discard edits" | a **second sheet**: "Delete / Save and exit / Cancel" (same `close_bottom_sheet_*` ids, `reshoot` = Delete) | — | "Discard edits" drops the edits but leaves the clip in the project, so closing the camera asks again; the recovery loop did not know this sheet and would have fallen through to force-stop (or stopped with guidance). | New screen `CameraCloseSheet` + selectors `cameraClose.*`; `OpenAppAsync` handles it like the discard sheet (stop with guidance by default, tap **Delete** under `DiscardExistingDraftOnEntry`, then Back out of the empty camera). Fixture `CameraCloseSheet` (21.37.47); 4 new unit tests, 68/68 green. **Hardware re-verification of the new path is still owed** (the fix was made after the run; the next E2E from a dirty phone exercises it). |

Phone left on YouTube Home, project deleted, nothing saved as a draft.

### Later the same evening: republished build, UI end-to-end runs

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| **Hardware suite run 6** (after the recovery fix) | 8 / 9 pass; **E2E fail** at 1 m 45 s | `AudioConfiguration`: `Screen 'VolumeSheet' was not reached within 15 s`, last detected `ShortsEditorWithSound` | Transient: tapping the Volume button by hand right after opened the sheet with the expected ids (`volume_panel_root`, two `track_gain`s). No code involved in the fix touched this path. | None; the same step passed in E2E run 9 (before) and run 10 (after). Worth a retry-once in `ShortsEditorScreen.TapVolumeAsync` if it recurs. |
| **Hardware E2E run 10** (started from the dirty phone left by the failure: editor with sound) | **pass** (2 m 57 s) | review screen | — | The new recovery path did its job on hardware (the run could only reach Home through the discard and camera-close sheets). |
| **UI end-to-end run 9** (republished app, with workflow, from the dirty phone) | UI steps pass; workflow **fail**: "did not reach 'Ready for review' within 6 minutes" | app log: `OpenAppAsync: discarding ... with 'Discard edits'` then `... with 'Delete'` (both new paths **confirmed on hardware**), then nothing; snapshot: state `MusicSelection`, status `Running`, **`musicTrack: null`** | Two bugs: (1) the picker dialog's ListView was bound two-way to the selected track, so the catalog tour's add/edit/remove (each rebuilding the filtered list) pushed a null selection into the model while the dialog was closed — confirmed by UI run 11, where the fixed catalog "Add" still lost the selection and the new end-of-tour assertion caught it in 23 s; (2) a draft with no track still ran `MusicSelectionStep`, which handed a null selection to `SelectMusicAsync` (`ArgumentNullException`), and the workflow loop only catches cancellation, so the exception escaped into the async command and the app stayed "Running" for ever. Phone left on the editor with "Add sound". | Engine skips music and audio-mix steps when `Draft.Music` is null and converts a throwing step into `Failed` (`Workflow.StepCrashed`); the picker list's SelectedItem is one-way and only real picks reach the model; catalog page "Add" no longer selects; the UI test asserts the selection survives the tour. |
| **UI end-to-end run 10** (same build, retry) | same failure, same snapshot | — | Same as run 9 (the fix was not in the build yet). | — |
| **UI end-to-end run 11** (build with the engine skip + catalog "Add" fix) | **fail** in 23 s at the new end-of-tour assertion: "the catalog tour changed the selected track" | Prepare page showed "No track" after the tour | The picker dialog's ListView was bound **two-way** to `Music.SelectedTrack`; every rebuild of `FilteredTracks` (add / edit / remove / search) made the hidden list push a null selection into the model. | `SelectedItem` is now one-way; only a real pick (`SelectionChanged` with an added item) reaches the model. |
| **UI end-to-end run 12** (build with the binding fix) | **fail** in 50 s | `WaitFor("SaveSettingsButton")` after opening Settings: `COMException: Operation timed out (0x80131505)` from UI Automation | The failure screenshot shows the Settings page fully rendered; a UIA tree query timed out (desktop busy). Not reproduced. | None (retry). If it recurs, wrap `Find` in a bounded retry on `COMException`. |
| **UI end-to-end run 13** (same build, retry) | **pass** (3 m 08 s) | "Ready for review" bar; phone on the review screen, nothing published | — | Recovery from the leftover editor confirmed once more in the log ("Discard edits", then "Delete"); music found; audio mix verified 100 / 30; catalog tour left the selection intact. |

Gate status for the code as of the end of this session: unit + format green (570 tests); hardware suite 8 / 9 (run 6, the one miss transient and re-passed twice in E2E); UI end-to-end with workflow green (run 13) against the published folder (`dotnet publish`; the Inno Setup installer was not rebuilt or smoke-tested — nothing under `installer/` changed).

| TikTok survey addendum (share intent → editor → Next → post page → "Everyone can view this post") | recorded | — | The "Who can view this post" sheet is in the accessibility tree (Everyone / Friends / Only you with icon descs); after "Only you" the post-page row reads "Only you can view this post". Session left with Back (no draft), phone on the launcher. *(Superseded 2026-09-28, plan 11 D6: the shipped automation no longer opens this sheet or selects "Only you" — this entry records what the hardware showed on 2026-09-22, not current behaviour.)* | Fixtures `tests/Fixtures/tiktok/46.9.3/WhoCanViewSheet` and `PostPageOnlyYou`; plan 09 §5.3 / T12. |

## 2026-09-23 — Pixel 11 Pro, first run on the new phone

- Device: Google Pixel 11 Pro (`grizzly`, serial redacted), Android 17, 1080x2410, a personal phone with a full camera roll.
- YouTube app: 21.37.42. Test clip: 6 s, 1080x1920 H.264/AAC colour bars generated with ffmpeg.

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| User's app run (DaVinci-rendered 40 s Short, file dated 2026-09-16) | **fail** after the transfer | `CreatorOpened` → `SelectVideoAsync`: "Node not found after 3 scroll attempts"; gallery showed "Recents" with camera photos from 2026-09-20 | `adb push` kept the PC file's mtime; MediaStore row had `date_added` = transfer time, `date_modified` = 2026-09-16, `datetaken` NULL. YouTube's "Recents" sorts by `date_modified`, so the video was a week deep, under every newer photo (survey S21). Never seen on the Pixel 8: its test clips were always freshly generated and it had no newer photos. | Transfer runs `touch <remotePath>` after the size check and before `scan_file`; a gallery miss now says "The transferred video '…' is not near the top of YouTube's gallery". Manual check: `touch` + `scan_file` on the stranded file moved `date_modified` to now and made it the first thumbnail. |
| **`GalleryOrderHardwareTests`** without the fix (clip backdated 7 days) | **fail** (1 m 08 s), as expected | first gallery screen did not contain the clip | Same as above. | — |
| **`GalleryOrderHardwareTests`** with the fix | **pass** (45 s) | first gallery screen shows the clip | — | Test backs out to Home and deletes its clip; production draft policy (never discards). |

Phone left on YouTube Home; both test clips removed; the user's own transferred Short left in `Movies/AtomikSocialFlow/`. The full E2E suite was not run on this phone: it enables `DiscardExistingDraftOnEntry`, which is only safe on a dedicated test phone.

### Later on 2026-09-23 — Pixel 11 Pro, the user's second run and the fix campaign (docs/plan/10)

The user's YouTube + TikTok batch after the gallery fix: YouTube selected the video but added no music and
failed the title/description; TikTok added no music and failed the caption ("These fields could not be entered
automatically: title"). TikTok and Instagram had never run end to end on hardware before. Every run below used
`PlatformRunHardwareTests` (one platform, Debug log to a file) unless noted; "real" = the user's DaVinci Short
(40 s, narration) and their real title/description (em dash, `\r` line breaks from the WinUI box).

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| User's batch, YouTube | fail | `CreatorOpened`: "Screen 'TrimScreen' was not reached" | YouTube opened the editor straight after gallery Next (no trim screen; S22). | Accept `TrimScreen` or `ShortsEditor`. |
| User's batch, text | paused | description / TikTok caption | `input text` cannot type non-ASCII (throws on Android 17) and the description held an em dash and `\r` breaks; TikTok's caption is the Description box. | Clipboard helper `asf.Clip` + `KEYCODE_PASTE`; CR/CRLF normalized (A-text). |
| TikTok run 1 | paused | audio mix: "Slider scan read 50%/50%" | Scanner took the white background and 240-grey track for the thumb; the 100 % tap landed at x = 1080, off-screen (T7a). | Scanner on the red/grey boundary, taps on the drawn track (A-volume). Afterwards: 98 % / 31 %. |
| TikTok, music | analysed | sound search | Results render without text (T5), so only Favorites/Recent/For You were searched; Godzilla was not there on the user's first run. | Windows OCR on each row's text column, ✓ tap (A-ocr). Verified with "Congratz": found by OCR, selected, run completed. |
| YouTube runs 2-4 | **pass** (ASCII, then real text) | review screen, Private, nothing published | — | Godzilla found by YouTube's search, volume 100/30 verified, title and full real description read back. |
| TikTok runs 2-4 | fail, then **pass** | post page | A caption ending in a hashtag opens a suggestion list; the visibility tap picked "#Text To Speech" and the sheet never opened (T14). | Space after a trailing tag. Pass: full real caption, "Only you", 98/31. *(Superseded 2026-09-28, plan 11 D6: TikTok no longer sets "Only you"; this row records the run as it happened on 2026-09-23.)* |
| Instagram run 1 | fail | "Instagram is on a screen the automation does not recognise" | Home defined as `InstagramMainActivity`; the feed is `MainTabActivity` (I13). | Home by tab bar; fixture. |
| Instagram run 2 | paused | music | Godzilla is not in Instagram's library (Atomik Circus has Congratz, Mirage, Notre Projet, Bow and Bass, Dreamer, Skyline). | None: correct pause. Later runs use Congratz. |
| Instagram runs 3-6 | fail / paused | timeline, volume | First timeline under a full-window hint (I14); later timelines play and never idle; the slider is relative and the drag started outside it (I15); adding music mutes the clip, so its Volume opens nothing (I16). | Hint screen; no-idle helper dump `asf.Dump`; relative drags; unmute via the video track's toggle. |
| Instagram runs 7-9 | pass, then **pass** with FR-14 | "New reel", Audience Close Friends | Caption editor left open ("OK"), a hashtag dropdown swallowing the "OK" tap (I17); Audience "Everyone" (I18). | Space + "OK"; Audience set to Close Friends and read back. Real Short, Congratz 30 %, narration unmuted at 100 %, real caption. |

Phone state after each run: the platform's review screen with test content, cleared by the next run (`ASF_HARDWARE_DISCARD=1` only
once the only leftovers were this session's own test sessions; the user approved discarding their one leftover YouTube draft). A
Close Friends choice made while surveying was set back to Everyone.

## 2026-09-28 — Pixel 11 Pro, TikTok 47.1.3 and the music-skip path (docs/plan/11)

TikTok auto-updated 46.9.3 → 47.1.3 on 2026-09-25. The user's YouTube + TikTok batch (09:17, 09:21): YouTube reached
its review screen; TikTok failed twice at music ("Selector 'sound.searchButton' did not resolve"). All runs below are
TikTok only (no YouTube run on the phone, at the user's request), with the user's real 28 s Short and real 600-character
caption, from `PlatformRunHardwareTests` unless noted.

| Run | Result | Where it stopped | Notes |
|-----|--------|------------------|-------|
| Orchestrator survey (adb, read-only taps inside the sound flow) | — | sound sheet, search, results, volume, editor | Search icon lost `content-desc="Search"` (`c5a` → `c5k`), search EditText `ht8` → `hvc`, selected-row icons lost their descriptions, TikTok applied "Drive" by itself when the sheet opened. Post page not surveyed (a manual tap on the editor's Next was blocked). Fixtures `tests/Fixtures/tiktok/47.1.3`. |
| A: "Atomik Circus - Sputnik" (not in Favorites/Recent) | **pass** (2 m 38 s) | post page, "Only you" (pre-D6 build) | Search icon via the id-free tab-row fallback, EditText by class, OCR match, ✓ tap, audio 98/31 (T7a tolerance), caption read back. |
| B: `ASF_HARDWARE_FAIL_MUSIC=1` (failure injected on the open sound sheet) | **pass** (1 m 42 s) | post page, "Everyone can view this post" | Real `LeaveMusicPickerAsync`: deselected TikTok's auto-applied sound, Back, editor "Add sound"; music and audio steps Skipped; one warning "Music not added on TikTok: …"; caption read back; visibility left at TikTok's default (D6). |
| C: UI end-to-end (`ASF_UI_PLATFORMS=TikTok`, app published to a scratch folder), "Atomik Circus - Space Conquest" | **pass** (2 m 36 s) | post page, "Everyone can view this post" | Through the real WinUI app. First attempt failed in the test itself (it always waited for the Title box, which TikTok-only hides); test fixed. |

Phone left on TikTok's post page with the user's Short, caption and "Space Conquest", visibility Everyone, nothing
posted. The leftover editor session of the failed 09:21 run was left with one Back (user approved discarding it; TikTok
showed no discard prompt). No YouTube or Instagram run on the phone this session.

## 2026-12-03 — Pixel 11 Pro, YouTube 21.47.483 and scheduled release (docs/plan/12)

YouTube auto-updated 21.37.47 → 21.47.483. The user's YouTube runs at 20:52 and 20:57 UTC
(`sample-short-04.mp4`) failed at `PlatformAppOpened`: "None of the screens
[ShortsCamera, DraftPrompt] was reached within 00:00:15. Last detected: 'GalleryPicker' (1.00)". A third run in
between was cancelled at `VideoSelected`.

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| User runs 20:52, 20:57 | fail | Create → gallery sheet | 21.47 opens "Create from gallery" directly from Create; the camera (and its gallery button) is skipped (S30). | Entry strategy accepts GalleryPicker as a direct outcome (plan 12 §4 YT). |
| Orchestrator survey (adb, manual taps; nothing uploaded) | — | gallery → editor (no trim) → details → visibility → Schedule → date/time dialogs → details | No separate Schedule button: the final control stays "Upload Short" (S40); time dialog moves when the keyboard opens and a stale tap dismisses it (S38); 4 stale copies of the video in the gallery (S42). | Fixtures `tests/Fixtures/youtube/21.47.483`; schedule path guarded by `ReleaseAuthorization` (plan 12 §3); stale-copy cleanup. |

Phone left on the launcher, YouTube force-stopped; the surveyed editor session was discarded ("Discard edits"), no draft saved, nothing uploaded.

### Plan 12 build, scheduling off (19:12 local, `PlatformRunHardwareTests`, generated 6 s clip, discard off)

| Run | Result | Where it stopped | Root cause | Fix |
|-----|--------|------------------|------------|-----|
| YouTube run 1 | **fail** (1 m 51 s) | `MetadataEntry`: "Screen 'UploadDetails' was not reached within 00:00:15. Last detected: 'Unknown'" | Phone on its side with auto-rotate on. The details page (`UploadActivity`) rotated to landscape (2410x1080), which pushes "Show more" off screen, so `details.showMore` does not resolve. | Portrait lock while the app drives the phone (run 4). |
| YouTube run 2 (auto-rotate turned off by hand before the run) | **pass** (2 m 25 s) | `ReadyForReview`, no warnings | The app's `monkey` launch turned auto-rotate back on (found after run 3), so this most likely passed because the phone was upright. | — |
| YouTube run 3 (first portrait lock) | fail (1 m 2 s) | `OpenApp`: YouTube still in its camera with the previous test clip, left there by the orchestrator | Test setup. It also showed auto-rotate back on mid-run: `monkey` thaws the rotation when it exits (`MonkeyRotationEvent` in `dumpsys window`); `uiautomator dump` does not. | Package launch uses `am start`. |
| YouTube run 4 (screen forced to landscape first) | **pass** (2 m 20 s) | `ReadyForReview`, no warnings | — | Portrait for the whole run (sampled every 15 s), the landscape setting restored at the end, marker file removed. |

Run 2 verified on the final screenshot: title, description, "Private", "Upload Short" visible and not tapped. This covers
AC-12.1. The scheduled release (AC-12.4) has not been run on the phone. Between the runs the run 1 session had been closed on
the phone (not by the test); run 2 met no draft prompt. The entered
details survived the rotation back after run 4. TikTok and Instagram were only opened with the new launch command (by hand over adb), not run. Phone left on
the launcher, test clips discarded, auto-rotate on, nothing uploaded by the tests.
