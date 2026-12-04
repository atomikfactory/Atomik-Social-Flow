# YouTube Android automation

This describes what `AtomikSocialFlow.Platforms.Android` (platform-neutral engine) and
`AtomikSocialFlow.Platforms.Android.YouTube` (the concrete `IMobilePlatformAutomation` for YouTube)
actually do, for anyone extending the flow, debugging a failure, or adding a second platform later.
The recorded source of truth for screens/selectors is `docs/plan/07-youtube-ui-survey.md`; this
document explains how the code turns that survey into behaviour.

## Publish safety (read this first)

**The automation never taps Upload, Publish, or Post.** It **does** tap "Save draft" — but only from
`SaveDraftAsync`, only after the review screen has been reconfirmed, and only when the user chose the
Save-as-draft run finish (FR-13, `docs/plan/09-tiktok-instagram.md` §5.2); see "Saving a draft" below.
Recovery from a dirty phone — the "Discard edits / Save as draft" and "Delete / Save and exit" sheets
— resolves the destructive option by content-desc only, because on 21.37.47 the sheet's resource ids
point the other way round; see "The two dirty-phone sheets" below and `docs/hardware-test-log.md`,
2026-09-22 evening. This is enforced at three levels:

1. `details.uploadButton` is marked `"forbidden": true` in `Selectors/youtube.selectors.json`.
   `UiDriver.TapAsync`/`TypeIntoAsync` check the selector's `Forbidden` flag and throw
   `ForbiddenActionException` **before making any ADB call** if a caller ever asks to act on one
   (AC-Y8). `NavigateToReviewAsync` only ever *resolves* (reads) the upload button to confirm it is
   visible — never taps it. `details.saveDraftButton` is **not** forbidden (it lost that flag when
   FR-13 shipped): it resolves by id + exact text (`shorts_snapshot_bottom_button`, "Save draft") so
   it can never land on the upload button beside it, and the only caller anywhere in `src/` that
   resolves or taps it is `SaveDraftAsync`.
2. A reflection test (`PublishSafetyReflectionTests`) scans every public type/member declared in both
   assemblies against `/publish|post|submit|upload(?!Details|Activity|Intent)/i` and fails the build if
   anything new matches without being added to its documented allow-list. The regex does not match
   "draft", so `SaveDraftAsync` needed no allow-list entry.
3. `IMobilePlatformAutomation` has no `PublishAsync`/`PostAsync`/`SubmitAsync`/`UploadAsync` member
   (see `docs/plan/03-domain-and-interfaces.md` §3) — there is nothing to call even if someone wanted
   to. `SaveDraftAsync` is the sole, deliberate exception: the only interface member allowed to act on
   a control that sits next to a publish control, and it must return `DraftOutcome.Unsupported`
   immediately when `Capabilities.SupportsDrafts` is false.

The automation's last step, `NavigateToReviewAsync`, returns `ReviewReadiness.Ready` once the
`UploadDetailsReadyForReview` screen is confirmed (by screen detection **and** by resolving, read-only,
the now-visible `details.uploadButton`). Nothing after that is automated; the human presses Upload on
the phone.

## The flow, screen by screen

`YouTubeAndroidAutomation` implements one `IMobilePlatformAutomation` method per workflow step; each
delegates to small page objects (`src/AtomikSocialFlow.Platforms.Android.YouTube/PageObjects/`) built
around a `UiDriver` bound to the session's device serial and YouTube's own selector catalog
(`IUiDriverFactory.Create(serial, catalog)` — shared with Instagram's and TikTok's automations,
`docs/architecture.md` §6).

