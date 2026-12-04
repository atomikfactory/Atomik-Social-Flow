# TikTok and Instagram Reels: survey findings and implementation plan (Phase 14)

Status: **implemented and merged 2026-09-22 (evening)** — Instagram, TikTok, platform picker with multi-select, drafts,
private-by-default visibility, the batch engine and its UI (802 unit tests, UI test green against the published build).
**Hardware verification on the Pixel 8 is still pending for all of it** (the phone kept locking); Instagram's audience
picker survey (FR-14) is a follow-up. Implementation was started on the user's instruction ("implement what I asked"),
with the orchestrator's proposed defaults for the open decisions: both platforms in parallel; TikTok music matched
only from the sound sheet's tabs; TikTok volume set by tap with a pixel read-back attempt (Unverified when unclear);
Instagram's review screen is the "New reel" screen with `share_button` visible and never tapped (nothing past its
"Next" is ever touched); drafts allowed everywhere (FR-13); most-private visibility everywhere (FR-14).
Work packages: contracts + shared helpers (orchestrator, committed), A4-IG Instagram, A4-TT TikTok, A4-YT YouTube
visibility, A1 batch engine, A5 platform picker UI (parallel worktrees), then wiring, merge, hardware runs. Written 2026-09-22 by the orchestrator after a read-only UI survey of both apps
on the Pixel 8 (Android 17, 1080x2400 @ 420 dpi, English (US)), TikTok 46.9.3
(`com.zhiliaoapp.musically`), Instagram 447.0.0.55.81 (`com.instagram.android`). Nothing was
posted, shared or saved as a draft during the survey; every creation session was discarded.

