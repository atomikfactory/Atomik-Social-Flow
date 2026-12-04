# TikTok Android automation

This describes what `AtomikSocialFlow.Platforms.Android.TikTok` (the concrete
`IMobilePlatformAutomation` for TikTok) actually does, for anyone extending the flow, debugging a
failure, or comparing it against `docs/youtube-automation.md`/`docs/instagram-automation.md`'s
siblings. It shares `AtomikSocialFlow.Platforms.Android` (the platform-neutral `UiDriver`, selector
engine, and screen detector) with YouTube and Instagram. The recorded source of truth for
screens/selectors is `docs/plan/09-tiktok-instagram.md` §3 (the Phase 14 UI survey, TikTok 46.9.3,
`com.zhiliaoapp.musically`); this document explains how the code turns that survey into behaviour.

## Publish safety (read this first)

**The automation never taps Post, "Your Story", the editor's rail "Share", "Send to friends", or the
post page's own "Drafts" button except from `SaveDraftAsync`.** This is enforced the same way as
YouTube and Instagram (`docs/architecture.md` §7):

1. `editor.yourStory` (`tv_quick_publish`, text "Your Story" — a **one-tap publish** sitting roughly
   300 px from "Next"), `editor.share` (the rail's "Share" content-desc), `close.sendToFriends`, and
   `post.postButton` (text "Post") are all `"forbidden": true` in `Selectors/tiktok.selectors.json`.
   `UiDriver.TapAsync`/`TypeIntoAsync` throw `ForbiddenActionException` **before making any ADB call**
   if a caller ever asks to act on one; `ForbiddenSelectorTests` proves this for every one of them by
   name, and a separate assertion
   (`SelectorCatalog_DraftsAndPostButtons_ResolveToDifferentNodesOnThePostPageFixture`) pins that
   `post.draftsButton` ("Drafts", 20 px from "Post" per the survey) can never resolve to the same node
   as `post.postButton`. `NavigateToReviewAsync` only ever *resolves* (reads) the Post button to
   confirm it is visible — never taps it.
2. A reflection test (`PublishSafetyReflectionTests`, mirroring YouTube's) scans every public
   type/member declared in `Platforms.Android` and `Platforms.Android.TikTok` against
   `/publish|post|submit|upload(?!Details|Activity|Intent)/i` and fails the build if anything new
   matches without being allow-listed (the one allowed exception is the `Post` button's own
   recognition-only reference, the same idiom as YouTube's `DetailsUploadButton`).
3. `IMobilePlatformAutomation` itself has no `PublishAsync`/`PostAsync` member — there is nothing to
   call even if someone wanted to.

The automation's last step, `NavigateToReviewAsync`, returns `ReviewReadiness.Ready` once the
`PostPage` screen is confirmed by detection, a non-empty caption, **and** a read-only resolution of
`post.postButton`. Nothing after that is automated; the human presses Post on the phone.

## Entry: the share intent lands directly in the editor

Like Instagram (and unlike YouTube), TikTok's own `SystemShareActivity` handles an `ACTION_SEND` of
`video/mp4` and opens its editor **directly with the clip already loaded** (survey X1) — the only
entry strategy, with no gallery-based fallback:

- `OpenAppAsync` checks the lock state, launches the package
  (`com.zhiliaoapp.musically`), pauses the Home feed if it is autoplaying (see below), and recovers
  to the `Home` screen — see "Recovery from a dirty phone".
- `OpenCreatorAsync` sends `AndroidIntent.ShareVideo(ShareTargetComponent, video.ContentUri)` and
  waits for the `Editor` screen; it returns a `SelectorNotFound` error up front (rather than sending a
  broken intent) if the transfer did not produce a content URI, telling the caller to fall back to
  TikTok's own gallery (X2).
- `SelectVideoAsync` does no picking: the intent already selected the clip, so this step only waits
  for `Editor` to reconfirm it.

## The flow, screen by screen

| Step (method) | Screens visited | What happens |
|---|---|---|
| `OpenAppAsync` | (any) -&gt; `Home` | Lock check, launch, tap-to-pause the feed if it autoplays (T1: `uiautomator dump` fails with "could not get idle state" until the feed is tapped once), wait for `Home`; up to 2 Back presses if some other screen is showing (T10: "leaving a session is Back from the post page, Back from the editor, at most twice"); last resort under `DiscardExistingDraftOnEntry`, force-stop and relaunch. |
| `OpenCreatorAsync` | -&gt; `Editor` | Share intent, wait for `Editor`. |
| `SelectVideoAsync` | `Editor` | Re-confirms `Editor` (read-only). |
| `SelectMusicAsync` | `Editor` -&gt; `SoundSheet` -&gt; (tabs) -&gt; [`SoundSearch` -&gt; `SoundSearchResults`] -&gt; `EditorWithSound` | Taps the sound button, waits for `SoundSheet`, then tries the sheet's own **Favorites -&gt; Recent -&gt; For You** tabs in that order; on a match, deselects a wrongly pre-selected row if one exists (T6), selects the target row, closes the sheet with Back, waits for `EditorWithSound`, reads the sound button's title back. When none of the three tabs match **and an `IScreenTextRecognizer` is available**, falls back to the sheet's own Search: taps Search, types the query, submits it, then OCRs each visible result row and matches it — see "Music matching" below. No match anywhere returns `NotFound` with every candidate label seen (tabs and, when it ran, search), leaving the sheet/search screen open. |
| `VerifyMusicSelectedAsync` | `Editor`/`EditorWithSound` | Reads the sound button's title: "Add sound" -&gt; `Mismatch`; unreadable (sheet still open) -&gt; `Unverifiable`; a title matching the track (or its `DisplayName`) -&gt; `Verified`. |
| `ConfigureAudioMixAsync` | `EditorWithSound` -&gt; `SoundSheet` -&gt; `VolumeSheet` -&gt; `SoundSheet` -&gt; `EditorWithSound` | Reopens the sound sheet (tapping the sound button, since TikTok exposes no volume control anywhere outside it), taps "Volume", delegates both sliders to `TikTokAudioMixer` (below), taps Done, presses Back. |
| `VerifyAudioMixAsync` | same | Reopens the volume sheet read-only (no taps on the sliders), scans both thumb positions from a screenshot, closes it the same way. |
| `EnterMetadataAsync` | `EditorWithSound` -&gt; `PostPage` | Taps "Next" (never "Your Story"), waits for `PostPage`, types the caption (the Prepare page's Description box), ends a trailing hashtag/mention with one space (the suggestion list it opens covers the post page and a tap would pick a suggestion, T14), hides the keyboard, reads the visibility row back read-only for logging only (visibility is left at TikTok's own default, below), reads the caption back. |
| `NavigateToReviewAsync` | `PostPage` | Confirms the screen, a non-empty caption, and `post.postButton`'s read-only visibility. |
| `SaveDraftAsync` | `PostPage` -&gt; (left the post page) | See "Saving a draft" below. |
| `DetectCurrentScreenAsync` | (any) | Runs `ScreenDetector` against a fresh dump. |

### Pausing the autoplaying feed (survey T1)

`OpenAppAsync` reuses the same `UiDriver.PausePreviewIfPresentAsync` helper YouTube's trim screen and
Instagram's timeline use, pointed at the "Create" tab selector for both the preview and the
"already-paused" indicator (`PauseFeedIfPlayingAsync`): if a dump already succeeds and the bottom tab
bar resolves, nothing is tapped (the tab bar exists whether or not the video is playing, so tapping an
already-idle feed would only pause/resume it for no reason); only a genuine `UiNotIdle` failure taps a
derived fallback point to pause the video before retrying.

## Music matching: the sheet's tabs first, then an OCR search fallback

TikTok's search results are **not in the accessibility tree at all** (survey T5 — the results are
rendered by TikTok's Lynx engine; a re-dump after results visibly loaded still found none of the 144
nodes corresponding to a visible row). `SelectMusicAsync` therefore first tries whatever the
**Favorites, Recent, and For You** tabs already show, in that order (a track the user favourited in
TikTok wins over an incidental algorithmic recommendation elsewhere). `TikTokSoundSheetRow.ScanAll`
finds every `vertical_item_music_new_rl` row across the whole dump (the sheet's `ViewPager` exposes no
separate stable container per tab) and parses each one's `title`/`tv_author` text via
`TikTokSoundRow.Parse` (`"<artist> · <n> posts"`, stripping the U+200E left-to-right mark before the
post count); a row with no `tv_author` at all (an "original sound" credited only to its creator, e.g.
`"example_user - original sound"`) has no artist to match against and is skipped. `TikTokMusicMatcher`
reuses the same normalize-and-score approach as `YouTubeMusicMatcher`/`InstagramMusicMatcher` (its own
implementation, not a shared library type yet).

### OCR search fallback

When none of the three tabs match **and the DI container has an `IScreenTextRecognizer` registered**
(today: `AtomikSocialFlow.Infrastructure`'s Windows offline-OCR reader, see below — an *optional*
constructor dependency of `TikTokAndroidAutomation`, so on any build without it this whole fallback is
skipped and behaviour is exactly what it was before this feature existed), `SelectMusicAsync` reaches
for TikTok's own search instead of giving up:

1. Taps the sheet's Search icon (`sound.searchButton`, content-desc "Search"), waits for `SoundSearch`
   (`ChooseMusicActivity`), types the query into `soundSearch.editText` (`TypeIntoAsync`), presses
   Enter, and waits for `SoundSearchResults`.
2. On each page, dumps the hierarchy and captures a raw screenshot, then scans for visible result rows
   (`TikTokSoundSearchRowScanner`, `PageObjects/`): the results `RecyclerView`'s direct children are
   `FrameLayout`s; the first one is always the "Videos with related sounds" horizontal carousel
   (excluded — it is the only one containing a nested `RecyclerView`); a row whose bottom edge dips
   below the sticky "Current sound" bar's top edge (found from `soundSearch.currentSoundName`'s
   clickable ancestor) is excluded too, since it sits behind that overlay and is not actually visible.
   A visible row's own two children of interest — a narrower cover box near the row's left edge and a
   narrower checkmark box near its right edge — are told apart purely by position (no resource ids: the
   rows are Lynx-rendered and carry none), giving a text column (`cover.right + 8` to `check.left - 8`)
   and any small `ImageView`s inside that column to mask (a note glyph TikTok draws before a
   currently-playing row's title, which otherwise OCRs as a stray character — validated on a real
   capture, see below).
3. Each row's text column is handed to `IScreenTextRecognizer.RecognizeAsync` with those masks; the
   returned lines are parsed by `TikTokSoundSearchResultRow.Parse` into a `MusicCandidate`: the last
   line matching `"mm:ss • N posts"` is dropped, the line before it is the artist, and every line
   before *that* is joined back into one title (a long title wraps across more than one OCR line) with
   a trailing `"..."`/`"…"` stripped.
4. The full set of a page's candidates is matched with `TikTokMusicMatcher`, same as a tab's rows.
   A match taps the row's checkmark **by raw coordinate** (`UiDriver.TapPointAsync` — the checkmark is
   `clickable="false"` at every level of the tree, T5) and waits for the sheet to reappear before
   reusing the same close-and-verify tail a tab match uses (Back, wait `EditorWithSound`, read the
   sound button's title). No match swipes the results list up about three rows and retries, for up to
   three pages total, before giving up with the same `NotFound` outcome the tabs-only path returns
   (candidates from every tab and every OCR page combined).

**Validated on a real screenshot** (Pixel 11, TikTok 46.9.3, search "Atomik Circus Godzilla"): row 0's
text column (crop x 213..873 of a 1080-wide capture) reads `Godzilla` / `Atomik Circus` /
`01:00 • 1 post` once the note-icon `ImageView` at roughly `[236,1135]-[278,1177]` is masked to the
column's own background colour; left unmasked, the icon OCRs as a stray extra line ahead of the title.
**Result order is not stable between identical searches** — a second search for the same query moved a
different track to row 1 — so matching is always by title *and* artist together, never by row position,
and a title-only match on the artist's own name is never accepted (the same rule `TikTokMusicMatcher`
already applies to the sheet's tabs).

### The OCR abstraction itself

`IScreenTextRecognizer` (`AtomikSocialFlow.Infrastructure.Adb.Abstractions` — see the type's own doc
comment for why it lives there rather than in `Application`: its signature is built from
`RawScreenshot`/`UiBounds`, which live in this project, and `Application` has no reference to
`Infrastructure.Adb` to see those types) recognizes text lines inside a region of a
`RawScreenshot`, with mask rectangles filled with the region's own background colour (sampled from the
region's top-left corner) before recognition. `WindowsOcrScreenTextRecognizer`
(`AtomikSocialFlow.Infrastructure`) is the only implementation today: it crops the region, converts it
to a premultiplied Bgra8 `SoftwareBitmap`, and hands it to `Windows.Media.Ocr.OcrEngine` (the user
profile's installed languages — `en-US` on the machine this was validated on). It is registered by
`AddInfrastructure` (`TryAddSingleton<IScreenTextRecognizer, WindowsOcrScreenTextRecognizer>`) and,
because `TikTokAndroidAutomation` takes it as an *optional* constructor parameter, is picked up
automatically wherever `AddInfrastructure` and `AddTikTokAndroid` share a container (the shipped WinUI
app) without either project needing to reference the other.

**Limits**: OCR accuracy depends on the engine's installed language (no OCR engine at all — a machine
with no language pack that supports it — makes `RecognizeAsync` return
`ScreenTextRecognitionErrorCodes.EngineUnavailable`, and the fallback behaves as if no recognizer were
registered for that call: `TikTokSoundSearchResultRow.Parse` simply gets no lines for that row and
skips it); a low-contrast or heavily stylised cover thumbnail bleeding into the text column, or a title
truncated somewhere OCR misreads instead of cleanly cutting a word, can still produce a wrong or missing
candidate — `TikTokMusicMatcher`'s confidence threshold and the `Ambiguous`/`NotFound` outcomes are the
same safety net here as everywhere else. English locale is still effectively required (T-Q5, unchanged
by this feature) since matching is against Latin-alphabet catalog text either way.

**The sheet can already show a different sound selected on entry** (survey T6 — "Drive" was already
the current sound before any row was tapped in the recorded session). `SelectMatchedRowAsync` never
assumes "nothing selected": it reads each row's selected-state icons (`Cut`/`Add to Favorites` next to
the row) first, deselects a wrongly-selected row if the target is not already it, then selects the
target only if it is not already selected — since tapping a row toggles it, tapping an
already-selected target would deselect it by mistake.