| Step (method) | Screens visited | What happens |
|---|---|---|
| `OpenAppAsync` | (any) -&gt; `Home` | Launches `com.google.android.youtube` via `am start` (see below), waits for **any of** `Home`, `DiscardEditsPrompt`, or `CameraCloseSheet` (a leftover Shorts session can show either sheet instead of Home — see "The two dirty-phone sheets" below); if some other screen is showing, presses Back up to 5 times, re-checking after each press (a recognised sheet is handled per `DiscardExistingDraftOnEntry` rather than just pressed past); as a last resort, force-stops and relaunches the app under that same option. |
| `OpenCreatorAsync` | `Home` -&gt; (`DraftPrompt`) -&gt; `ShortsCamera` -&gt; `GalleryPicker` | Delegates to `IYouTubeEntryStrategy` (`CreateButtonEntryStrategy`, the only strategy in v1): tap Create, then wait for **either** `ShortsCamera` or `DraftPrompt` (survey S14 — an interrupted earlier creation leaves a draft and YouTube asks "Continue your draft video?" instead of opening the camera). See "The draft prompt" below for how that branch is handled. Then tap the gallery-import button, wait for `GalleryPicker`. |
| `SelectVideoAsync` | `GalleryPicker` -&gt; `GalleryPickerSelected` -&gt; `TrimScreen` -&gt; `ShortsEditor` | Finds the thumbnail whose content description equals the transferred file's name (survey S7), scrolling up to 3 times if not visible (the transfer stamps the file's mtime to "now" so it sorts first in "Recents", survey S21; a miss fails naming the file); taps it, taps Next, pauses the trim preview *before* waiting for `TrimScreen` (survey S3/S17 — see below), waits for `TrimScreen` **or** `ShortsEditor` (the Pixel 11 opens the editor straight away, survey S22; then it stops there), pauses again (a no-op if the first pause already caught it), taps Done. |
| `SelectMusicAsync` | `ShortsEditor` -&gt; `SoundPicker` -&gt; `SoundSearch` -&gt; `SoundSearchResults` -&gt; `ShortsEditorWithSound` | Opens the sound picker, types `MusicSelection.Query` ("Artist Title" by default) and submits with Enter, waits (up to 15 s) for at least one parsable result row to appear (survey S16 — the results list renders before any row arrives from the network), parses every row (`SoundResultRow.Parse`) and matches them against the catalog track (`YouTubeMusicMatcher`). `Selected` taps the row then "Add this music to your video" within it. `NotFound`/`Ambiguous` return immediately and **leave the picker open** with no further taps — the workflow engine is expected to pause for a manual action. |
| `VerifyMusicSelectedAsync` | `ShortsEditorWithSound` (or still the picker) | Reads `sound_button_title`; "Add sound" -&gt; `Mismatch`; a title matching the track -&gt; `Verified`; unreadable (picker still open) -&gt; `Unverifiable`. |
| `ConfigureAudioMixAsync` | `ShortsEditorWithSound` -&gt; `VolumeSheet` -&gt; `ShortsEditorWithSound` | Opens the volume sheet, delegates the slider mechanics to `YouTubeAudioMixer` (below), taps Done. |
| `VerifyAudioMixAsync` | same | Re-opens the sheet, reads both gain labels, taps Done, compares to the requested mix. |
| `EnterMetadataAsync` | `ShortsEditorWithSound` -&gt; `UploadDetails` -&gt; (`UploadDetailsExpanded`) -&gt; `DescriptionEditor` -&gt; `UploadDetails` -&gt; (`VisibilityPicker`) -&gt; `UploadDetailsReadyForReview` | Types the title into the caption field (select-all + replace, read-back verified). Taps "Show more" if present, taps the "Add description" row (the 3rd not-accessibility-friendly row — survey S10), waits for `DescriptionEditor`, types the description, taps Back, reads the caption back. Any failure to reach/verify a field returns `PartiallyEntered` naming the field, not a hard `Result` failure, unless the underlying ADB call itself failed. Once title and description are both confirmed, forces visibility to Private (FR-14 — see "Visibility: always Private" below) and reports the verified option (or null) alongside the entered text. |
| `NavigateToReviewAsync` | `UploadDetailsReadyForReview` | Confirms the screen (detection + read-only forbidden-selector resolution) and stops. |
| `SaveDraftAsync` | `UploadDetailsReadyForReview` -&gt; (`Home` or `ShortsCamera`) | See "Saving a draft" below. |
| `DetectCurrentScreenAsync` | (any) | Runs `ScreenDetector` against a fresh dump; used for resume and diagnostics. |

### Launching the app (survey S1)

`AndroidIntent.LaunchPackage("com.google.android.youtube")` finds the launcher activity with
`cmd package resolve-activity --brief`, then runs `am start -n '.../.app.honeycomb.Shell$HomeActivity'`. The
quotes matter: an unescaped `$` makes `am` report that the activity does not exist. Do not go back to `monkey`:
it turns the phone's auto-rotate on when it exits, which undoes the portrait lock (`IScreenRotationLock`).

