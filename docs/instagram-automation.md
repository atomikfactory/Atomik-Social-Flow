# Instagram Reels Android automation

This describes what `AtomikSocialFlow.Platforms.Android.Instagram` (the concrete
`IMobilePlatformAutomation` for Instagram) actually does, for anyone extending the flow, debugging a
failure, or comparing it against `docs/youtube-automation.md`'s sibling. It shares
`AtomikSocialFlow.Platforms.Android` (the platform-neutral `UiDriver`, selector engine, and screen
detector) with YouTube and TikTok. The recorded source of truth for screens/selectors is
`docs/plan/09-tiktok-instagram.md` §2 (the Phase 14 UI survey, Instagram 447.0.0.55.81); this
document explains how the code turns that survey into behaviour.

## Publish safety (read this first)

**The automation never taps the share/"Next" control or the leave-editor sheet's own "Save draft"
row.** This is enforced the same three ways as YouTube (`docs/architecture.md` §7):

1. `share.shareButton` (`share_button`) is `"forbidden": true` in `Selectors/instagram.selectors.json`,
   as is `saveDraftSheet.saveDraftRow` (the "Save draft" row of the *leave-editor* action sheet, a
   different control from the review screen's own draft button — see "Saving a draft" below) and
   `share.nuxManageSettingsLink` ("Manage settings" on the one-time download-privacy hint, so the
   automation can only ever dismiss that sheet with "Continue"). `UiDriver.TapAsync`/`TypeIntoAsync`
   check the `Forbidden` flag and throw `ForbiddenActionException` **before making any ADB call** if
   a caller ever asks to act on one; `ForbiddenSelectorTests` proves this for `share.shareButton` and
   `saveDraftSheet.saveDraftRow` specifically. `NavigateToReviewAsync` only ever *resolves* (reads)
   the share button to confirm it is visible — never taps it.
2. A reflection test (`PublishSafetyReflectionTests`, mirroring YouTube's) scans every public
   type/member declared in `Platforms.Android` and `Platforms.Android.Instagram` against
   `/publish|post|submit|upload(?!Details|Activity|Intent)/i` and fails the build if anything new
   matches without being allow-listed.
3. `IMobilePlatformAutomation` itself has no `PublishAsync`/`PostAsync` member — there is nothing to
   call even if someone wanted to.

The automation's last step, `NavigateToReviewAsync`, returns `ReviewReadiness.Ready` once the
`ShareScreen` screen is confirmed (by screen detection **and** by resolving, read-only, the
now-visible `share.shareButton`). Nothing after that is automated; the human presses the real Share
control on the phone (see "Open question I-Q1" below for whether `share_button`, labelled "Next" on
this screen, is itself the final control or one more screen away from it).

## Entry: the share intent lands directly in the editor

Unlike YouTube (which opens the app to Home, taps Create, and picks the file from a gallery),
Instagram registers an `ACTION_SEND` `video/mp4` handler
(`com.instagram.android/com.instagram.share.handleractivity.ReelShareHandlerActivity`) that opens
its Reels editor **directly with the shared clip already loaded** (survey finding X1). This is the
*only* entry strategy — there is no gallery-based fallback path in the shipped code:

- `OpenAppAsync` checks whether the phone is locked (`UiDriver.IsDeviceLockedAsync`), launches the
  package (`AndroidIntent.LaunchPackage("com.instagram.android")`), then recovers to `Home` from
  whatever an interrupted previous session left showing — see "Recovery from a dirty phone" below.
  Once `OpenAppAsync` returns, the share intent (below) is what actually gets the automation from
  `Home` onto the editor.
- `OpenCreatorAsync` sends `AndroidIntent.ShareVideo(ReelShareHandlerComponent, video.ContentUri)` —
  an `android.intent.action.SEND` of `video/mp4` with the transferred clip's MediaStore content URI
  as `EXTRA_STREAM` and `--grant-read-uri-permission` — and waits for the `Editor` screen. It throws
  `ArgumentException` up front if `DeviceVideoReference.ContentUri` is empty, since Instagram's entry
  point cannot work from a bare remote path. It does not itself check what screen it is called from —
  `OpenAppAsync` is what guarantees no creation screen is still showing.
- `SelectVideoAsync` does no picking at all: the intent already selected the clip, so this step only
  resolves `editor.previewContainer` (`capture_interactive_drawable_container`) to confirm the
  preview loaded.

## The flow, screen by screen

| Step (method) | Screens visited | What happens |
|---|---|---|
| `OpenAppAsync` | (any) -&gt; `Home` | Lock check, then launches `com.instagram.android` with `am start`, then recovers to `Home` from whatever an interrupted previous session left showing — see "Recovery from a dirty phone" below. |
| `OpenCreatorAsync` | -&gt; `Editor` | Share intent, wait for `Editor`. |
| `SelectVideoAsync` | `Editor` | Resolves the preview container (read-only). |
| `SelectMusicAsync` | `Editor` -&gt; `AudioBrowser` -&gt; `AudioSearchResults` -&gt; `AudioPreviewBar` -&gt; `AudioTrimmer` -&gt; `Editor` | Taps "Add audio", types the query into the one search field (the browser and its search results share a single bottom sheet — no separate "open search" tap, unlike YouTube), waits for a parsable row, taps the matched row, verifies the resulting preview bar's label matches, taps its "Select track" arrow, waits for the trimmer, reads the title/artist back, taps Done. |
| `VerifyMusicSelectedAsync` | `Editor` -&gt; `Timeline` -&gt; `Editor` | The editor itself shows no label for the added audio (I5); opens the timeline (pausing its preview first), reads the audio-track row's text, closes it. |
| `LeaveMusicPickerAsync` | (any music-picker screen) -&gt; `Editor` | Called by the engine only after `SelectMusicAsync` *fails* (docs/plan/11); see "Leaving the music picker after a failure" below. |
| `ConfigureAudioMixAsync` | `Editor` -&gt; `Timeline` -&gt; `TimelineAudioOptions` -&gt; `AudioVolumeCard` -&gt; `Timeline` -&gt; `Editor` | Opens the timeline, taps the audio-track row, taps "Volume", delegates the two-card drag-and-correct dance to `InstagramAudioMixer` (below), closes the timeline. |
| `VerifyAudioMixAsync` | same | Re-opens the music track's volume card, reads `audioVolume.sliderValue`, taps Done, closes the timeline. Only the added-music side is read back (see "Known limitations"). |
| `EnterMetadataAsync` | `Editor` -&gt; `ShareScreen` | Taps "Next" (`editor.rightActionButton`), waits for `ShareScreen`, dismisses the one-time "Others can now download and share your reels" hint if present (never taps "Manage settings"), types the caption, hides the keyboard, reads it back. |
| `NavigateToReviewAsync` | `ShareScreen` | Confirms the screen (detection + read-only resolution of `share.shareButton`) and stops. |
| `SaveDraftAsync` | `ShareScreen` -&gt; (left the share screen) | See "Saving a draft" below. |
| `DetectCurrentScreenAsync` | (any) | Runs `ScreenDetector` against a fresh dump. |

## Music matching

Instagram's audio-picker rows carry everything in one content description (survey I2):
`"Select track <title> by <artist>,<n reel(s)>,<m:ss>"` for the browse tab, `"Select track <title>
by <artist>,<m:ss>"` (or `,explicit,<m:ss>`) for search results, and just `"Select track <title> by
<artist>"` with no trailing segments at all for the preview bar's own tap target.
`InstagramTrackRow.Parse` strips the fixed `"Select track "` prefix, splits on the *last* `" by "`
(a title can itself contain " by "), then takes everything up to the first comma after that as the
artist (`InstagramTrackRowTests` covers the reel-count/explicit/preview-bar shapes and the
own-"by"-in-title edge case). `InstagramMusicMatcher` reuses the same normalize-and-score approach as
`YouTubeMusicMatcher` (diacritics stripped, punctuation collapsed, a handful of noise tokens dropped,
a weighted token-overlap over title and artist/alias, 0.85 select threshold, 0.05 ambiguity margin) —
it is a separate implementation in this project, not a shared library type yet (`docs/plan/09` §6.1
notes the orchestrator would need to approve extracting one).

`SelectMusicAsync` queries `"<artist> <title>"` first (survey I3: `"Atomik Circus Drive"` alone did
not find the track, but `"atomik circus Congratz"` — the artist plus the exact title — did); if that
returns `NotFound`, it retries once with the title alone before giving up. An `Ambiguous` result is
never retried with a narrower query, since narrowing would not make already-confident candidates
fewer. `NotFound`/`Ambiguous` leave the picker open with no further taps, exactly like YouTube, so the
workflow engine pauses for a manual pick.

## Leaving the music picker after a failure (docs/plan/11)

User decision 2026-09-28: when the music step *fails* outright (an automation error, a selector miss, a
timeout — not `NotFound`/`Ambiguous`, which keep pausing for a manual pick as above), the run no longer stops;
it continues on to the caption without music. The engine calls `LeaveMusicPickerAsync` only in that case
(never after a lock, a lost device or a cancel), and Instagram implements it (`IMobilePlatformAutomation`'s
default returns `MusicPickerExit.Unsupported`, which YouTube keeps: a YouTube music failure still fails the
run).

`LeaveMusicPickerAsync` detects the current screen before every action, bounded to six actions total so an
unanticipated screen can never loop it forever:

- `AudioBrowser` / `AudioSearchResults` / `AudioPreviewBar` / `AudioTrimmer`: leave with Back, never with the
  trimmer's "Done" (which would attach the track) and never by tapping a result row. A first Back on
  `AudioSearchResults` may only hide the keyboard (I2/I3, the browser and its search results sharing one
  bottom sheet); the next detection re-checks and presses Back again if the same screen is still showing.
- `Timeline` / `TimelineAudioOptions` / `AudioVolumeCard` (follow-up, since the engine also calls this after
  `VerifyMusicSelectedAsync`/`ConfigureAudioMixAsync`/`VerifyAudioMixAsync` fail, and those open the timeline
  themselves): each leaves by its own single dedicated control, never a hardware Back (whose effect on these
  screens is unconfirmed). `Timeline` taps "Close" (`TimelineScreen.TapCloseAsync`, the same safe exit
  `OpenAppAsync`'s own dirty-phone recovery already uses). `TimelineAudioOptions` taps "Back"
  (`timeline.backButton`, the same control `InstagramAudioMixer.UnmuteVideoTrackAsync` already taps to leave
  this exact menu) — never Delete/Volume/Fade/Beats/Replace. `AudioVolumeCard` taps "Cancel"
  (`audioVolume.cancelButton`) — never "Done", which could apply whatever the slider currently reads;
  `ConfigureAudioMixAsync`'s own code shows that leaving this card returns straight to the base `Timeline`,
  with no intermediate options-menu screen in between.
- `Editor`: **never press Back here** — Back on the editor (or the same-named `EditorWithAudio`, see below)
  raises the "Save draft?" sheet and leaves the whole creation flow (I11). Instead, since the editor shows no
  readable difference once music is added (I5; `InstagramSelectors.Screens` deliberately has no
  `"EditorWithAudio"` entry — both states detect as `Editor`), this reads the timeline the same way
  `VerifyMusicSelectedAsync` already does: open it (paused), read the audio-track row, close it.
  - No row found: nothing was ever added. Returns `MusicPickerExit.BackInEditor`.
  - A row is found (a track got attached anyway, e.g. `SelectMusicAsync`'s own "Done" tap succeeded but the
    following wait for the editor then failed): no survey fixture ever recorded what Instagram shows after
    tapping the row's own Delete/Volume/Fade/Beats/Replace menu, so the track is reported back rather than
    removed by an unverified tap sequence (R5: never guess) — the row is never tapped. Returns
    `MusicPickerExit.BackInEditorWithSound(label)`, where `label` is the row's text (or `"unknown audio"` if
    it reads blank) with a note that adding it muted the clip's own narration, since finding the row at all
    already confirms that documented consequence (see "Audio mix" below). The engine's warning names this
    label so the user can remove or replace it on the phone before publishing.
- Any other screen, or the six-action bound exceeded: `Error("Music.ExitFailed", ...)` without pressing
  anything further.

Fixture-tested from `AudioSearchResults` (including the "first Back only hid the keyboard" case),
`AudioTrimmer` (proving "Done" is never tapped), already on `Editor` (no key press at all), and — for the
follow-up — from `Timeline`, `TimelineAudioOptions` (proving "Back" is tapped, never "Delete"/"Volume") and
`AudioVolumeCard` (proving "Cancel" is tapped, never "Done"), each with the recorded `Timeline`/
`TimelineAudioOptions`/`AudioVolumeCard` fixtures (all three already carry "Congratz") chained through to the
editor's own audio check. The audio-attached `Editor` case reuses the recorded `Timeline` fixture, since no
recorded fixture shows a timeline with no track at all — that state, and the blank-label edge case, use a
minimal synthetic hierarchy in `InstagramAndroidAutomationTests`, the same idiom `InstagramAudioMixerTests`
already uses for states the survey never captured. Not hardware-verified: a real device has never actually
hit this path (it requires a genuine mid-flow ADB failure), so the bounded loop, the "keyboard hides the
first Back" assumption, the "no safe way to delete an attached track" conclusion, and the "Cancel"/"Back"
destinations on the timeline/options/volume screens are all inferred from the recorded fixtures and from
other production code's own navigation (never a fresh guess) rather than confirmed on the Pixel 11.

## Audio mix: two cards, and adding music mutes the clip

Instagram has **no single volume sheet**: the music track's own Delete / Volume / Fade / Beats / Replace menu
(tapping the timeline's audio-track row) opens an `AudioVolumeCard`, and the video clip's own Volume option opens a
"Clip audio" card with the same ids. `InstagramAudioMixer.ApplyAsync`:

1. Applies and reads back the music slider (the card is already open, per `IAudioMixer`'s contract), taps Done.
2. Taps the video-clip row, then its "Volume" option, and waits up to 2 s for a card.
3. **If no card opens, the clip's audio is muted.** Adding music mutes the video's own audio (the narration): the
   video track shows a muted speaker at 0:00 and the clip's Volume option greys out and opens nothing (Pixel 11 Pro,
   448; this is what the survey saw as I9). The mixer leaves the clip options, drags the **time bar** (never a track:
   a drag there trims or moves clips) until the timeline sits at 0:00, taps the video track's `track_toggle_button`
   (its content-desc reads "Mute track audio" in both states), then retries the clip's Volume once.
4. Applies and reads back the clip slider and taps Done; only when **both** sliders read back within ±1 of their
   targets does it return `AudioMixOutcome.Applied`. Anything else is `Unverified` with what was read.

The sliders are **relative**: a drag moves the value by its length wherever it starts inside the slider (~7.1 px
per point on bounds 805 px wide on the Pixel 11), a plain tap does nothing (I8), and a drag starting on
`bounds.Right` (exclusive) misses the slider. Each drag therefore starts 4 px inside the slider, on the side that
leaves room for the move; the first drag uses `bounds.Width / 100` as its scale, every later one the scale the
previous drag revealed (learned only from moves that did not stop at 0 or 100), for up to 3 attempts.

The timeline opens with its preview playing, which keeps `uiautomator dump` from ever going idle; the dump then
comes from the on-device helper's `asf.Dump`, which skips the idle wait, so the real Pause button is found and
tapped (a tap on the preview itself would close the timeline). The first timeline of an account opens under a
full-window "Swipe up or down to adjust preview size / Got it" hint (`TimelinePreviewSizeNux`), dismissed first.

## Metadata and visibility

Instagram has one caption field, not a title/description split (`SupportsDescription = false`,
`SupportsTitle` carries the whole caption, `TitleMaxLength = 2200`); the Prepare page sends its Description box as
the caption. `EnterMetadataAsync` types it into `share.captionInputTextView` with select-all-and-replace (non-ASCII
text goes through the clipboard-paste helper, see `docs/youtube-automation.md`), then leaves in-place caption
editing: while the keyboard is up the action bar shows **"OK"** (`share.captionDoneButton`), and Back only hides
the keyboard, which comes straight back. A caption ending in a hashtag or mention first gets one space
(`UiDriver.CloseTagSuggestionsAsync`), because the suggestion dropdown it opens swallows the tap on "OK"; "OK" is
tapped once more if caption editing is still showing. The caption is read back ignoring trailing whitespace; a
mismatch or typing failure returns `MetadataOutcome.PartiallyEntered(["title"])`.

**Visibility (FR-14): Audience = Close Friends.** Below the fold of "New reel" sits **Audience** ("Everyone" by
default) and "Also share on… Off". `EnterMetadataAsync` scrolls the share screen's `scroll_view` until the row
shows, opens the picker ("Who can see your reel": Everyone / Close Friends), taps the Close Friends row's **radio**
(never the row's "Add people" link, which opens the Close Friends list editor), confirms the one-time "Likes and
comments will be visible" dialog, reads the radio's `checked` state back, returns with Back and reads the row back
("Close Friends"). Close Friends is the most restrictive audience a reel offers; it also turns "Also share on…"
into "1 unavailable". `InstagramCapabilities.RestrictsVisibility` is `true`, so a run whose audience could not be
confirmed pauses with ACTION REQUIRED instead of reporting "Ready for review".

## The review screen

`NavigateToReviewAsync` stops at `ShareScreen` ("New reel") once `share.captionInputTextView`'s text matches the
entered caption and `share.shareButton` is confirmed visible. That button's label is **"Next"** (it leads to the
final share step); it stays `forbidden`, so the automation never goes past "New reel".

## Saving a draft (FR-13)

The review screen's `share.saveDraftButton` (`save_draft_button`, labelled "Save draft", to the left
of "Next") is tapped only by `SaveDraftAsync`, and only after `DetectCurrentScreenAsync` has
reconfirmed `ShareScreen` at >= 0.8 confidence — never blindly. This is a **different control** from
the leave-editor action sheet's own "Save draft" row (`saveDraftSheet.saveDraftRow`), which stays
`forbidden`; `ForbiddenSelectorTests.SelectorCatalog_ShareScreen_SaveDraftAndShareButtonResolveToDifferentNodes`
and the equivalent Instagram fixture test pin that the review screen's draft and share controls never
resolve to the same node.

After tapping "Save draft", no recorded fixture shows what Instagram displays next (`docs/plan/09`
§5.2 flags this "to verify on hardware"), so success is detected generically: `SaveDraftAsync` polls
up to 15 s for the `ShareScreen` screen's own required selectors to stop resolving confidently
(rather than waiting for a specific named destination), and reports `DraftOutcome.Saved` with
whatever screen name is then detected, or `Unverified` if `ShareScreen` is still showing after the
timeout.

## Recovery from a dirty phone

Like YouTube and TikTok, `OpenAppAsync` now recovers from whatever an interrupted prior session left
Instagram showing, so that `OpenCreatorAsync`'s share intent always lands on a fresh `Editor`. After
the lock check and launching the package, it waits for one of ten known screens — `Home`,
`ShareScreen`, `Editor`, `Timeline`, `AudioBrowser`, `SaveDraftSheet`, `GalleryPicker`, `AudiencePicker`,
`AudienceCloseFriendsNux`, `TimelinePreviewSizeNux` — and, until
`Home` is reached, applies exactly one action per recognised screen and re-detects, bounded to five
round trips (`InstagramAndroidAutomation.RecoverToHomeAsync`/`RunRecoveryActionAsync`, the same
bounded idiom as YouTube's five Back presses):

| Screen showing | Action | Expected result |
|---|---|---|
| `ShareScreen` | Press Back (I12: leaving the share screen with Back returns to the editor, or the timeline if it was open) | `Editor` (or `Timeline`) |
| `Timeline` | Tap `Close` (`TimelineScreen.TapCloseAsync`) | `Editor` |
| `AudioBrowser` | Press Back | `Editor` |
| `Editor` | Tap `cancel_button` (`EditorScreen.TapCancelAsync`) | `SaveDraftSheet` (I11) |
| `SaveDraftSheet` | With `DiscardExistingDraftOnEntry`: tap "Start over" (`SaveDraftSheetScreen.TapStartOverAsync`, text-exact, never "Save draft"). Otherwise: stop with `Automation.DraftPromptShown` guidance naming all three rows ("Start over" / "Save draft" / "Keep editing"), tapping nothing — mirroring YouTube's `DiscardEditsPrompt`, whose Back press only cancels the sheet, this loop never presses Back on it either, so it can never be silently escaped | `GalleryPicker`, or a stop |
| `GalleryPicker` | Tap `gallery_cancel_button` ("Back to Home", `GalleryPickerScreen.TapBackToHomeAsync`) — unconditional, not gated by the discard option, since leaving the gallery is not destructive | `Home` |
| `AudiencePicker` / `AudienceCloseFriendsNux` | Back (FR-14 was interrupted in the Audience picker or its one-time notice); not destructive | `ShareScreen` |
| `TimelinePreviewSizeNux` | Tap "Got it" | `Timeline` |

If the loop cannot reach `Home` within its bounded attempts (an unrecognised screen, or one of the
above repeating past the limit), `RestartToHomeAsync` is the last resort: with
`DiscardExistingDraftOnEntry` it force-stops the package (`UiDriver.ForceStopAppAsync`) and relaunches
it, waiting for `Home` after the cold start; without it, the run stops with the same
`Automation.DraftPromptShown` guidance error as the "Save draft?" sheet case.

`InstagramSelectors.Screens.Home` is the main feed as recorded on the Pixel 11 Pro (Instagram 448.0.0.52.84):
activity `.activity.MainTabActivity` (or the older `InstagramMainActivity`) with the bottom `tab_bar` and its
`feed_tab` ("Home") present, and none of the creation flow's own markers (`forbiddenSelectors`). The earlier,
negative definition (activity `InstagramMainActivity` plus the absence of other screens) never matched a real
phone. Fixture `448.0.0.52.84/Home` has third-party names and captions redacted.

## Known limitations

- **A track must exist in Instagram's music library.** "Atomik Circus - Godzilla" does not (the artist has
  Congratz, Mirage, Notre Projet, Bow and Bass, Dreamer, Skyline): the run pauses with the search open.
- **Close Friends reaches only the account's Close Friends list** (possibly nobody); switch the Audience back
  to Everyone on the phone before publishing a reel meant for everyone.
- **Non-ASCII captions go through the clipboard-paste helper, not `input text`**, the same
  `AdbClient.SendTextAsync` routing as YouTube (see `docs/youtube-automation.md`); `EnterMetadataAsync`
  only falls back to `PartiallyEntered` if that helper itself fails to deploy or run.
- **Caption limit (2,200 characters, I-Q3) is asserted from Instagram's published rules, not
  hardware-confirmed** by typing a caption at the boundary.
- **Video constraints (I-Q4: mp4/mov, <= 90 s, 9:16, <= 4 GB) are not yet hardware-verified**, unlike
  YouTube's 180 s Shorts limit.

## Selector catalog and override directory

`Selectors/instagram.selectors.json` (embedded resource) is the same shape as YouTube's: a
`selectors` map of logical name -&gt; ordered strategies, and a `screens` map of screen name -&gt;
`activityRegex`/`requiredSelectors`/`forbiddenSelectors`/`anySelectors`/`correspondingState`.
`InstagramSelectorCatalogLoader` loads it, honouring an optional override: an `instagram.selectors.json`
file dropped into `AddInstagramAndroid`'s `SelectorOverrideDirectory` option (wired to
`AppDataPaths.SelectorsDirectory` in `CompositionRoot`, i.e. `%LOCALAPPDATA%\AtomikSocialFlow\selectors\`)
replaces the embedded catalog entirely, logged at Information level — the same iteration aid
described in `docs/updating-selectors.md`, extended there to cover all three platforms.

`AddInstagramAndroid` registers `IUiDriverFactory` and `IPlatformAutomationRegistry` with
`TryAddSingleton` so calling it alongside `AddYouTubeAndroid`/`AddTikTokAndroid` on the same
`IServiceCollection` (as `CompositionRoot` does) shares one factory and one registry across all three
platforms, each still resolving selectors against its own catalog
(`IUiDriverFactory.Create(serial, catalog)` takes the catalog per call — `docs/architecture.md` §6).

## Fixtures

Recorded under `tests/Fixtures/instagram/447.0.0.55.81/<Screen>/` (`hierarchy.xml` + `activity.txt`;
no screenshot, same privacy rule as YouTube): `Editor`, `EditorWithAudio`, `AudioBrowser`,
`AudioSearchResults`, `AudioPreviewBar`, `AudioTrimmer`, `Timeline`, `TimelineAudioOptions`,
`AudioVolumeCard`, `AudioVolumeCardAdjusted`, `ShareScreen`, `ShareScreenTyped`, `SaveDraftSheet`,
`GalleryPicker`. `InstagramScreenDetectionFixtureTests` runs every one through `ScreenDetector.DetectAll`
and asserts the mapped screen scores >= 0.8 and every other screen < 0.5, the same contract as
YouTube's `ScreenDetectionFixtureTests`. `Home` has **no** recorded fixture (see "Recovery from a
dirty phone" above); `OpenAppAsync`'s own tests build a minimal synthetic hierarchy for it instead of
a recorded one.

## Hardware status

**Hardware-verified on the Pixel 11 Pro (Android 17, Instagram 448.0.0.52.84), 2026-09-23**, with the user's real
Short (40 s, narration), "Atomik Circus - Congratz" and a real 678-character caption with an em dash, paragraph
breaks and hashtags: Home, share-intent entry, audio search and selection, music 30 % and clip 100 % (after the
unmute), caption, Audience Close Friends, review screen; see `docs/hardware-test-log.md`. Not yet verified: the
dirty-phone recovery loop against every leftover screen, Save draft, the 2,200-character caption limit, and
`LeaveMusicPickerAsync` (docs/plan/11, added 2026-09-28) — it has real fixtures behind every screen it detects,
but no run has actually hit a music-selection failure on the phone yet.