### TikTok 47.1.3 (docs/plan/11-music-failure-continues.md)

TikTok auto-updated 46.9.3 → 47.1.3 on the user's Pixel 11 on 2026-09-25, breaking the music step in
the field: `SelectMusicAsync` failed with "Selector 'sound.searchButton' did not resolve against the
current screen." A follow-up orchestrator survey (fixtures in `tests/Fixtures/tiktok/47.1.3/`:
`SoundSheet`, `SoundSheetSelected`, `SoundSearch`, `SoundSearchResults`, `VolumeSheet`,
`EditorWithSound`) found:

- **T15** The sound sheet's Search icon (46.9.3: resource id `c5a`, content-desc "Search") kept the
  same bounds and the same clickability in 47.1.3 but lost its content description entirely (new id
  `c5k`, no text, no content-desc) — the same short-lived, TikTok-generated id/description churn T-Q5
  already warned about, just on a control this project had not needed a fallback for before.
  `SoundSheetScreen.TapSearchAsync` now tries `contentDesc=Search` first and, only if that fails,
  falls back to an id-free heuristic: the clickable `ImageView` whose vertical centre sits inside the
  tab row's band (derived from whichever `sound.tab*` selectors resolve, never from the id) and to the
  right of the rightmost tab. On the 47.1.3 fixture this resolves to the same icon at bounds
  `[985,1142][1048,1205]`, tapped at its centre `(1016,1173)`; on 46.9.3 the first strategy still
  succeeds, so the fallback is provably never exercised there. A dump with no `sound.tab*` selector
  resolved at all falls straight through to the original `sound.searchButton` resolution error, exactly
  as before this fallback existed.