### The video-preview idle problem (survey S3/S13/S17)

`uiautomator dump` fails with `UiNotIdle` while a video preview animates (the trim screen, the
editor). A not-idle dump costs UIAutomator's own ~11 s internal idle timeout (survey S17), so retrying
it blindly at the ADB layer multiplies the wait; `AdbClient` therefore returns `UiNotIdle` after a
single attempt and leaves the decision to `UiDriver`. `UiDriver.DumpAsync` itself still retries up to 3
times with a 500 ms backoff (for ordinary "just finished animating" cases), but page objects that know
a preview may be autoplaying (the trim screen, `ShortsEditor`) call
`UiDriver.PausePreviewIfPresentAsync` *before* waiting for the screen, not after:

- It performs a single raw dump (no retry). If that dump is not idle, it taps a fallback point blindly
  (see below) — there is no hierarchy to resolve a selector against yet.
- If the dump succeeds, and a `pausedIndicatorSelectorName` is given (e.g. `trim.playButton`, the "Play"
  overlay only visible while paused) and it resolves, the preview is already paused and nothing is
  tapped — tapping again would resume playback.
- Otherwise it taps the preview container itself (`previewSelectorName`) if present, or does nothing if
  neither is present.

`SelectVideoAsync` calls it twice: once blindly right after tapping Next (before `TrimScreen` can even
be detected), and again once `TrimScreen` is confirmed (a no-op if the first call already paused it).

