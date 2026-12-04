# YouTube Android UI survey (Phase 13 findings)

Recorded 2026-09-21 on Pixel 8 (Android 17, SDK 37, 1080x2400 @ 420 dpi), YouTube 21.37.42, dark mode, English (US) locale. Fixtures: `tests/Fixtures/youtube/21.37.42/<Screen>/{hierarchy.xml, activity.txt}` (screenshots are kept locally and git-ignored because they show the user's photos and channel). This document is the primary input for Agent A4 and for `docs/youtube-automation.md`.

Resource ids below are given without the `com.google.android.youtube:id/` prefix.

## 0. Cross-cutting findings

| # | Finding | Consequence for the automation |
|---|---------|--------------------------------|
| S1 | `adb shell am start -n com.google.android.youtube/.app.honeycomb.Shell$HomeActivity` fails when the `$` reaches the device shell unescaped. `monkey -p com.google.android.youtube -c android.intent.category.LAUNCHER 1` launches reliably. Launcher activity resolved via `cmd package resolve-activity --brief -c android.intent.category.LAUNCHER com.google.android.youtube`. | `AndroidIntent` builder must escape `$` (or use `monkey`/`resolve-activity`). |
| S2 | The share handler is `com.google.android.apps.youtube.app.application.Shell_UploadActivity` (`ACTION_SEND`, `video/mp4`). Not exercised yet; the UI path below works end-to-end, so intent entry is an optional second strategy. | `CreateButtonEntry` is the primary entry strategy for v1. |
| S3 | `uiautomator dump` fails with `ERROR: could not get idle state.` while a video preview is playing (trim screen, editor). Tapping the preview pauses it (`shorts_creation_player_view_container`, desc "Video preview. Tap to play.") and the dump succeeds immediately. | `UiDriver.DumpAsync` retries; YouTube page objects pause the preview before dumping on preview screens. |
| S4 | Dumps contain *stacked* layers: the editor stays in the tree under the sound picker, and the sound picker stays under the search layer. The topmost layer is the last top-level child. | `ScreenDetector` must prefer the last matching layer / require the layer's own root id (`reel_pivot_root_view`, `music_search_root`). |
| S5 | `input text`: `%s` becomes a space; `%26` is typed literally; `&` must be shell-escaped (`\&`). Select-all works with `input keycombination KEYCODE_CTRL_LEFT KEYCODE_A`, and the following `input text` replaces the selection. `KEYCODE_ENTER` inserts a newline in the multi-line description field. Read-back via the `EditText` `text` attribute is exact (XML-escaped `&amp;`, `&#10;`). | `AndroidTextInput`: escape for the device shell, encode spaces as `%s`, split on newlines and send `KEYCODE_ENTER` between lines, verify by read-back. |
| S6 | Keyboard visibility: `dumpsys input_method | grep mInputShown=true`; `KEYCODE_BACK` hides it without leaving the screen. | Hide keyboard before tapping controls that may be covered. |
| S7 | Gallery thumbnails expose the **file name as content-desc** (`thumb_image_view`, desc `asf-test-clip.mp4`). The clickable target is the parent `FrameLayout`. | Video selection selector: `contentDesc == remoteFileName` then tap clickable ancestor. |
| S8 | Sound search result rows: content-desc `"<title>, <channel>, <duration>, Play a preview"`; tapping a row reveals a sibling control desc `"Add this music to your video"` inside the same row. Filter chips `All / Official music / Original sounds` appear after searching. | `YouTubeMusicMatcher` parses `title, channel` from the row description; selection = tap row, then tap the "Add this music to your video" node within the row bounds. |
| S9 | Volume sheet is fully machine-readable: for each track a `track_name` text, a `track_gain` text (`"100%"`), and a `slider` SeekBar. Tapping the slider at `left + p * width` set exactly `p` (tested 30 %). | `YouTubeAudioMixer`: tap by fraction, read back `track_gain`, retry with small correction if off; `Unverified` only if labels disappear. |
| S10 | Upload details option rows (Visibility, Select audience, Add description, Location, Related video, Add to playlists, Paid promotion & brands) are **NAF** ViewGroups: no text, no content-desc. Order observed: Visibility, Select audience, Add description, ... after "Show more". Before "Show more" only Visibility and Select audience are visible. | Selector for "Add description" = 3rd NAF row under `scroll_container` (class+index strategy) with mandatory verification that the next screen is `DescriptionEditor` (Back button + single EditText); otherwise `ManualActionRequired`. |
| S11 | The final screen shows `upload_bottom_button` text "Upload Short" and `shorts_snapshot_bottom_button` "Save draft". | `details.uploadButton` is `forbidden: true`; used only to recognise `ReadyForReview`. |
| S12 | The music disclaimer banner (`music_disclaimer_banner_notice_message`) appears on the details screen when a sound was added. | Not an error; ignore. |
| S13 | Screen timeout: the survey required the phone unlocked with a 30-minute timeout. Keyguard state readable via `dumpsys trust` (`deviceLocked=1`) and `dumpsys power` (`mWakefulness=Dozing`). | Pre-flight check: if locked/dozing -> `ManualActionRequired(UnlockPhone)`; never attempt to unlock. |
| S14 | **Draft prompt**: after an interrupted creation, tapping Create shows an Android alert "Continue your draft video?" with `android:id/button2` "Start over" and `android:id/button1` "Continue" (fixture `DraftPrompt`). "Start over" discards the draft. | Screen `DraftPrompt`; default = stop with `Automation.DraftPromptShown` and instruct the user; opt-in `DiscardExistingDraftOnEntry` taps "Start over". |
| S15 | **Sound result rows appear twice** in the dump: a non-clickable outer container and the clickable inner row share the same content-desc; after tapping, the inner row shrinks (949 -> 802 px wide) and its desc ends with "Stop the preview". | Deduplicate rows by description (prefer clickable); re-locate the tapped row by its `"<title>, <channel>, "` prefix and search "Add this music to your video" inside the outer container. |
| S16 | **Results load after the results list exists**: `music_search_content_recycler_view` is present before any row arrives from the network. | After detecting `SoundSearchResults`, wait (up to 15 s) for at least one parsable row before matching. |
| S17 | **A not-idle `uiautomator dump` costs ~11 s** (uiautomator's internal idle timeout), so retrying at the ADB layer multiplies the wait. | `AdbClient` returns `UiNotIdle` after one attempt; `UiDriver` decides (retry with backoff, or pause the preview). |

| S18 | *(2026-09-22 evening, 21.37.47)* Discard sheet ids: `close_bottom_sheet_reshoot` = "Discard edits" (destructive), `close_bottom_sheet_exit` = "Save as draft" — the reverse of the first catalog. Content-descs sit on the clickable `LinearLayout`s, texts on child `TextView`s. | Resolve `discardEdits.*` by content-desc only; never by id. |
| S19 | *(same session)* Closing the camera while the project still holds a clip shows a second sheet with the same ids: "Delete" (`reshoot`) / "Save and exit" (`exit`) / "Cancel". "Discard edits" alone does not empty the project. | Screen `CameraCloseSheet`; recovery taps "Delete" under `DiscardExistingDraftOnEntry`, then Back from the empty camera reaches Home. |
| S20 | *(same session)* "Set visibility" picker (from the details screen's first NAF row): header "Publish now", NAF rows Public [426-615] / Unlisted [618-807] / Private [810-999], expander "Schedule" [1023-1212]; no text or checked state in the tree. The selected radio's centre pixel (x=94, row centre) is (241,241,241), unselected (15,15,15). After Back, the details row shows "Visibility / Private" with a lock icon on screen only (still NAF). | FR-14: tap the 3rd option row, verify by screenshot pixel, Back; fixtures in `tests/Fixtures/youtube-pending/21.37.47/`. |
| S21 | *(2026-09-23, Pixel 11 Pro, 21.37.42)* The gallery's "Recents" grid sorts by MediaStore `date_modified`, not `date_added`. `adb push` keeps the PC file's mtime, so a video rendered days earlier (MediaStore row: `date_added` = transfer time, `date_modified` = render time, `datetaken` NULL) sorted below a week of newer camera photos and was not reachable in 3 scrolls. After `touch` + `scan_file` the same video was the first thumbnail. | Transfer runs `touch <remotePath>` before `scan_file`; `GalleryOrderHardwareTests` pins it with a clip backdated 7 days. |
| S22 | *(2026-09-23, Pixel 11 Pro, 21.37.42)* After gallery Next, YouTube opened the Shorts editor directly (no trim screen) for a 40 s video; the run waited 15 s for `TrimScreen`. | After Next, wait for `TrimScreen` **or** `ShortsEditor`; fixture `21.37.42/ShortsEditorPixel11NoTrim`. |

## 1. Screen catalogue and navigation path

(Findings S14-S17 were added after the first end-to-end runs on 2026-09-22; see `docs/hardware-test-log.md`.)

| Step | Screen name (fixture) | Activity | Recognition (required nodes) | Action to leave |
|------|-----------------------|----------|------------------------------|-----------------|
| 1 | `Home` | `.app.honeycomb.Shell$HomeActivity` | Button desc `Create` (bottom bar), `youtube_logo` | tap `Create` |
| 2 | `ShortsCamera` | `...creationmodes.main.CreationModesActivity` | `reel_camera_gallery_button_delegate` (desc "Import video from photo library"), `shorts_camera_close_button`, `creation_mode_button` text "Short" | tap gallery button |
| 3 | `GalleryPicker` | same | `gallery_header_create_title` "Create from gallery", `media_grid_recycler_view`, `thumb_image_view` items | tap thumbnail whose desc == file name |
| 4 | `GalleryPickerSelected` | same | `selected_state` "1", `multi_select_next_button` "Next" | tap Next |
| 5 | `TrimScreen` | same | `shorts_trim_back`, `creation_next_button` text "Done" (desc "Add segment to project"), `filmstrip_playhead` | pause preview, tap Done |
| 6 | `ShortsEditor` | same | `shorts_edit_sound_button` + `sound_button_title` "Add sound", `shorts_edit_outline_volume_button` desc "Volume", `shorts_post_bottom_button` "Next" | tap sound button |
| 7 | `SoundPicker` | same (layer `reel_pivot_root_view`) | `music_picker_header_title_text` "Sounds", `music_picker_search_box`, tabs Browse/Saved | tap search box |
| 8 | `SoundSearch` / `SoundSearchTyped` | same (layer `music_search_root`) | `search_input_text` EditText, `music_search_exit`, `search_cancel` | type query, `KEYCODE_ENTER` |
| 9 | `SoundSearchResults` | same | `music_search_content_recycler_view` with rows desc `"<title>, <channel>, <duration>, Play a preview"` | tap best row |
| 10 | `SoundResultTapped` | same | within the row: desc `Add this music to your video` | tap it |
| 11 | `ShortsEditorWithSound` | same | `sound_button_title` == selected title (verification) | tap Volume |
| 12 | `VolumeSheet` | same | `text_volume_title` "Volume", 2x (`track_name`, `track_gain`, `slider`), `button_done` | set sliders, verify, tap Done |
| 13 | `ShortsEditorWithSound` | same | as 11 | tap `shorts_post_bottom_button` Next |
| 14 | `UploadDetails` | `...extensions.upload.UploadActivity` | text "Add details", EditText hint "Caption your Short", `upload_bottom_button`, `shorts_snapshot_bottom_button` | tap caption, select-all, type title; tap "Show more" (desc) |
| 15 | `UploadDetailsExpanded` | same | 7 NAF rows under `scroll_container` | tap 3rd row |
| 16 | `DescriptionEditor` | same | desc `Back` + single EditText at top | type description, hide keyboard, tap Back |
| 17 | `UploadDetailsReadyForReview` | same | caption EditText text == title, description row height grew (1377-1570), `upload_bottom_button` visible | **STOP. Never tap `upload_bottom_button`.** |

Observed durations: gallery open ~3 s, trim -> editor ~4 s, editor -> details ~6 s. Use screen-detection waits (up to 15 s) rather than fixed sleeps.

## 2. Verification points available

- Video selected: `selected_state` "1" on the thumbnail whose desc is the file name; later, `duration_text_view` on the details screen thumbnail.
- Music selected: `sound_button_title` text equals the picked title; `VolumeSheet.track_name[1]` equals the title.
- Audio mix: `track_gain[0]` (Your audio) and `track_gain[1]` (added track) texts.
- Title: caption `EditText.text`.
- Description: `DescriptionEditor.EditText.text` before leaving the editor (the details row does not expose it).
- Ready for review: `UploadActivity` resumed + `upload_bottom_button` visible + caption matches.

## 3. Open questions for hardware validation (A4 / A6)

1. Does the description row keep index 3 when the account has channel-specific options (e.g. Shorts monetisation)? Mitigation: verify `DescriptionEditor` after tap, else manual action.
2. Behaviour when the search returns no results (empty recycler vs. "No results" text) — record a fixture with a nonsense query.
3. Whether `Shell_UploadActivity` share intent lands in the Shorts editor for a vertical clip <= 180 s (optional strategy B).
4. Non-ASCII title/description entry (accents in French titles) — `input text` with UTF-8 needs a hardware check; fallback = manual action.
5. Light mode and a different DPI (Pixel 11) — selectors are id/desc based, so only slider fraction maths needs re-checking.