- **T16** The sound-search screen's query `EditText` changed resource id `ht8` → `hvc` (46.9.3 →
  47.1.3); `soundSearch.editText`/`editTextEmpty`/`editTextTyped` are now id-free
  (`className=android.widget.EditText`, still scoped to `ChooseMusicActivity` by `activityRegex`,
  matched by the same text/`textRegex` clauses as before) since the screen has exactly one `EditText`
  either way.
- **T17** The sound sheet's own "selected" indicator (T6's `Cut`/`Add to Favorites` icons) suffered the
  same regression as T15's Search icon: same two clickable `ImageView`s, same position (row-relative,
  right of the title/author text), but **no content description at all** in 47.1.3 — an unselected row
  still carries neither icon (validated against every recorded row in both versions). Because the
  content-desc check alone would silently stop detecting an auto-selected row (M3, "Drive" is
  auto-applied by TikTok just from opening the sheet on both versions surveyed so far), row selection
  is now detected by content-desc **or** a structural fallback: two or more clickable, undescribed
  `ImageView`s under the row (`TikTokSoundSheetRow`'s own detection, exercised by
  `TikTokAndroidAutomationTests`).
- Unchanged in 47.1.3 (confirmed against the new fixtures): `tv_top_text`, `tv_quick_publish` ("Your
  Story"), the editor's "Share" content-desc, `vertical_item_music_new_rl`, `volume_click_view`,
  `tv_music_select_name`, `tv_search_action`, `volume_layout`, "Original"/"Sound"/"Done", the two
  `SeekBar`s, and the search-results row geometry (§"OCR search fallback" above) — the first fully
  visible row's text column and "use this sound" checkmark land at the exact same coordinates recorded
  on 46.9.3. TikTok's post page, "Who can view this post" sheet, camera and gallery screens were not
  re-surveyed on 47.1.3 (M1–M4 in docs/plan/11 only cover the music path); their selectors are either
  already id-free (text/content-desc-based) or, for `post.captionField`'s `className=EditText`
  strategy, use the same id-free shape T16 adopted, so the risk of a similar break there is judged low
  but is **not** hardware-confirmed for 47.1.3.
- A pattern worth naming for future surveys: TikTok's **short (3–4 character) resource ids reshuffle
  every release** (`c5a`/`c5k`, `ht8`/`hvc`, and the row's own action-icon ids), but its **longer,
  descriptive ids stay stable** (`vertical_item_music_new_rl`, `volume_click_view`, `volume_layout`,
  `tv_top_text`, `tv_search_action`, `tv_music_select_name`, `video_record_new_scene_root`,
  `upload_hot_area`) — every selector in the catalog keyed on one of those longer ids resolved
  unchanged on 47.1.3. The catalog still never keys a selector on a short id alone (T-Q5); this project
  additionally now has two id-free, position/structure-based fallbacks (T15, T17) for the one place
  where content-desc and a stable id were not enough.

## Leaving the music picker without a sound (docs/plan/11-music-failure-continues.md)

When the engine's music step fails (any automation error, selector miss, or timeout — never on a lock,
a lost device or a user cancel), it calls `LeaveMusicPickerAsync` instead of failing the whole run: it
brings TikTok back to the plain `Editor` screen (or reports that a sound is still attached) so the
caption step can proceed without music, matching `IMobilePlatformAutomation.LeaveMusicPickerAsync`'s
contract (`MusicPickerExit`: `BackInEditor` | `BackInEditorWithSound(SoundLabel)` | `Unsupported`, the
last never returned by this platform).

`TikTokAndroidAutomation.LeaveMusicPickerAsync` runs a bounded detect-then-act loop (at most 6 actions)
that re-detects the current screen before every action and never presses Back while `Editor` or
`EditorWithSound` is showing (that would leave the creation flow entirely, T10):

- `Editor` ("Add sound" showing) → `BackInEditor`, no action taken.
- `SoundSheet` → if a row already shows selected (T6/T17's `TikTokSoundSheetRow.IsSelected`, covering
  both a description-carrying and a description-free selected row) **and this sheet visit has not
  already tried a deselect tap**, tap it once (tapping toggles); otherwise press Back. At most one
  deselect tap per sheet visit (unverified on 47.1.3: the tap may only toggle the sheet's preview, not
  the real selection) — a *consecutive* SoundSheet detection that still reads the row selected right
  after a deselect tap presses Back instead of tapping again, which would just toggle the row back on
  and loop until the action bound failed the run. The "one tap per visit" tracking resets on any other
  screen, so a fresh visit (e.g. after `EditorWithSound`'s "reopen once" below) always gets its own
  single attempt.
- `SoundSearch`/`SoundSearchResults` → Back (the first Back on either screen may only dismiss the
  keyboard rather than navigate away; the screen is re-detected before the next action either way).
- `VolumeSheet` → tap "Done".
- `EditorWithSound` → reopen the sound sheet via the sound button once; if `EditorWithSound` is
  detected again afterwards (the sound is still attached — including when the sheet's own deselect tap
  never stuck, above), report `BackInEditorWithSound` with the sound button's current title (read back,
  never invented) instead of retrying indefinitely.
- Anything else (a screen this method does not recognise, or the 6-action bound exceeded) → a failure
  (`Music.ExitFailed`) without pressing anything further, so the engine's own failure handling takes
  over exactly as it did before this feature existed.

Fixture-tested (`TikTokAndroidAutomationTests`, real 47.1.3 `SoundSheet`/`SoundSearchResults`/
`VolumeSheet` fixtures plus 46.9.3's `Editor`/`EditorWithSound`): an auto-selected "Drive" row
deselected then closed; `SoundSearchResults` backing out through an unselected `SoundSheet`; an
already-open `Editor` returning immediately with no key press at all; a sound still attached after one
reopen reporting `BackInEditorWithSound("Drive")`; an unrecognised screen failing without any Back; a
`VolumeSheet` → `SoundSheet` → `Editor` path proving Back is never sent while `Editor` is showing; and
a deselect tap that never sticks (the sheet keeps reading "Drive" selected) pressing Back instead of
re-tapping, reopening once, and reporting `BackInEditorWithSound("Drive")` within the action bound with
exactly two row taps (one per visit). **Not yet run against real hardware** — see "Hardware status"
below.

## Audio mix: set-only, verified by a screenshot pixel scan

TikTok's volume sheet (`VolumeSheet`, survey T7) has two plain `android.widget.SeekBar`s labelled
"Original" and "Sound" with **no value text and no progress attribute anywhere in the accessibility
tree** — unlike YouTube's and Instagram's sliders, there is nothing to read back from the dump.
`TikTokAudioMixer.ApplyAsync` sets each slider by tapping its **drawn track**'s horizontal fraction,
then reads the result back with `TikTokSliderPixelScanner.TryScanFraction`: it scans the slider
bounds' vertical centre line in a raw screenshot (`UiDriver.CaptureRawScreenshotAsync`), classifying
each pixel as TikTok's red fill (~(254,44,85)) or the light-grey empty track (~(242,242,242) with a
low RGB spread) — **never** the white thumb, which is visually identical to the white background and
so is only ever inferred as the gap between the last filled pixel and the first empty pixel after it
— and reports that gap's centre as a fraction of the drawn track. A scan within ±3% of the requested
value reports `AudioMixOutcome.Applied`; anything else (including a failed screenshot capture, which
degrades to an ambiguous read rather than a hard failure) reports `Unverified` with whatever was
observed. `VerifyAudioMixAsync` reuses the same scanner read-only (no taps) to re-check both sliders
when the workflow resumes from a pause. A short settle delay (`UiDriver.Clock`, so tests stay instant)
is awaited before every read-back screenshot, so a capture right after a tap does not catch the
thumb's slide animation mid-flight.

**The tap itself targets the drawn track, not the raw `SeekBar` bounds** (a field bug found on a Pixel
11 Pro, 1080x2410 @ 420 dpi, TikTok 46.9.3 — docs/plan/10): Android's `AbsSeekBar` insets its drawn
track from the view's own bounds by the widget's padding (measured 42 px left / 43 px right against a
147 px tall bounds here), so a tap computed from the raw bounds' fraction both misses the target — a
0.3 bounds-fraction tap landed at only ~28% of the drawn track — and, at fraction 1.0, lands exactly
on the bounds' own right edge, one column past the screen for a full-width `SeekBar`, where the
device silently drops it (this is why a run could set "Original" to 100% and see it read back
unaffected while "Sound" landed short). `TikTokAudioMixer` now scans a fresh screenshot for the drawn
track's real left/right extents (`TikTokSliderPixelScanner.TryScanTrackExtents`) before every tap,
and taps `trackLeft + fraction * (trackRight - trackLeft)`, clamped to the track and to one column
inside the screen's own width; if the screenshot capture or the scan itself fails, it falls back to a
documented per-device heuristic (`TikTokSliderPixelScanner.AssumedInsetFractionOfHeight`, the same
42/147 inset measured on the Pixel 11) rather than aborting the mix, still clamped inside the screen.

This is the "(a) `Unverified` first" option from `docs/plan/09-tiktok-instagram.md` §3.1 decision 3 —
option (b), upgrading a successful scan to a confirmed `Applied` more reliably, is exactly what
shipped; a slider the scanner cannot classify at all is the remaining `Unverified` case the plan
anticipated.

## Metadata and visibility

TikTok has one description field, not a title/description split (`SupportsDescription = false`,
`SupportsTitle` carries the whole caption, `TitleMaxLength = 4000`). `EnterMetadataAsync` types it
into `post.captionField`, hides the keyboard, reads the visibility row back read-only for logging
(below), then reads the caption back; a mismatch or typing failure returns
`MetadataOutcome.PartiallyEntered(["title"])`.

**Visibility (FR-14) is deliberately *not* enforced for TikTok, unlike YouTube and Instagram** (user
decision, 2026-09-28: "for tiktok, skip the 'only you can view this post' for 'who can view this post',
keep the default to everyone" — YouTube's Private and Instagram's Close Friends are unaffected).
`TikTokCapabilities.Value` sets `RestrictsVisibility: false`. `EnterMetadataAsync` never taps
`post.visibilityRow` (survey T9/T12's "&lt;audience&gt; can view this post" row) and never opens the
machine-readable `WhoCanViewSheet` ("Who can view this post", rows Everyone / Friends… / Only you) —
the post keeps whatever audience TikTok already defaults new posts to. The row is still read back once,
read-only (`PostPageScreen.ReadVisibilityDescriptionAsync`, a single selector resolution, no tap, no
wait), purely so the run can log/report it; the ` can view this post` suffix is stripped for a short
label (e.g. `"Everyone can view this post"` → `"Everyone"`). A miss (the row does not resolve) is not a
failure — `MetadataOutcome.Entered`'s `VerifiedVisibility` is simply `null`, which no longer changes
anything downstream now that `RestrictsVisibility` is false. `MetadataEntryStep`
(`docs/architecture.md` §8) is what pauses a run on a `null` `VerifiedVisibility`, but only on a
platform whose capabilities still set `RestrictsVisibility` (YouTube, Instagram) — TikTok no longer
qualifies. The `whoCanView.*` selectors and the `WhoCanViewSheet` screen definition stay in the catalog
unused (TikTok's UI still has the sheet; nothing in this automation opens it any more), and
`WhoCanViewSheetScreen`/`PostPageScreen.TapVisibilityRowAsync` stay in the codebase unused for the same
reason — a future reversal of this decision should not need to re-derive them from scratch.

## Saving a draft (FR-13)

The post page's `post.draftsButton` (text "Drafts", 20 px from `Post`) is tapped only by
`SaveDraftAsync`, and only after `DetectCurrentScreenAsync` has reconfirmed `PostPage` at >= 0.8
confidence. No fixture recorded what TikTok shows right after tapping "Drafts" (`docs/plan/09` §5.2
expects Profile with a "Drafts" tile, but that screen was never captured), so success is detected
generically: `SaveDraftAsync` polls up to 15 s for any screen other than `PostPage`/`PostPageTyped` to
be detected, and reports `Saved` with that screen's name, or `Unverified` if the post page is still
showing after the timeout. TikTok's own "Save draft" option inside the editor's invisible close popup
menu (T10) is never used — `Drafts` on the post page is the only draft path this automation takes.

## Recovery from a dirty phone

TikTok's recovery is entirely Back-press-based, matching survey finding T10 ("leaving a session is
Back from the post page, Back from the editor, twice at most, then expect Home"):

- `OpenAppAsync` waits for `Home` after launch; if it is not reached, it presses Back up to
  **2 times** (`MaxHomeRecoveryBackPresses`), re-checking after each press with a short 5 s timeout.
- If Home is still not reached, the behaviour depends on `TikTokAutomationOptions.DiscardExistingDraftOnEntry`
  (mirroring YouTube's same-named option): by default the run stops with
  `AutomationErrorCodes.DraftPromptShown` and guidance to close whatever TikTok is showing by hand;
  with the option on, the automation force-stops and relaunches TikTok cold (the same last-resort
  YouTube uses), then re-runs the pause-and-wait-for-Home sequence once more.
- Unlike YouTube's `DiscardEditsPrompt`/`CameraCloseSheet` (which the catalog recognises as *named*
  screens with their own "discard" selector), TikTok's close menu is invisible to the accessibility
  tree (T10) — so there is no selector to tap; Back and, failing that, a cold relaunch are the only
  two recovery tools available.

## Known limitations

- **Search-based music selection depends on an OCR engine being registered.** TikTok's search results
  still render outside the accessibility tree entirely (T5); without an `IScreenTextRecognizer` (any
  non-Windows build, or a Windows machine with no OCR-capable language installed), only tracks already
  surfaced by the Favorites/Recent/For You tabs can be matched automatically (T-Q1), and favouriting
  catalog tracks in TikTok once (per `docs/plan/09` §0) remains the practical workaround. With the
  recognizer registered (the shipped WinUI app), search is attempted too — "Music matching" above.
- **The volume read-back is a screenshot heuristic, not a guaranteed value.** `TikTokSliderPixelScanner`
  can fail to classify a thumb against an unusual background (e.g. an unrecognized dark theme) or a
  slider mid-drag; those cases report `Unverified` rather than a wrong number, but they also never
  report `Applied` even when the tap landed correctly. The tap-geometry fallback heuristic
  (`TikTokSliderPixelScanner.AssumedInsetFractionOfHeight`, used only when a pre-tap screenshot scan
  fails) is calibrated from one device (the Pixel 11 Pro, 420 dpi) and has not been confirmed across
  other densities.
- **Non-ASCII captions go through the clipboard-paste helper, not `input text`**, the same
  `AdbClient.SendTextAsync` routing as the other two platforms — see `docs/youtube-automation.md`
  ("Non-ASCII text and other manual-action triggers") for how it works.
- **Back-from-the-editor "discards silently" is not yet hardware-confirmed** (T-Q3): the survey
  observed it once, but no hardware run has repeated the observation.
- **Description limit (4,000 characters, T-Q4) and video limits (mp4/mov/webm, <= 600 s, 9:16, <= 4 GB)
  are asserted from TikTok's published rules, not hardware-verified** by exercising the boundary on a
  real device.
- **English locale is effectively required.** TikTok's obfuscated 3-4 character resource ids
  (`e1_`, `pz8`, `h7u`, `bs3`, ...) are never used as selectors — the catalog leans on content-descs
  and exact English text, so a non-English device would break most of the catalog's screen detection
  and taps (T-Q5); the OCR search fallback is Latin-alphabet-only for the same reason (matching is
  against the catalog's own English-alphabet text either way).
- **OCR row scanning and the resulting matches are a version-specific heuristic, not a promise.**
  `TikTokSoundSearchRowScanner` tells a result row's cover/checkmark boxes apart by position only (no
  resource ids exist to key on, T5); a future TikTok layout could shift those margins enough to change
  what gets read as the text column, or to mask the wrong icon. `TikTokMusicMatcher`'s confidence
  threshold and `Ambiguous`/`NotFound` outcomes are the safety net, same as everywhere else in this
  automation — a wrong scan should surface as "no confident match", not a silently wrong selection.
- **The two id-free fallbacks added for TikTok 47.1.3 (T15's Search-icon tab-row heuristic, T17's
  selected-row icon count) are position/structure heuristics, not promises either.** Both were derived
  from — and proven against — the real 47.1.3 fixtures, but a future release that moves the Search icon
  outside the tab row's vertical band, or that gives an unselected row two clickable undescribed icons
  of its own, would need the heuristic revisited. Both fall back to the pre-existing failure mode
  (`sound.searchButton`'s original resolution error; treating a row as unselected) rather than tapping
  something unintended, matching this automation's general rule that a wrong read must surface as "not
  found"/"no action", never a silently wrong tap.

## Selector catalog and override directory

`Selectors/tiktok.selectors.json` (embedded resource) is the same shape as YouTube's/Instagram's: a
`selectors` map of logical name -&gt; ordered strategies, and a `screens` map of screen name -&gt;
`activityRegex`/`requiredSelectors`/`forbiddenSelectors`/`anySelectors`/`correspondingState`. Ids of
three or four characters are deliberately never used as a selector's only strategy — descriptions and
exact text come first, matching the risk that TikTok's obfuscated ids change every release (confirmed
again by 47.1.3, T15/T16 above: `sound.searchButton`'s icon and the sound-search `EditText` both got a
new short id between releases). `sound.searchButton` (content-desc "Search", the sheet's own Search
icon) is tapped only by the OCR search fallback above; on a 47.1.3 phone its content-desc resolution
fails (T15), so `SoundSheetScreen.TapSearchAsync` — not the catalog — carries an additional id-free,
position-based fallback for it, logged at Debug when used. `soundSearch.editText`/`editTextEmpty`/
`editTextTyped` (T16) resolve by `className=android.widget.EditText` rather than a resource id, for the
same reason. The search *results* rows `sound.searchButton` leads to have no resource ids or text at
all to put in the catalog, so `TikTokSoundSearchRowScanner` (`PageObjects/`) reads their bounds
structurally instead of through a selector.
`TikTokSelectorCatalogLoader` loads it, honouring an optional override: a `tiktok.selectors.json` file
dropped into `AddTikTokAndroid`'s `SelectorOverrideDirectory` option (wired to
`AppDataPaths.SelectorsDirectory` in `CompositionRoot`) replaces the embedded catalog entirely, logged
at Information level — the same iteration aid described in `docs/updating-selectors.md`.

`AddTikTokAndroid` registers `IUiDriverFactory` and `IPlatformAutomationRegistry` with
`TryAddSingleton` so calling it alongside `AddYouTubeAndroid`/`AddInstagramAndroid` on the same
`IServiceCollection` shares one factory and one registry across all three platforms, each still
resolving selectors against its own catalog (`IUiDriverFactory.Create(serial, catalog)` takes the
catalog per call — `docs/architecture.md` §6).

## Fixtures

Recorded under `tests/Fixtures/tiktok/46.9.3/<Screen>/` (`hierarchy.xml` + `activity.txt`; no
screenshot). The `PostPage*` fixtures had the location suggestions (the survey account's own city)
replaced with `[location]` before committing. Screens: `Home`, `Camera`, `GalleryPicker`, `Editor`,
`EditorWithSound`, `SoundSheet`, `SoundSheetSelected`, `VolumeSheet`, `SoundSearch`,
`SoundSearchResults`, `SoundSearchResultsRows`, `PostPage`, `PostPageTyped`, `WhoCanViewSheet`,
`PostPageOnlyYou`. `ScreenDetectionFixtureTests` runs every one through `ScreenDetector.DetectAll` and
asserts the mapped screen scores >= 0.8 and every other screen < 0.5, the same contract as the other two
platforms' fixture tests; `SoundSearchResultsRows` is a second recording of `SoundSearchResults` (query
"Atomik Circus Godzilla" rather than "Atomik Circus Drive") kept specifically for its rows' geometry —
including the note-glyph icon edge case the OCR mask has to handle — used by the OCR search-fallback
tests in `TikTokAndroidAutomationTests` rather than by screen detection alone. The Windows-only OCR
reader itself is proven against a real capture too: `tests/AtomikSocialFlow.Infrastructure.Tests/Assets/
tiktok-sound-search-row0.png`, a 1080x215 crop of that same screenshot's row 0, asserted by
`WindowsOcrScreenTextRecognizerTests` to read "Godzilla" / "Atomik Circus" once the note icon is masked.

`VolumeSheet/pixel-scan.txt` (docs/plan/10, a plain text file alongside that screen's `hierarchy.xml` —
not itself a fixture folder, so `ScreenDetectionFixtureTests` does not enumerate it) is the one fixture
with real screenshot data: the exact (non-quantized) RGB run-length encoding of both `SeekBar`s'
vertical centre lines from a real Pixel 11 Pro capture, used by `TikTokSliderPixelScannerTests` to
assert the fixed scanner reads that capture back as Original ≈50% / Sound ≈29%.

Recorded under `tests/Fixtures/tiktok/47.1.3/<Screen>/` (`hierarchy.xml` + `activity.txt`; no
screenshot — nothing in the test suite reads one) are the six screens the docs/plan/11 survey captured
on the real device that failed in the field: `SoundSheet` (the exact failing screen — "Drive"
auto-selected, T15/T17), `SoundSheetSelected` (after choosing "Space Conquest" from search),
`SoundSearch`, `SoundSearchResults` (query "Atomik Circus Space Conquest"), `VolumeSheet`, and
`EditorWithSound` ("Space Conquest"). `ScreenDetectionFixtureTests`' fixture-folder discovery picks
these up automatically alongside the 46.9.3 set (same mapping rules — `SoundSheetSelected` maps to the
`SoundSheet` screen). `TikTokAndroidAutomationTests` exercises the 47.1.3 fixtures directly for the
`SelectMusicAsync` id-free fallbacks (T15/T16) and for `LeaveMusicPickerAsync`; a handful of its
`LeaveMusicPickerAsync` scenarios still borrow the 46.9.3 `Editor` fixture for the plain "Add sound"
state, since that screen was not part of this survey and T-Q5's obfuscated-id risk aside, nothing in
docs/plan/11's findings suggests it changed.

## Hardware status

**Unit- and fixture-tested only.** The visibility survey addendum in `docs/hardware-test-log.md`
(2026-09-22 evening) recorded the "Who can view this post" sheet and confirmed its rows/behaviour by
hand on the Pixel 8 — that survey predates the 2026-09-28 decision to stop opening the sheet at all,
which is why `WhoCanViewSheet`/`PostPageOnlyYou` still exist as real fixtures even though nothing in
this automation opens that sheet any more. That survey was a manual step, not a run of the automated
`TikTokAndroidAutomation`/hardware test suite, and no end-to-end hardware run has been recorded for
this platform yet — the guarded hardware run still owes a confirmation that a real TikTok post entered
through this automation keeps its default "Everyone" audience (no sheet opened, no tap on the
visibility row) and that the read-back logs whatever TikTok's own default actually is on that account.
Every screen-detection, step,
matcher, mixer, forbidden-selector, and DI test in `tests/AtomikSocialFlow.Platforms.Android.TikTok.Tests`
runs against the recorded fixtures above and `FakeAdbClient`. The checklist in
`docs/adding-a-platform.md` §8 (adapted for TikTok) and the open questions T-Q1 through T-Q5 above are
what a hardware run against the real app still needs to answer before this platform can be called
hardware-verified, the way YouTube's is.

**The 47.1.3 id-free fallbacks (T15/T16/T17) and `LeaveMusicPickerAsync` are unit- and
fixture-tested only against the real 47.1.3 captures — neither has run against the live 47.1.3 app
yet.** The hardware check the orchestrator's guarded run still needs to answer: with a query that
misses every sheet tab (forcing the OCR search fallback), does `SoundSheetScreen.TapSearchAsync`'s
id-free tap actually open `ChooseMusicActivity` on the device (not just against the fixture); and,
with the music step deliberately made to fail (e.g. an unmatchable track), does
`LeaveMusicPickerAsync` really land back on the plain editor (or correctly report a still-attached
sound) without ever tapping Post, "Your Story", Share, or "Send to friends" along the way.

**The OCR search fallback specifically is unit- and fixture-tested only, plus one real-OCR test
(`WindowsOcrScreenTextRecognizerTests`) against a committed screenshot crop — it has not yet run
end-to-end against the live app.** The hardware check: pick (or add to the catalog) a track that is
**not** in the phone's Favorites, Recent, or For You tabs of TikTok's sound sheet, run a "Prepare
Short" for TikTok against it on the published WinUI app (which wires `AddInfrastructure` and
`AddTikTokAndroid` into the same container, so `IScreenTextRecognizer` is registered), and confirm:
the tabs are tried and skipped, TikTok's Search opens and the query is typed and submitted, the
matched row's checkmark is tapped (not the row itself, not "Your Story", not "Post"), the sheet closes
back to the editor with the track showing in `tv_top_text`, and the run proceeds normally from there.
A track deliberately absent from the catalog (or misspelled) should end in the existing `NotFound`
manual action, listing candidates OCR'd from the search results.