**Fallback tap point.** When there is no hierarchy to resolve a selector against, `UiDriver` derives a
point at 50% of the screen's width and 46% of its height (the recorded preview containers sit slightly
above the exact middle), preferring, in order: the screen size implied by the most recent successful
dump's node bounds (`UiDriver` records the furthest-right/furthest-down bounds seen on every successful
dump); failing that, `adb shell wm size` (parses `"Physical size: 1080x2400"`) read fresh; failing that,
the hard-coded Pixel 8 size (1080x2400) this catalog was recorded on. This makes the fallback point
adapt automatically to a different resolution/DPI (survey open question #5) as soon as any dump has
succeeded or `wm size` answers — see "Known limitations" below for what's still a heuristic.

### The draft prompt (survey S14)

An interrupted earlier creation (the app was killed, a previous automated run crashed) leaves YouTube
with a draft. Tapping Create then shows an Android alert, "Continue your draft video?", instead of
opening `ShortsCamera` — recorded as the `DraftPrompt` fixture/screen (`android:id/button1` "Continue",
`android:id/button2` "Start over"). `CreateButtonEntryStrategy` waits for **either** `ShortsCamera` or
`DraftPrompt` after tapping Create:

- By default (`AndroidAutomationOptions.DiscardExistingDraftOnEntry = false`), a shown `DraftPrompt`
  stops the run with `AutomationErrorCodes.DraftPromptShown` and a message asking the user to choose on
  the phone (discarding someone's draft is destructive, so the automation never guesses).
- With `DiscardExistingDraftOnEntry = true`, it taps "Start over" (`YouTubeSelectors.DraftStartOver`),
  which discards the draft, then waits for `ShortsCamera` as normal. The hardware test suite enables
  this (draft-carrying accounts from prior interrupted runs are test artefacts, not user data).

### The two dirty-phone sheets (hardware finding, 2026-09-22 evening)

A session left inside the Shorts creator (the app was killed, a previous run crashed mid-flow) does
not always reach `Home` even after Back presses — YouTube shows one of two action sheets instead,
discovered on real hardware while investigating an `OpenApp` failure on YouTube 21.37.47.
`OpenAppAsync` waits for **any of** `Home`, `DiscardEditsPrompt`, or `CameraCloseSheet` after each
Back press (`UiDriver.WaitForAnyScreenAsync`), so it can branch on which one actually showed instead
of treating either as a screen-detection failure:

- **`DiscardEditsPrompt`** ("Discard edits / Save as draft / Cancel") appears when Back is pressed
  from inside an open editor session. **The sheet's resource ids point the opposite way from what
  their names suggest**: `close_bottom_sheet_reshoot` carries the content-desc "Discard edits", and
  `close_bottom_sheet_exit` carries "Save as draft" — the reverse of what a naive id-based selector
  would assume. `discardEdits.discard` and `discardEdits.saveDraft` therefore resolve **by
  content-desc only**, never by resource id, and
  `SelectorCatalog_DiscardEditsSheet_DiscardAndSaveDraftResolveToDifferentNodesByDescription` plus a
  tap-bounds assertion in the automation's own tests pin that they never resolve to the same node.
- **`CameraCloseSheet`** ("Delete / Save and exit / Cancel") is a *second*, distinct sheet shown when
  closing the camera after "Discard edits" was already tapped — discarding edits drops the changes
  but leaves the clip in the project, so closing the (now-empty) camera asks again. It reuses the same
  `close_bottom_sheet_*` ids with the same reversed mapping (`reshoot` = "Delete").
- By default (`DiscardExistingDraftOnEntry = false`), either sheet stops the run with the same
  ACTION-REQUIRED guidance as the draft prompt. With the option on, `OpenAppAsync` taps the
  *destructive* option by content-desc (`discardEdits.discard` "Discard edits", or
  `cameraClose.delete` "Delete"), then continues waiting for `Home`/the next sheet/the camera to
  close; if Back presses still do not reach `Home`, a last-resort force-stop-and-relaunch of YouTube
  is tried before giving up.

These sheets are unrelated to `SaveDraftAsync` (below): they are triggered by the automation's own
*recovery* path leaving an editor with unsaved edits, not by a completed run's chosen finish, and
their "Save as draft"/"Save and exit" rows stay untouched — the automation only ever taps the
destructive option on these two sheets.

### Stacked layers (survey S4)

A dump can contain more than one YouTube "layer" at once — e.g. the sound picker's browse content
(`reel_pivot_root_view`) and its search content (`music_search_root`) can both be present, with the
editor underneath either. Each layered screen declares a `layerRootResourceId`; `ScreenDetector` picks
the *active* layer by the highest `layerPriority` declared by any screen for a root actually present
in the dump (not by dump order — a browse-layer node was observed appearing *after* the search layer's
in document order in some captures, so order alone is not a reliable stacking signal). A screen with no
`layerRootResourceId` scores 0 whenever *any* known layer is active, so the base editor never wins
against an open picker/volume sheet.

### Music matching (survey S8, S15, S16)

Sound search rows look like `"<title>, <channel>, <duration>[, <count> Shorts], Play a preview"`,
parsed from the right (`SoundResultRow.Parse`) since the title can itself contain commas. Popular
tracks carry an extra usage-count segment before the preview suffix (e.g. `"September, Earth, Wind &
Fire, 1 minute, 159K Shorts, Play a preview"`, `"misery., pupsies, 1 minute, 30 seconds, 2M Shorts, Play
a preview"` — note the duration itself can span two comma-separated words). The parser strips, in
order from the right: the fixed `"Play a preview"`/`"Stop the preview"` suffix; an optional `"<count>
Shorts"` segment (`^[0-9][0-9.,]*[KM]?\s+Shorts$`); one or two segments matching a duration word
(`^\d+\s+(minute|minutes|second|seconds)$`); then the single segment before that is the channel, and
everything left is the title. A row with multiple credited artists (e.g. `"Sunflower (...), Post
Malone, Swae Lee, ..."`) is a known limitation — see below.

Two more issues surfaced by the first hardware runs, both handled in `SoundPickerScreen`:

- **S16 — results load after the results list exists.** `music_search_content_recycler_view` renders
  before YouTube has fetched any rows, so matching immediately after `SoundSearchResults` is detected
  finds nothing. `WaitForResultRowsAsync` polls (up to 15 s) until at least one row parses successfully.
- **S15 — every row appears twice.** A non-clickable outer container and the clickable inner row share
  the same content description; `GetResultRowsAsync` deduplicates by description, preferring the
  clickable node. After tapping a row, its description changes (the suffix flips to "Stop the preview")
  and the clickable inner row shrinks to make room for the "Add this music to your video" button, so
  `SelectRowAsync` re-locates the row by its `"<title>, <channel>, "` prefix (rather than by the stale
  node/bounds) and searches for the add button within that re-located container.

`YouTubeMusicMatcher` normalizes
both sides (lower-case, diacritics stripped via Unicode NFD, punctuation collapsed, noise tokens like
"official"/"video"/"hd" dropped) and scores a weighted token-overlap: half for how much of the track's
title the candidate's title covers, half for how much of the track's artist the candidate's channel
*or* title covers (so "Crowd Noise, atomik circus, ..." matches Artist=Atomik Circus/Title=Crowd Noise,
while "Atomik Circus (2004) Trailer, Smeagol, ..." does **not** match a track whose title isn't about
that trailer, even though the artist name appears in the video title). Aliases are tried on both sides.
Threshold 0.85 to select; two-or-more candidates within 0.05 of the top score -&gt; `Ambiguous`.

### Volume sliders (survey S9)

Each track row exposes a `track_name`, a `track_gain` ("100%") and a `slider` `SeekBar`; tapping the
slider at `left + fraction * width` sets that exact percentage. `YouTubeAudioMixer` reads the current
gain, skips a track already at the target, otherwise taps once at `target/100` and re-reads, applying a
linear correction (`fraction += (target - observed) / 100`) for up to 3 attempts. Only returns
`Applied` when both labels read back exactly the requested percentages; otherwise `Unverified` with
whatever was last observed — never reported as applied on a guess.

### Description entry (survey S10)

The option rows under `UploadDetails` ("Visibility", "Select audience", "Add description", ...) are
NAF (not-accessibility-friendly) `ViewGroup`s with no text/content-desc, so `details.addDescriptionRow`
is a `nafRowIndex`+`containerResourceId` selector (the 3rd NAF row under `scroll_container`), not a
resourceId/text selector. After tapping it, the automation *always* confirms `DescriptionEditor` was
actually reached (survey open question #1: the row index could shift if the account has extra
channel-specific options) — if not, `EnterMetadataAsync` returns `PartiallyEntered(["description"])`
rather than typing into whatever screen happened to be showing.

`UploadDetailsReadyForReview` is told apart from `UploadDetailsExpanded` by the description row's own
height growing once a description is present (1377-1524px vs 1377-1570px in the recorded fixtures) —
`details.addDescriptionRowFilled` is the same NAF-row selector with a `minHeight` clause.

### Visibility: always Private (FR-14, survey S20)

*"Keep it private if in doubt"* (the user's rule, `docs/plan/09-tiktok-instagram.md` §5.3): once the
title and description are both confirmed, `EnterMetadataAsync` forces the Short's visibility to
**Private** before it will report the review screen ready, as a safety net independent of the
publish-safety layers above — if a human (or a bug) ever pressed Upload by mistake, the Short would
still go out private, never public. `YouTubeCapabilities.Value.RestrictsVisibility` is `true` (see
`docs/architecture.md` §4).

`TryConfirmPrivateVisibilityAsync` (never a hard failure — any miss just leaves the visibility
unconfirmed, letting the workflow engine pause instead):

1. Taps `details.visibilityRow` (the first NAF row under `scroll_container`, same recognition idiom
   as the description row) and waits for the `VisibilityPicker` screen.
2. Taps `visibility.privateRow` unconditionally — a no-op if Private was already selected, which keeps
   the one safety-relevant check (the read-back after tapping) as the sole source of truth rather than
   trusting a first read of "what's already selected".
3. Waits 1 s, then reads back which option is actually selected. **The picker's Public/Unlisted/Private
   rows are NAF `ViewGroup`s with no text or checked state anywhere in the tree** (survey S20), so the
   read-back is a **screenshot pixel check**: `VisibilityPickerScreen.ReadSelectedOptionAsync` resolves
   each row's bounds from a fresh dump, takes one raw screenshot (`UiDriver.CaptureRawScreenshotAsync`),
   and `VisibilityPixelReader` classifies each row's radio-centre pixel (x = 94 within the row) as
   filled (~(241,241,241), bright) or empty (~(15,15,15), dark) — returning the option name only when
   **exactly one** row reads bright, null on anything ambiguous.
4. Only when the read-back says exactly "Private" does it tap Back and wait for
   `UploadDetailsReadyForReview`; the confirmed value ("Private") becomes
   `MetadataOutcome.Entered.VerifiedVisibility`. Any failure along the way — the row doesn't resolve,
   the picker never opens, the tap fails, the read-back isn't "Private", the return trip doesn't reach
   the details screen — returns null without touching anything else in particular, a failed read-back
   is never followed by a Back tap, so the phone is left on the picker for the user to finish by hand.

`MetadataEntryStep` (`docs/architecture.md` §8) is the platform-neutral gate this feeds: on any
platform whose capabilities set `RestrictsVisibility` (YouTube included), a null `VerifiedVisibility`
pauses the run with ACTION REQUIRED instead of ever reaching `ReadyForReview` — visibility is
confirmed private, or the run does not complete.

## Verification points (what gets read back, not just tapped)

- Video selected: `selected_state` == "1" on the thumbnail (by content-desc == file name).
- Music selected: `sound_button_title` equals the matched title.
- Audio mix: both `track_gain` labels, read back after every slider tap.
- Title/description: read back from the `EditText`/description editor's own `text` attribute after
  typing (normalizing CRLF to LF) — `UiDriver.TypeIntoAsync` fails with
  `AutomationErrorCodes.VerificationFailed` if the read-back does not match what was sent.
- Visibility (FR-14): a screenshot pixel read-back of the "Set visibility" picker's radio buttons,
  confirmed as exactly "Private" before the review screen is reported ready — see above.
- Ready for review: `UploadActivity` resumed, `upload_bottom_button` visible (read-only), the screen
  detector's own confidence &gt;= 0.8.

## Non-ASCII text and other manual-action triggers

`input text` cannot reliably deliver non-ASCII characters (survey S5/open question #4; on Android 17
it throws inside `InputShellCommand.sendText` for anything outside printable ASCII) — but that is no
longer a dead end. `AdbClient.SendTextAsync` normalizes line endings first ("\r\n" and a lone "\r",
which is what WinUI's multi-line `TextBox` actually writes for Enter, both become "\n"), types pure
printable ASCII (+ "\n") with `input text` exactly as before, and for anything else (accents, curly
quotes, em dashes, emoji, ...) sets the device's clipboard through a small on-device helper — our own
~3 KB dex (`tools/android-helper/src/asf/Clip.java`, embedded in `AtomikSocialFlow.Infrastructure.Adb`
and pushed to `/data/local/tmp/asf-clip.dex` once per device per run) run with `app_process` as the
shell user, calling the hidden `IClipboard.setPrimaryClip` — then sends `KEYCODE_PASTE`. This
overwrites whatever was already on the phone's clipboard. `SendTextAsync` only returns
`AdbErrorCodes.UnsupportedText` if *neither* path could deliver the text (e.g. the helper could not be
pushed or failed to run), which `UiDriver.TypeIntoAsync` surfaces as a plain `Result` failure with that
same code (`AutomationErrorCodes.UnsupportedText` is used for automation-layer-detected cases; the
ADB-layer code passes through unchanged when it originates there). `EnterMetadataAsync` turns a failure
while typing the title/description into `MetadataOutcome.PartiallyEntered([...])` rather than a hard
failure, so the workflow engine can pause with an ACTION REQUIRED prompt instead of aborting the run.
The same "return a soft outcome, not a hard failure" pattern applies to `SelectMusicAsync`
(`NotFound`/`Ambiguous`) and to any failure to verify a screen transition during metadata entry.
See `docs/adb-setup.md` for what the helper writes to the device and `docs/plan/10-pixel-11-field-fixes.md`
(finding F2) for how this was diagnosed and validated.

## Saving a draft (FR-13)

The run's finish (`ShortDraft.Finish`, `RunFinish.StopAtReview` by default or `RunFinish.SaveDraft`,
chosen by the user before Prepare) decides what happens once `NavigateToReviewAsync` has confirmed the
review screen. With `SaveDraft`, the workflow engine adds one more step (`SaveDraftStep`) that calls
`SaveDraftAsync`:

1. Re-runs `DetectCurrentScreenAsync` and requires `UploadDetailsReadyForReview` at >= 0.8 confidence
   — **never** taps blindly from whatever the caller believes the state to be.
2. Taps `details.saveDraftButton` (`shorts_snapshot_bottom_button`, exact text "Save draft") — a
   different, adjacent control from `details.uploadButton`; `SelectorCatalog_DiscardEditsSheet_DiscardAndSaveDraftResolveToDifferentNodesByDescription`-style
   fixture tests exist for exactly this pattern across all three platforms (`docs/architecture.md`
   §7).
3. Waits for **either** `Home` or `ShortsCamera` (YouTube returns to Home in the confirmed hardware
   survey step, but the empty camera is tolerated too) and reports `DraftOutcome.Saved` with whichever
   screen was reached, or `DraftOutcome.Unverified` if neither appears within 15 s.

`SaveDraftStep` maps `Saved` to a normal step completion (`WorkflowState.DraftSaved`, terminal,
`WorkflowStatus.Completed`) and `Unverified` to a `ManualActionRequired` pause asking the user to save
the draft on the phone by hand and continue — it never re-taps the button itself. Saving a draft is
**not** publishing: the Upload/Publish control beside it stays `forbidden` throughout, and nothing
about `RunFinish.SaveDraft` changes any of the four publish-safety layers above. A draft saved this way
reappears the next time Create is tapped as the "Continue your draft video?" prompt (`DraftPrompt`,
survey S14) — so `DiscardExistingDraftOnEntry` must stay off for any later run that should not silently
discard it.

## Known limitations

These are open items from the first hardware runs (`docs/hardware-test-log.md`,
`docs/plan/07-youtube-ui-survey.md` §3) that the automation works around rather than solves outright:

- **The description row is still located by position.** `details.addDescriptionRow` is the 3rd NAF row
  under `scroll_container` (survey S10); this worked on the account tested, but a different
  channel/account with extra rows (e.g. Shorts monetisation options) could shift the index. The
  automation always confirms `DescriptionEditor` was actually reached after tapping and returns
  `PartiallyEntered(["description"])` instead of typing into the wrong screen if not — but it cannot
  detect a *different, still-plausible-looking* row being tapped by mistake.
- **The fallback preview tap point is a heuristic, not a measurement.** It adapts to the device's real
  screen size (from a prior dump or `wm size`) but the 50%/46% position itself was tuned against the
  recorded Pixel 8 fixtures; a YouTube layout change that moves the preview container would need this
  revisited, and it can only ever be a blind tap (no selector to verify against) by construction.
- **Non-ASCII titles/descriptions go through the clipboard-paste helper, not `input text`.** `input
  text` cannot deliver non-ASCII characters (survey S5), but `AdbClient.SendTextAsync` now routes such
  text through the on-device clipboard helper instead (see "Non-ASCII text and other manual-action
  triggers" above); the workflow only falls back to asking the user to type the field manually
  (`MetadataOutcome.PartiallyEntered`) if that helper itself fails to deploy or run.
- **A row with multiple credited artists parses its channel/title boundary "wrong".** E.g. `"Sunflower
  (...), Post Malone, Swae Lee, 1 minute, 1M Shorts, Play a preview"` parses as
  channel `"Swae Lee"`/title `"...Post Malone"` rather than channel `"Post Malone, Swae Lee"` — the
  parser has no way to tell a channel-internal comma from a title-internal one. This only affects the
  `Label` shown to a human on `NotFound`/`Ambiguous`; matching itself is comma-insensitive
  (`YouTubeMusicMatcher` tokenizes both sides), so it does not affect whether a track is found.
- **The Save-draft finish is unit- and fixture-tested but not yet hardware-run.** The button, its
  screens, and the forbidden-selector distance from Upload are all covered by
  `tests/AtomikSocialFlow.Platforms.Android.YouTube.Tests`, but no `docs/hardware-test-log.md` entry
  yet records tapping "Save draft" for real and confirming YouTube actually returns to Home/the
  camera afterward.
- **The `DiscardEditsPrompt`/`CameraCloseSheet` recovery path is hardware-confirmed once** (E2E run 10
  in `docs/hardware-test-log.md`, 2026-09-22 evening: "the run could only reach Home through the
  discard and camera-close sheets"), but the reversed-id discovery (`discardEdits.discard` resolving
  by content-desc rather than resource id) came from that same session, so it has less repeat coverage
  than the rest of the flow.

## Extending to a new selector-catalog version

See `docs/updating-selectors.md`.