Fixtures recorded during the survey (hierarchy.xml + activity.txt, screenshots kept local as for
YouTube): `tests/Fixtures/tiktok/46.9.3/<Screen>/` and `tests/Fixtures/instagram/447.0.0.55.81/<Screen>/`.
The TikTok `PostPage*` fixtures had the location suggestions (the user's city) replaced by
`[location]`.

Companion documents: `docs/adding-a-platform.md` (the contract every new platform follows),
`docs/plan/07-youtube-ui-survey.md` (the template these findings follow), `docs/plan/01` §4 / R14
(scope rule: one platform at a time, no placeholders).

---

## 0. Summary, three open decisions, and one decided (drafts)

Both apps can be driven to their review screen with the existing architecture and **no change to
`IMobilePlatformAutomation`, `WorkflowState` or `PrepareShortWorkflow`**. The differences are
expressed through `PlatformCapabilities` and through each platform's page objects, exactly as the
capability/registry design intended. The two apps are not equal, though:

| | Instagram Reels | TikTok |
|---|---|---|
| Entry with the transferred video | Share intent lands **directly in the editor** with the clip loaded (no gallery step) | Same: share intent lands directly in the editor |
| Resource ids | Descriptive and stable (`clips_action_bar_add_music_button`, `share_button`, ...) | Mostly obfuscated 3-letter ids that will change every release (`e1_`, `pz8`); a few stable ones (`tv_top_text`, `volume_click_view`, `upload_hot_area`); content-descs are the reliable handle |
| Music search | Fully machine-readable rows: `"Select track <title> by <artist>,<n reels>,<m:ss>"` | **Search results are not in the accessibility tree at all** (Lynx-rendered). Only the sheet's Recent / For You / Favorites tabs expose rows |
| Volume | Slider **with numeric read-back** (`volume_control_card_slider_value`), needs a drag, not a tap | Two `SeekBar`s **without any read-back** (no value text, no progress attribute) |
| Metadata | One caption field (no title/description split) | One "description" field (no title/description split) |
| Review screen | "New reel" screen; `share_button` is labelled **"Next"** here, so one more screen may exist before the real Share (see open question I-Q1) | Post page with `Post` and `Drafts`; the editor also has a one-tap **"Your Story"** publish button that must be forbidden |
| Leaving with unsaved edits | Machine-readable action sheet "Save draft?" (Start over / Save draft / Keep editing) | The close menu (Discard / Save draft / Send to friends) is **not in the accessibility tree**; Back dismisses it and exits without saving a draft |

Decisions needed (details in §6):

1. **Sequencing.** `docs/plan/01` R14 says one platform at a time. Proposal: shared platform-neutral
   work first (platform picker, capability-driven UI), then **Instagram** (closest to YouTube, every
   step verifiable), then **TikTok**. Both are planned below; the user picks whether TikTok waits for
   Instagram's hardware run or starts in parallel with a second agent.
2. **TikTok music.** Since search results are invisible to the automation, the proposal is to match
   only against the rows the sound sheet exposes (For You / Favorites / Recent) and otherwise stop
   with a manual action ("pick the sound on the phone, then continue"). The practical workflow is:
   the user favourites their own tracks once in TikTok; the catalog gets a TikTok
   `PlatformTrackReference` so the matcher looks in Favorites first.
3. **TikTok volume.** Sliders can be set by tap-by-fraction but not read back. Options: (a) report
   `AudioMixOutcome.Unverified` and show the user a "check the volume on the phone" hint (honest,
   cheap); (b) read the thumb position from a screenshot (`screencap` + pixel scan inside the
   `SeekBar` bounds), which gives a real read-back at the cost of image code. Proposal: (a) in the
   first delivery, (b) as a follow-up once (a) is hardware-verified.
4. **One push for several platforms.** The user asked (2026-09-22) to select all platforms and
   prepare the video for YouTube, Instagram and TikTok in one go. This is planned as a *sequential
   queue with a pause per platform* (§5.1): the phone can only show one app's review screen at a
   time, and leaving a review screen to start the next app would lose or auto-draft the work, so
   after each platform the app stops at "Ready for review", waits for the user to publish on the
   phone, and continues to the next platform on "Continue". **Decided 2026-09-22: the user changed
   the drafts rule** (FR-13) — saving a draft is now allowed on every platform, so the queue gets a
   second mode with no pause: each platform ends with its own Save-draft control and the user
   publishes the three drafts from the phone afterwards (§5.2). Proposal unchanged for the order of
   work: picker with multi-select from the start (§5.1), single-platform runs first, the queue last.

---

## 1. Shared findings (both apps)

| # | Finding | Consequence |
|---|---------|-------------|
| X1 | Both apps register an `ACTION_SEND` `video/mp4` handler that opens the Reels/TikTok **editor directly with the shared video**: `com.instagram.android/com.instagram.share.handleractivity.ReelShareHandlerActivity` and `com.zhiliaoapp.musically/com.ss.android.ugc.aweme.share.SystemShareActivity`. `am start -a android.intent.action.SEND -t video/mp4 --eu android.intent.extra.STREAM content://media/external/video/media/<id> --grant-read-uri-permission -n <component>` worked from the adb shell with the MediaStore id the transfer step already returns (`DeviceVideoReference.MediaStoreId` / `ContentUri`). | Intent entry is the **primary** strategy for both platforms (YouTube's optional "strategy B" becomes the default here). `OpenCreatorAsync` + `SelectVideoAsync` collapse into "send the intent, wait for the editor, verify the preview is present". `AndroidIntent` already carries `UriExtras`; A2 must confirm the shell renderer emits `--eu` and `--grant-read-uri-permission` (contract check, orchestrator-owned `Abstractions`). |
| X2 | Neither gallery picker exposes the file name. TikTok thumbnails only carry a duration text; Instagram thumbnails carry `"Unselected Video thumbnail created on <Month d, yyyy h:mm AM/PM>"` + duration. TikTok's "Recents" order did not put the just-pushed clip first (sorted by media creation date, not `date_added`). | Gallery selection is **not** a reliable fallback; if the intent path fails the run stops with a manual action ("select `<file>` in the gallery, then continue") rather than guessing a thumbnail. Instagram's date-desc could disambiguate as a last resort; not planned for v1. |
| X3 | `uiautomator dump` fails with `could not get idle state` on TikTok's feed (autoplay) and on Instagram's clip timeline while the preview plays. Tapping the TikTok feed pauses it; Instagram's timeline has an explicit Play/Pause button (`desc="Play"/"Pause"`) and dumps fine once paused. Instagram's editor itself dumps fine while "Reel preview playing". | Same `UiDriver` retry/pause pattern as YouTube S3/S17; page objects pause before dumping on those two screens. |
| X4 | `input text` behaves as on YouTube (`%s` for spaces, `#` literal); read-back through the EditText `text` attribute is exact on both caption fields. | Reuse `AndroidTextInput` unchanged. |
| X5 | Both apps show one-time NUX sheets in the creation flow (TikTok: profile "security checkup"; Instagram: "Swipe up or down to adjust preview size — Got it" on first timeline open, "Others can now download and share your reels — Continue" on first share screen). | Screen detector needs `Nux*` screens with a single dismiss selector each; the production default dismisses only sheets whose sole action is an acknowledgement (`Got it`, `Continue`), never one that changes a setting (`Manage settings`). |
| X6 | Both apps run their creation flow inside one activity (`SAASceneWrapperActivity` / `TransparentModalActivity`), so the activity name alone cannot distinguish screens; Instagram's final screen is a different activity (`ModalActivity`). | Screen definitions rely on required/forbidden selectors and layer roots (`quick_capture_root_container`, `layout_container_bottom_sheet`, `video_record_new_scene_root`, `volume_layout`), as YouTube S4 already forced. |

## 2. Instagram Reels survey

Resource ids without the `com.instagram.android:id/` prefix.

### 2.1 Cross-cutting findings

| # | Finding | Consequence |
|---|---------|-------------|
| I1 | Editor (`quick_capture_root_container`): `cancel_button` (desc Cancel), bottom toolbar `clips_action_bar_add_music_button` (desc "Add audio"), `_add_text_button`, `_voiceover_button`, `_captions_button`, `_add_sticker_button`; `clips_left_action_button` "Edit video", `clips_right_action_button` "Next"; preview `capture_interactive_drawable_container` desc "Reel preview playing". | Screen `Editor` = root + `clips_right_action_button` + no bottom sheet. |
| I2 | Audio browser (bottom sheet `layout_container_bottom_sheet`): `row_search_edit_text` (hint "Search..."), tabs For you / Trending / Saved / Original audio / Royalty-free, rows = clickable `Button` with desc `"Select track <title> by <artist>,<n reel(s)>,<m:ss>"` (search results: `"Select track <title> by <artist>,<m:ss>"`, `"...,explicit,<m:ss>"`), children `song_title`, `artist_name` (`"<artist> · <m:ss>"`), plus a `"Save <title> by <artist>"` button. Typing in the search box filters live (no Enter needed). | `InstagramMusicMatcher` parses the row desc: title = between `Select track ` and the last ` by `, artist = after it up to the first `,`. Same normalise-and-score as YouTube. |
| I3 | Search relevance is weak: `"Atomik Circus Drive"` did not return the artist's track; `"atomik circus Congratz"` (artist + exact title) did, as row 1. The artist's own tracks appear unprompted under "For you". | Query = `"<artist> <title>"` (no dash); if no confident match, retry with title only; then manual action. The user's own uploaded tracks match reliably. |
| I4 | Tapping a row **previews** it and shows a bottom bar `audio_bar` with `audio_bar_select_tap_target` (desc `"Select track <title> by <artist>"`, an arrow button). Tapping that opens the trimmer: `music_editor_done_button` "Done", `song_title`, `track_artist`, a `SeekBar`/`music_scrubber` "Select the part of the audio track you want". | Selection = tap row, verify `audio_bar` desc matches, tap `audio_bar_select_tap_target`, wait for `music_editor_done_button`, verify `song_title`/`track_artist`, tap Done. |
| I5 | Back in the editor, the selected audio is **not** visible in the tree (no label). Reopening "Add audio" just shows the browser again, with the track's row now saying `Recents`. | `VerifyMusicSelectedAsync` reads it from the timeline (I6) instead. |
| I6 | "Edit video" opens the timeline (`stacked_timeline_container`): Play/Pause button, `play_time_stamp`, `Close` and `Next` buttons at the top, a `"Video Clip"` button row, and an audio row `TextView` text `"<title>   <artist>"` with desc `"Audio Track \n <title>   <artist>"`. Dumps only succeed while paused. | Music verification point = the audio-track row text. |
| I7 | Tapping the audio row shows options Delete / **Volume** / Fade / Beats / Replace (`clips_action_bar_back_button` to leave). Volume opens a card: `volume_control_card_title` (track), `volume_control_card_subtitle` (artist), `volume_control_card_slider` (class `IgEditSeekBar`, bounds [106,1977][911,2061]), `volume_control_card_slider_value` ("100"), `stacked_timeline_bottom_sheet_left_button` Cancel, `..._done_button` Done. | Machine-readable audio mix for the **added music**. |
| I8 | A single tap on the slider does nothing (value stayed 100). `input swipe 905 2019 348 2019 600` moved it to **19** (target by bounds fraction was 30): the slider has an inner inset, so the fraction must be calibrated from the read-back. | `InstagramAudioMixer`: drag from the current thumb x to the target x, read `..._slider_value`, correct linearly using two read-backs, bounded retries, `Applied` only when the read-back equals the target (±1) — same contract as `YouTubeAudioMixer`. |
| I9 | The video clip row offers Delete / Cut silences / **Volume** / Speed / Crop, but tapping Volume did not open a card in the survey (single attempt; the clip may need to be selected first). | Original-audio volume is an **open question (I-Q2)**; until confirmed, `ConfigureAudioMixAsync` applies the music volume and reports the original volume as `Unverified` unless the card is found. |
| I10 | Share screen (activity `ModalActivity`, `action_bar_title` "New reel"): `caption_input_text_view` (AutoCompleteTextView, hint "Write a caption and add hashtags…"), rows Tag people / Add location / Add link / Add AI label, `save_draft_button` "Save draft", `share_button` labelled **"Next"**, `action_bar_button_back`. Caption read-back exact. | `ReadyForReview` = `ModalActivity` + `caption_input_text_view` text == caption + `share_button` visible. `share_button` and `save_draft_button` are `forbidden`. |
| I11 | Leaving the editor with `cancel_button` shows action sheet `action_sheet_header_text_view` "Save draft?" with rows `action_sheet_row_text_view` "Start over" / "Save draft" / "Keep editing". "Start over" returns to Instagram's own gallery picker (`gallery_title_text` "New reel", `gallery_cancel_button` "Back to Home", destinations Drafts / Templates). | Screen `SaveDraftSheet`; the `DiscardExistingDraftOnEntry` option taps "Start over", default stops with guidance (same policy as YouTube's `DraftPrompt`). "Save draft" is `forbidden`. |
| I12 | Instagram shows the share-handler editor even when the app was cold. Leaving the share screen with Back returns to the editor (or the timeline if it was open). | `OpenAppAsync` for Instagram only needs the lock check and a launch of the package to a known state; the intent does the rest. |
| I13 | *(field note, Pixel 11 Pro, Instagram 448.0.0.52.84, 2026-09-23, docs/plan/10)* The main feed is `.activity.MainTabActivity` with `tab_bar` / `feed_tab` ("Home"); the catalog's `InstagramMainActivity` guess never matched. | `Home` requires `home.tabBar` + `home.feedTab`; fixture `448.0.0.52.84/Home` (third-party names redacted). |
| I14 | *(same session)* The first timeline of an account opens under a full-window "Swipe up or down to adjust preview size. / Got it" hint whose dump holds nothing else; later timelines open **playing**, so `uiautomator dump` never idles, and a tap on the preview closes the timeline. | Screen `TimelinePreviewSizeNux`; the no-idle helper dump reads the playing timeline and the real Pause button is tapped. |
| I15 | *(same session)* The volume slider is **relative**: it moves by the drag distance wherever the drag starts inside it (150 px: 100 -> 79; 350 px: 79 -> 30; ~7.1 px/point on bounds 805 px wide); a drag starting on `bounds.Right` (exclusive) misses it. This explains I8's 30 -> 19. | Drags start just inside the slider and learn the scale from the first read-back. |
| I16 | *(same session)* **Adding music mutes the clip's own audio**: the video track shows a muted speaker at 0:00, the clip's Volume option greys out and opens nothing (this is I9). The video track's `track_toggle_button` (desc "Mute track audio" in both states, shown only while the timeline sits at 0:00) unmutes it; the clip's "Clip audio" card then opens at 100. | Mixer unmutes via the toggle (scrolling the time bar, never a track) and sets the clip volume. |
| I17 | *(same session)* The caption is edited in place on "New reel": keyboard up, action bar `action_bar_button_text` "OK"; Back only hides the keyboard, which comes back. A caption ending in a hashtag opens a suggestion dropdown that swallows the next tap. `share_button` now reads "Next" (it leads to the final share step). | Type a space after a trailing tag, tap "OK"; `share.shareButton` stays forbidden. |
| I18 | *(same session)* Below the fold: **Audience** (`title` "Audience", `inline_subtitle` "Everyone") and "Also share on... Off". The picker ("Who can see your reel") offers `everyone_toggle` / `close_friends_toggle`, each with a RadioButton whose `checked` reads back; choosing Close Friends shows a one-time "Likes and comments will be visible" dialog (`primary_button` OK). The row then reads "Close Friends" and "Also share on..." becomes "1 unavailable". | FR-14 for Instagram: Close Friends, read back from the radio and the row (`RestrictsVisibility` true). |

### 2.2 Screen catalogue and path

| Step | Screen | Recognition | Action |
|------|--------|-------------|--------|
| 1 | `Editor` | `quick_capture_root_container`, `clips_right_action_button`, `cancel_button`, no `layout_container_bottom_sheet` | tap `clips_action_bar_add_music_button` |
| 2 | `AudioBrowser` | bottom sheet + `row_search_edit_text` | type `"<artist> <title>"` |
| 3 | `AudioSearchResults` | rows desc `Select track ...` under the search field, `back_button_ui_refresh_v2` | tap best row |
| 4 | `AudioPreviewBar` | `audio_bar_select_tap_target` desc matches | tap it |
| 5 | `AudioTrimmer` | `music_editor_done_button`, `song_title`, `track_artist` | verify, tap Done |
| 6 | `EditorWithAudio` | same as 1 (no visible difference) | tap `clips_left_action_button` |
| 7 | `Timeline` (+ `TimelineNux` first time) | `stacked_timeline_container`, `Close`, `Next` | tap Pause, verify audio row text, tap audio row |
| 8 | `TimelineAudioOptions` | `clips_action_bar_back_button` + "Volume" text | tap Volume |
| 9 | `AudioVolumeCard` | `volume_control_card_slider_value` | drag, read back, Done |
| 10 | `Timeline` | as 7 | (optional: video clip → Volume, I-Q2) tap `Close` |
| 11 | `EditorWithAudio` | as 1 | tap `clips_right_action_button` |
| 12 | `ShareScreen` (+ `ShareNux` first time) | `ModalActivity`, `caption_input_text_view`, `share_button` | tap caption, type, hide keyboard, verify |
| 13 | `ShareScreenReadyForReview` | caption text == metadata, `share_button` visible | **STOP.** |

Observed durations: intent → editor ~5 s, browser open ~3 s, search results ~3 s, trimmer ~4 s, share screen ~5 s.

### 2.3 Open questions for the user / hardware validation

- **I-Q1** `share_button` reads "Next" on the "New reel" screen. Please confirm **by hand** whether one more screen (audience / "Share to") with the real "Share" button follows. If so, `ReadyForReview` must be that later screen, reached by tapping `share_button`("Next") once — which means the selector needs a second, stricter guard: allowed only while its text is exactly "Next", forbidden otherwise. If not, the current screen is the review screen. The survey deliberately did not tap it.
- **I-Q2** Where the *original* audio volume lives (Video Clip → Volume did not open a card on the first try).
- **I-Q3** Caption limit (2,200 characters per Instagram's published rules) — confirm by read-back of a long caption.
- **I-Q4** Reels constraints to put in `VideoConstraints`: mp4/mov, ≤ 90 s (or the account's limit, up to 3 min), 9:16 preferred, ≤ 4 GB — verify duration on the device.

## 3. TikTok survey

Resource ids without the `com.zhiliaoapp.musically:id/` prefix. Ids of three or four characters (`e1_`, `pz8`, `h7u`, `bs3`) are obfuscated and **must not be used as primary selectors**; they are listed only to explain the fixtures.

### 3.1 Cross-cutting findings

| # | Finding | Consequence |
|---|---------|-------------|
| T1 | Home feed autoplays; dumps fail until the video is tapped once (pause). Bottom tabs by desc: Home / Friends / **Create** / Inbox / Profile. | Screen `Home` = tab bar descs; `OpenAppAsync` taps the feed once before dumping. |
| T2 | Create → camera (`video_record_new_scene_root`): `upload_hot_area` (gallery), `tv_top_text` "Add sound", mode chips 10m/60s/15s/PHOTO/TEXT, bottom tabs POST/CREATE/LIVE, right rail Flip/Flash/Timer/Layout/Ratio/Retouch (descs). The gallery (`tv_title` "Recents", tabs All/Videos/Photos/Live Photos/AI gallery, `video_image_mixed_bottom_view_root`, "Next" button) shows thumbnails with only a duration text. | Camera and gallery are recognised for recovery only; entry is the share intent (X1). |
| T3 | Share intent (`SystemShareActivity`) lands in the editor (`SAASceneWrapperActivity`): top `tv_top_text` "Add sound" (tap target: its parent row), right rail descs Settings / **Share** / Edit / Video templates / Text / Stickers / Effects / Filters / Voice + an expander; bottom `tv_quick_publish` **"Your Story"** and "Next" (`pz_`); "AutoCut" pill. | `Editor` screen. **`Your Story` publishes immediately** → `forbidden`; the rail's `Share` → `forbidden`. |
| T4 | Tapping "Add sound" opens a bottom sheet (`desc="Bottom sheet"`): tabs Hot / For You / Favorites / Recent, a Search icon, rows `vertical_item_music_new_rl` with `title`, `tv_author` (`"<artist> · <n> posts"`, U+00B7 + U+200E), `tv_music_duration_and_post` (`" · m:ss"`); the selected row shows an extra icon before the title and `Cut` / `Add to Favorites` buttons. Bottom bar: Original / Sound / **Volume** (`volume_click_view`). | Rows in these tabs are machine-readable. |
| T5 | The Search icon opens `ChooseMusicActivity`: `ht8` EditText (hint "Search"), `tv_search_action` "Search", `Close`. **The result list is not in the accessibility tree** (144 nodes, none for the visible rows; re-dumped after results had rendered) — TikTok renders it with its Lynx engine. A "Current sound" bar (`tv_music_select_name`) at the bottom of this activity *is* readable. | Automated selection from search is **impossible** with uiautomator. Matching is limited to the sheet's tabs (T4) → decision 2 in §0. |
| T6 | The sheet pre-selected a sound the first time it opened ("Drive" was already the "Current sound" before any row was tapped; tapping the row toggled it off, tapping again re-selected it). | Never assume "no sound" on entry: `SelectMusicAsync` reads the selected-state icon / `Cut` button first and deselects a wrong sound before selecting the right one. |
| T7 | Volume sheet (`volume_layout`): "Done" button, `tv_people` "Original" + `SeekBar` (`vn8`), `tv_people2` "Sound" + `SeekBar` (`vn9`). **No value text, no progress attribute.** Tapping the Sound slider at 30 % of its bounds moved the thumb visibly to ~30 % (screenshot). | Tap-by-fraction works; read-back is impossible from the tree → decision 3 in §0. |
| T7a | *(field note, Pixel 11 Pro, 1080x2410 @ 420 dpi, TikTok 46.9.3, docs/plan/10)* T7's "tap at 30 % of bounds" undersold the real geometry: `vn8`/`vn9`'s drawn track is inset from the `SeekBar`'s own bounds by ~42 px left / 43 px right (Android `AbsSeekBar` padding), so a bounds-fraction tap misses the target (0.3 landed at ~28 % of the drawn track), and at fraction 1.0 it lands exactly on the bounds' own right edge — one column past the screen for this full-width `SeekBar` — where the tap is silently dropped. The old `TikTokSliderPixelScanner` also misclassified the empty track's grey as the thumb, so every scan read ~50 % regardless of the real position. | `TikTokAudioMixer` now scans a fresh screenshot for the drawn track's real extents before each tap and taps that fraction, clamped inside the screen; `TikTokSliderPixelScanner` classifies only the red fill and the grey empty track, inferring the thumb as the gap between them. See docs/tiktok-automation.md's audio-mix section and `tests/Fixtures/tiktok/46.9.3/VolumeSheet/pixel-scan.txt` (a real capture from this device). |
| T8 | Editor after selection: `tv_top_text` == sound title (e.g. "Drive") and a `Close` (remove sound) button next to it. | Music verification point. |
| T9 | Next → post page: EditText `h7u` hint "Add description..." (caption; read-back exact), Hashtags / Mention buttons, location suggestions (`yrs` rows), "Everyone can view this post" (visibility), "More options", "Share to", **`Drafts`** (`ghd`) and **`Post`** (`tfm`) buttons. | `ReadyForReview` = post page + caption read back + `Post` visible. `Post`, `Drafts` `forbidden`. Fixture location rows redacted. |
| T10 | Back arrow on the post page returns to the editor with the sound kept. The editor's close (`bs3`, top-left) opens a **popup menu Discard / Save draft / Send to friends that is not in the accessibility tree**; one `KEYCODE_BACK` closed the popup *and* left the editor to the feed, and the profile grid showed no new draft afterwards. | Leaving a session: Back from the post page, Back from the editor (twice at most), verify `Home`; the automation never taps the invisible popup. The behaviour "Back discards silently" must be re-verified on hardware (T-Q3). |
| T11 | TikTok's feed content and the profile "security checkup" sheet are noise; `KEYCODE_BACK` on the feed exits the app. | `OpenAppAsync`: `monkey`/launcher intent, tap once, expect `Home`; if a sheet covers it, `Back` once. |
| T12 | *(evening)* Post page row "Everyone can view this post" opens the sheet "Who can view this post" with rows desc Everyone / Friends… / **Only you** (icons Public / Switch account / Lock), all in the tree; after choosing "Only you" the row reads "Only you can view this post" (icon Lock). Fixtures `WhoCanViewSheet`, `PostPageOnlyYou`. | FR-14 on TikTok is fully verifiable through the tree (§5.3). *(Superseded 2026-09-28, plan 11 D6: the automation no longer opens this sheet or requires the "Only you" row for TikTok — the finding stands as a hardware record, not current behaviour.)* |
| T13 | *(field note, Pixel 11 Pro, 2026-09-23)* Search results rows carry bounds (row ~215 px, cover, note icon, and the red ✓ "use this sound" `ViewGroup`, `clickable=false`) but no text; Windows OCR reads the text column exactly once the note icon is masked. ✓ returns to the sound sheet with that sound selected. Result order changes between identical searches. | OCR search fallback after the tabs (docs/tiktok-automation.md). |
| T14 | *(same session)* A caption ending in a hashtag opens a suggestion list over the whole post page (after Back hides the keyboard); a tap on "Who can view this post" lands on a suggestion and rewrites the tag. A trailing space closes the list; a second Back leaves the post page. | Type a space after a trailing tag before any other tap. |

### 3.2 Screen catalogue and path

| Step | Screen | Recognition | Action |
|------|--------|-------------|--------|
| 1 | `Editor` | `tv_top_text` + "Next" text + "Your Story" text, no "Bottom sheet" | tap the `tv_top_text` row |
| 2 | `SoundSheet` | `desc="Bottom sheet"` + tabs Hot/For You/Favorites/Recent + `volume_click_view` | for each tab in Favorites → Recent → For You: read rows, match; if none, **manual action** |
| 3 | `SoundSheetSelected` | matched row has the selected icon / `Cut` button | tap `volume_click_view` |
| 4 | `VolumeSheet` | `volume_layout` + two `SeekBar`s | tap sliders by fraction, `Unverified` (or screenshot read-back), tap Done |
| 5 | `SoundSheet` | as 2 | `Back` |
| 6 | `EditorWithSound` | `tv_top_text` == title | tap "Next" |
| 7 | `PostPage` | "Add description..." EditText + `Post` + `Drafts` | tap field, type, hide keyboard, verify |
| 8 | `PostPageReadyForReview` | caption == metadata, `Post` visible | **STOP.** |

### 3.3 Open questions

- **T-Q1** Favorites-based matching (decision 2) is acceptable? It requires the user to favourite their tracks in TikTok once (the survey account already had "Drive" by Atomik Circus in For You/Recent).
- **T-Q2** Volume read-back: `Unverified` first, screenshot-based later (decision 3)?
- **T-Q3** Confirm on hardware that Back from the editor never saves a draft (T10), and record the "Continue editing?" prompt if TikTok shows one on the next Create.
- **T-Q4** Description limit (4,000 characters per TikTok's published rules) and video limits (mp4/mov/webm, ≤ 10 min from the app, ≤ 4 GB(?), 9:16) — verify on the device.
- **T-Q5** TikTok's obfuscated ids will break every few releases; the selector catalog leans on content-descs and texts, so **English locale is a hard requirement** for TikTok (it is already for YouTube's texts, but TikTok has almost nothing else).

---

## 4. Capability decisions

```csharp
// Platforms.Android.Instagram/InstagramCapabilities.cs
new PlatformCapabilities(Platform.Instagram,
    SupportsMusicSelection: true, SupportsAudioMixing: true,
    SupportsTitle: true,            // the single caption field, shown as "Caption" in the UI
    SupportsDescription: false,
    SupportsDrafts: true,           // FR-13: `save_draft_button` on the share screen
    SupportsManualReview: true,
    TitleMaxLength: 2200, DescriptionMaxLength: 0,
    VideoConstraints: mp4/mov, ≤ 90 s (I-Q4), ≤ 4 GB, min short side 720, 9:16, vertical required);

// Platforms.Android.TikTok/TikTokCapabilities.cs
new PlatformCapabilities(Platform.TikTok,
    SupportsMusicSelection: true,   // sheet tabs only; manual action otherwise (T-Q1)
    SupportsAudioMixing: true,      // set-only, Unverified read-back (T-Q2)
    SupportsTitle: true, SupportsDescription: false,
    SupportsDrafts: true,           // FR-13: `Drafts` button on the post page
    SupportsManualReview: true,
    TitleMaxLength: 4000, DescriptionMaxLength: 0,
    VideoConstraints: mp4/mov/webm, ≤ 600 s (T-Q4), ≤ 4 GB, min short side 720, 9:16, vertical required);
```

`PublishMetadata` already ignores the description when `SupportsDescription` is false. The UI must
label the single field "Caption" for these platforms (see §5.2).

## 5. Platform-neutral changes (needed before either platform is useful)

These are the only places in `Presentation`/`App` that assume YouTube; none of them require a
domain or application change:

| Where | Today | Change |
|---|---|---|
| `PresentationServiceCollectionExtensions` | `VideoViewModel` built with YouTube's constraints | `VideoViewModel` takes the selected platform's constraints from a new `PlatformSelectionViewModel` and re-validates the current file when the platform changes |
| `MetadataViewModel` | `registry.All().First(YouTube)` | Reads capabilities from `PlatformSelectionViewModel`; exposes `TitleLabel` ("Title" / "Caption"), `ShowsDescription`, per-platform limits |
| `WorkflowViewModel.PrepareAsync` / `BuildInitialSteps` | `Platform.YouTube`, labels "Opening YouTube…", "Opening Shorts creator…" | Uses the selected platform; step labels come from a small `PlatformDisplay` map (YouTube: Short / Shorts creator; Instagram: Reel / Reels editor; TikTok: TikTok / editor) |
| `PreparePage.xaml` | Copy mentions YouTube in five places; Music/Audio-mix cards always visible | New platform chips at the top of the page (`AutomationId="PlatformPicker"`, multi-select + "All", items from `IPlatformAutomationRegistry.All()`); cards bound to the union of the selected capabilities (§5.1); copy uses the platform's names |
| `AppSettings` | no platform | `LastPlatforms` (ordered list) so the picker remembers the choice and the batch order; `ValidationOverrides` already keyed by `Platform` |
| `CatalogPage` header text | "searched in YouTube's sound picker" | "searched in the platform's sound picker" |
| `MusicViewModel`/catalog | `PlatformReferences` unused by the UI | Optional per-track "TikTok: favourited" flag surfaced later (T-Q1); no UI change in the first delivery |
| `CompositionRoot` | one `AddYouTubeAndroid` | `AddInstagramAndroid`, `AddTikTokAndroid` (each with `SelectorOverrideDirectory` + `DiscardExistingDraftOnEntry`) |
| `AndroidIntent` rendering (`Infrastructure.Adb`) | `LaunchPackage` only exercised | Verify/extend: `Action` + `MimeType` + `--eu` extras + `--grant-read-uri-permission` (a `GrantReadUriPermission` flag on the record if missing). Orchestrator owns the `Abstractions` change, A2 the renderer + tests |
| `UiDriver` | tap/swipe/scroll exist | Add `DragAsync(from, to, duration)` if `SendSwipeAsync` is not already reachable from page objects; add "pause preview then dump" helper shared by YouTube/Instagram/TikTok |
| `tools/record-fixture.ps1` | hard-coded YouTube package | `-Package` parameter (already suggested in `docs/adding-a-platform.md` §4) |

### 5.1 Platform selection and the "all platforms" run

**Picker.** The top of the Prepare page gets a row of toggle chips, one per registered platform
(`IPlatformAutomationRegistry.All()` — YouTube, Instagram, TikTok once registered) plus an "All"
chip. At least one must be on; the last choice is remembered in `AppSettings.LastPlatforms`. The
whole page then adapts to the *union* of the selected platforms:

| Selected | Video validation | Music card | Audio mix card | Text fields |
|---|---|---|---|---|
| one platform | that platform's `VideoConstraints` | shown if `SupportsMusicSelection` | shown if `SupportsAudioMixing` | Title + Description (YouTube) or a single Caption (Instagram, TikTok) |
| several | must pass **every** selected platform; each error names its platform ("Instagram: longer than 90 s") | shown if any supports it; the run skips it on the others | same | **Title** (YouTube only, shown when YouTube is selected) + **Caption** used as YouTube's description and as the Instagram/TikTok caption; the counter shows the strictest remaining limit and per-platform errors |

One catalog track and one audio mix serve every selected platform; each platform matches the track
in its own picker (TikTok may pause for a manual pick, §3).

**The run.** `PrepareShortWorkflow` stays single-platform and untouched. A new
`PrepareBatchUseCase` (Application layer) takes the ordered list of selected platforms and, for
each one, builds that platform's `ShortDraft` from the shared inputs (its own capabilities decide
which fields and steps apply) and runs the existing workflow:

```
Transfer once (same file, same MediaStore id for every platform)
for each selected platform, in the user's order (default YouTube → Instagram → TikTok):
    run PrepareShortWorkflow(platform)          -> ReadyForReview, or Failed / ActionRequired as today
    show "Ready for review on <platform>. Publish it on the phone, then press Continue."
    wait for Continue (or Skip this platform, or Cancel the rest)
Batch completed: summary "3 of 3 ready for review; you published N"
```

- The pause is a batch-level state, not a new `WorkflowState`; the per-platform state machine and
  its resume/cancel behaviour are unchanged. The batch snapshot (platforms remaining, shared draft
  inputs, the device video reference) is stored next to the session snapshot so a batch can be
  resumed after a crash or a locked phone.
- Publish safety is unchanged and even easier to see: the only thing that moves the queue forward
  is the user pressing Continue after publishing by hand. The app never checks whether they did,
  never taps Publish, and the next platform's `OpenAppAsync` starts from whatever screen the phone
  is on (each automation already recovers to its Home).
- Elapsed time, the step list and the bars become per-platform sections
  (`AutomationId`s `PlatformSection_<Platform>`, `ContinueBatchButton`, `SkipPlatformButton`).

### 5.2 Save as draft (FR-13, rule changed 2026-09-22)

The run gets a **Finish** choice next to the Prepare button: *Stop at the review screen* (default,
today's behaviour) or *Save as draft*. It is one setting for the run, applied to every selected
platform, and it is stored in `ShortDraft.Finish` so the engine, not the UI, decides what happens
after `ReadyForReview`:

```
... MetadataEntry -> ReadyForReview           (always confirmed first: publish control visible, read-only)
    Finish == StopAtReview  -> Completed      (unchanged)
    Finish == SaveDraft     -> SaveDraftStep  -> IMobilePlatformAutomation.SaveDraftAsync -> DraftSaved
```

What the survey recorded about each platform's draft control (all three sit on the review screen,
next to the publish control — hence the R9 rule that draft selectors use exact id/text strategies
only and are unit-tested against the review-screen fixture):

| Platform | Draft control on the review screen | Publish control beside it (stays `forbidden`) | After saving (to verify on hardware) |
|---|---|---|---|
| YouTube | `shorts_snapshot_bottom_button` text "Save draft", left of Upload Short (`details.saveDraftButton`, currently `forbidden`; **confirmed by the user 2026-09-22**) | `upload_bottom_button` "Upload Short" | YouTube returns to Home; the draft reappears as the "Continue your draft video?" prompt (`DraftPrompt`, S14) on the next Create — so `DiscardExistingDraftOnEntry` must never be on for a run that follows a Save-draft run |
| Instagram | `save_draft_button` text "Save draft", left of Next (**confirmed by the user 2026-09-22**) | `share_button` (labelled "Next", I-Q1) | Expected: back to the feed; drafts under New reel → Drafts (seen in the gallery header) |
| TikTok | `Drafts` button (text, id `ghd` obfuscated; **confirmed by the user 2026-09-22**: TikTok's finish is "save as draft") | `Post` (`tfm`) 20 px to the right | Expected: back to Profile with a "Drafts" tile; TikTok's own "Save draft" also exists in the invisible close menu (T10) — not used |

`SaveDraftAsync` verifies the platform left the creation flow (screen detection: YouTube `Home`,
Instagram feed/profile, TikTok `Profile` or `Home`) and returns `Saved`; anything else is
`Unverified` and pauses with a manual action (AC-W10). Capabilities: `SupportsDrafts = true` for
all three platforms; `YouTubeCapabilities` changes accordingly, and `details.saveDraftButton` loses
its `forbidden` flag (`docs/youtube-automation.md`, `docs/architecture.md` §7 and
`docs/adding-a-platform.md` §3 are updated in the same change; the reflection test's regex does not
match "draft" and stays as it is).

### 5.3 Visibility: always the most private option (FR-14, user decisions 2026-09-22)

The user's rule: *"if mistake, never PUBLIC — always set visibility to private"*, then *"keep it
private if in doubt"* for the other platforms. So every platform that offers a visibility or audience
choice gets the same safety net, and when a platform's options are unclear the automation picks the
most restrictive one it can confirm rather than leaving the default. On YouTube the
upload details screen's first option row is **Visibility** (a NAF row, S10, whose current value is
not readable from the details screen). The automation therefore, as part of `EnterMetadataAsync`
and before `NavigateToReviewAsync`:

1. taps the Visibility row (first NAF row under `scroll_container`, with the same verify-the-next-
   screen guard as the description row),
2. on the "Set visibility" picker selects **Private** and reads the selection back. Recorded
   2026-09-22 evening (survey S20, fixtures `tests/Fixtures/youtube-pending/21.37.47/VisibilityPicker`,
   `VisibilityPickerPrivate`, `UploadDetailsPrivate`): the picker's options are NAF rows in the order
   Public / Unlisted / Private, followed by a "Schedule" expander, with **no text or checked state in
   the tree**. Read-back is therefore a **screenshot pixel check**: the selected option's radio
   centre (x = 94, row centre) is bright (241,241,241) while the others are dark (15,15,15); the
   check must find exactly one bright radio and it must be the Private row. `UiDriver` gets a small
   `ReadPixelAsync`/`CaptureScreenshotAsync` helper for this (also the basis for TikTok's slider
   read-back, decision 3). A second, weaker confirmation is available after Back: the details row
   shows "Visibility / Private" with a lock icon on screen (still NAF),
3. returns to the details screen and only then continues to the review check.

If Private cannot be confirmed, the run pauses with ACTION REQUIRED and never reports
`ReadyForReview` (AC-W11). This is a safety net on top of publish safety, not a replacement: the
Upload button stays `forbidden`. The user flips the Short to Public by hand when publishing.

Contract: `PlatformCapabilities.RestrictsVisibility` (default false; `true` for YouTube and TikTok,
Instagram pending I-Q1) and an optional `verifiedVisibility` on `MetadataOutcome.Entered`
(`docs/plan/03`). No new interface member. *(Superseded 2026-09-28, plan 11 D6: TikTok's
`RestrictsVisibility` is now `false` — see below and `docs/plan/01` FR-14.)*

**TikTok** (decided: "Only you"; recorded 2026-09-22 evening, finding T12). The post page (fixture
`PostPage`) has the row `Button` desc "Everyone can view this post" (icon desc "Public"). Tapping it
opens a **machine-readable** bottom sheet (fixture `WhoCanViewSheet`): title `TextView` "Who can view
this post", rows `ViewGroup` desc "Everyone" (icon desc "Public"), "Friends, Followers you follow
back · N friend" (icon "Switch account"), **"Only you"** (icon "Lock"). Tapping "Only you" closes the
sheet and the post-page row reads **"Only you can view this post"** with icon desc "Lock" (fixture
`PostPageOnlyYou`). Selector strategy: content-desc exact "Only you" on the sheet; verification = the
row's text/desc on the post page, so no screenshot is needed here.

*(Superseded 2026-09-28, plan 11 D6 — user decision: "for tiktok, skip the 'only you can view this
post' for 'who can view this post', keep the default to everyone".* The automation described above
was implemented and then reversed: TikTok's `EnterMetadataAsync` no longer opens the
`WhoCanViewSheet` or taps "Only you"; the post stays on its default "Everyone", and the post page's
visibility row is still read back (same selector) but only to log the observed value, never to gate
`ReadyForReview`. `TikTokCapabilities.RestrictsVisibility` is `false`. See `docs/plan/11-music-failure-continues.md`
D6 and `docs/tiktok-automation.md`.)*

**Instagram** (decided: most restrictive option available, if any). The recorded "New reel" screen
(fixture `ShareScreen`) shows no audience row (Tag people / Add location / Add link / Add AI label).
The audience choice, if Instagram offers one for reels ("Everyone" vs "Close friends" or the
"Hide from feed" / "Trial reel" toggles), most likely lives on the screen after `share_button`
("Next", I-Q1) or under an advanced-settings row. Rule for A4-IG: if a control is found, set the
most restrictive option and read it back; if none is found on the confirmed review path,
`RestrictsVisibility = false` and nothing is tapped — never guess coordinates.

**Queue with drafts.** In a multi-platform run with Finish = SaveDraft there is no pause: YouTube →
draft saved → Instagram → draft saved → TikTok → draft saved → summary "3 drafts saved; open each
app to publish". With Finish = StopAtReview the pause per platform of §5.1 applies.

**Order of delivery.** The picker and the union rules ship with the platform-neutral work (A5).
Save-as-draft is a contract change (interface member, state, `ShortDraft.Finish`, fakes,
`SaveDraftStep`) owned by the orchestrator and implemented first on YouTube by A1 + A4, since it
can be hardware-verified today; Instagram and TikTok implement `SaveDraftAsync` as part of their
own packages.
The batch use case, its tests (`PrepareBatchUseCaseTests` on `FakePlatformAutomation`: order,
skip, cancel, failure in the middle, resume) and the UI sections are the last package, after each
platform has passed its own hardware run.

UI-test contract: new `AutomationId`s `PlatformPicker`, `CaptionBox` (alias of `TitleBox` when the label is Caption — keep `TitleBox` stable and only change the header text), existing ids unchanged.

## 6. Per-platform work packages

### 6.1 Instagram (`AtomikSocialFlow.Platforms.Android.Instagram`)

Follows `docs/adding-a-platform.md` §1–§7 literally. Specifics from the survey:

- `InstagramAndroidAutomation`: `OpenAppAsync` (lock check, launch, dismiss known NUX), `OpenCreatorAsync` = share intent (X1) → `Editor`; `SelectVideoAsync` = verify `capture_interactive_drawable_container` present (the intent already selected it); `SelectMusicAsync` per §2.2 steps 2–5; `VerifyMusicSelectedAsync` via the timeline audio row (I6); `ConfigureAudioMixAsync`/`VerifyAudioMixAsync` via the volume card (I7–I9); `EnterMetadataAsync` on the share screen; `NavigateToReviewAsync` stops at `ShareScreenReadyForReview` (I-Q1 decides whether one "Next" tap precedes it); `DetectCurrentScreenAsync` from the catalog.
- `InstagramMusicMatcher`: parse `"Select track <title> by <artist>,..."`; reuse YouTube's normalisation/scoring (extract the shared part into `Platforms.Android` if A4 finds it duplicated — orchestrator approves the move).
- `InstagramAudioMixer`: drag-based with calibration (I8).
- `Selectors/instagram.selectors.json`: `forbidden: true` on `share.shareButton` (`share_button`) and `saveDraft.saveDraftRow` (the "Save draft" row of the *leave-editor* sheet, which is not the review-screen control). `share.saveDraftButton` (`save_draft_button`) is **allowed** for `SaveDraftAsync` only (FR-13), with an id-exact strategy and a fixture test that it never resolves to `share_button`. Allow-list in the reflection test: `share_button` (recognition only, like YouTube's `details.uploadButton`).
- Tests: fixture detection for the 14 recorded screens, step tests on `FakeAdbClient`, matcher/mixer unit tests, publish-safety reflection test, forbidden-selector test, DI test.
- Hardware: the §8 checklist of `docs/adding-a-platform.md` + I-Q1..I-Q4, logged in `docs/hardware-test-log.md`.

### 6.2 TikTok (`AtomikSocialFlow.Platforms.Android.TikTok`)

- `TikTokAndroidAutomation`: `OpenAppAsync` (lock check, launcher intent, tap-to-pause, `Home` by tab descs, `Back` for stray sheets); `OpenCreatorAsync` = share intent → `Editor`; `SelectVideoAsync` = verify editor; `SelectMusicAsync` = open sheet, iterate tabs Favorites → Recent → For You, match rows, handle the pre-selected sound (T6), else `MusicSelectionOutcome` that triggers the existing `ManualActionRequired` path with the query text ("search `<artist> - <title>` in the sound picker and add it, then continue"); `VerifyMusicSelectedAsync` = `tv_top_text` (T8); `ConfigureAudioMixAsync` = tap-by-fraction, `Unverified` (T7, decision 3); `EnterMetadataAsync` on the post page; `NavigateToReviewAsync` stops at `PostPageReadyForReview`.
- `TikTokMusicMatcher`: parse `title` + `tv_author` (`"<artist> · <n> posts"`, strip U+200E), reuse the shared scorer.
- `TikTokAudioMixer`: set-only in v1; a `ScreenshotSliderReader` (thumb detection inside `SeekBar` bounds via `screencap`) as the follow-up that upgrades `Unverified` → `Applied`.
- `Selectors/tiktok.selectors.json`: descs/texts first, stable ids second (`tv_top_text`, `volume_click_view`, `volume_layout`, `tv_music_select_name`, `upload_hot_area`, `video_record_new_scene_root`), obfuscated ids never. `forbidden: true` on `editor.yourStory` ("Your Story"), `editor.share` (rail desc "Share"), `post.postButton` ("Post"), `close.sendToFriends` (if it ever becomes visible). `post.draftsButton` (text-exact "Drafts") is **allowed** for `SaveDraftAsync` only (FR-13) with a fixture test that it never resolves to the `Post` node 20 px away. Allow-list: `Post` button (recognition only).
- Tests: as Instagram, with the 12 recorded screens; an explicit test that `SelectMusicAsync` never opens `ChooseMusicActivity`'s search (T5) and returns the manual-action outcome when no tab row matches.
- Hardware: §8 checklist + T-Q1..T-Q5.

### 6.3 Agents, dependencies, sequencing (proposal)

```
Orchestrator: this plan validated by the user; contract checks (AndroidIntent flags, DragAsync)
      |
      v
A2  Infrastructure.Adb: intent renderer (--eu / grant flag), tests            ─┐
A5  Presentation/App: platform picker, capability-driven cards, labels,        ├─ parallel
    settings.LastPlatform, UI-test extension (pick each platform, check cards) ─┘
      |
      v
A4-IG  Platforms.Android.Instagram + tests (fixtures already recorded)
      |
      v  hardware run (orchestrator + user): I-Q1..I-Q4 answered, log entry
A4-TT  Platforms.Android.TikTok + tests   (may start in parallel with A4-IG if the user chooses)
      |
      v  hardware run: T-Q1..T-Q5 answered, log entry
A6  traceability (new AC-I*, AC-K* rows), coverage; A7 docs (README, adding-a-platform.md → "two worked examples", youtube-automation.md siblings, CHANGELOG)
```

Exit criteria mirror YouTube's: unit suite + format green, hardware suite green per platform,
UI end-to-end run (`ASF_UI_RUN_WORKFLOW=1`) reaching "Ready for review" per platform, `docs/hardware-test-log.md` entries.

## 7. Acceptance criteria to add (`docs/plan/04`)

- **AC-P1** The Prepare page offers every registered platform; switching platform re-validates the video against that platform's constraints and shows only the cards its capabilities support.
- **AC-P2** Step labels, copy and the completed bar name the selected platform; no YouTube wording appears when Instagram or TikTok is selected.
- **AC-P3** With several platforms selected, the video must satisfy every selected platform's constraints and each error names its platform; the Title field appears only when YouTube is selected; the Caption field's counter reflects the strictest selected limit.
- **AC-P4** A multi-platform run prepares the platforms one after the other, stops at each platform's review screen, and only continues to the next platform after the user presses Continue (Skip and Cancel are available); the transfer happens once; a failure or manual action on one platform does not affect the platforms already ready for review.
- **AC-I1..I6** Instagram: intent entry lands in the editor; music matched and verified through the timeline row; music volume applied and read back; caption entered and read back; stops on the share screen with `share_button` visible; `share_button` never tapped (reflection + forbidden tests), `save_draft_button` only by `SaveDraftAsync`.
- **AC-K1..K6** TikTok: intent entry; music matched only within the sheet tabs, manual action otherwise; volume set (`Unverified` accepted); caption entered and read back; stops on the post page with `Post` visible; `Post`/`Your Story`/`Share` never tapped, `Drafts` only by `SaveDraftAsync`.
- **AC-Y-visibility / AC-I8** *(FR-14)* YouTube Private and Instagram's most restrictive audience option (if any) are set and read back before `ReadyForReview`; a run whose visibility cannot be confirmed pauses instead of completing. **AC-K8** *(superseded 2026-09-28, plan 11 D6)* originally read "TikTok 'Only you'"; TikTok is now exempt from FR-14 — it keeps its default "Everyone", `RestrictsVisibility` is `false`, and the visibility row is read back for logging only.
- **AC-I7 / AC-K7 / AC-Y-draft** *(FR-13)* With Finish = SaveDraft, each platform taps its own draft control only after its review screen was confirmed, verifies it left the creation flow, and ends in `DraftSaved`; the publish control's bounds are never tapped (asserted on the fake's recorded taps against the review-screen fixture).
- **AC-Q** (extend) the publish-safety reflection test runs against all three platform assemblies.

## 8. Risks specific to these platforms

| Risk | Mitigation |
|---|---|
| TikTok obfuscated ids change every release | desc/text selectors, English-only, fixture-versioned catalog, override directory hot-fix (already exists) |
| TikTok "Your Story" one-tap publish sits 300 px from "Next" | `forbidden` selector + `UiDriver` guard + step test asserting the tap coordinates never fall inside its bounds |
| Save-draft controls (now tappable, FR-13) sit next to Post / Share / Upload on all three review screens | Exact id/text strategies only for draft selectors; per-platform fixture test that the draft selector and the publish selector resolve to different nodes; `SaveDraftAsync` is the only caller and runs only after `ReviewReadiness.Ready`; the publish selectors keep `forbidden` and the `UiDriver` guard |
| Instagram `share_button` labelled "Next" (I-Q1) | Survey stopped before it; the user confirms by hand; selector guarded by text |
| Lynx/Compose surfaces growing (TikTok search today, maybe more tomorrow) | Every step has a manual-action fallback with exact instructions; the run never guesses coordinates from a screenshot for a publish-adjacent control |
| Share intent needs a MediaStore id/URI | Transfer already returns both; if the URI grant fails on a device, stop with "select the video in the gallery" manual action |
| Both apps' NUX sheets | catalogued `Nux*` screens with acknowledgement-only dismissals |
