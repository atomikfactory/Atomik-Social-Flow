# Adding a platform: two worked examples (Instagram, TikTok)

This used to describe a *hypothetical* Instagram platform, before one was built. It now walks
through the same ground using **`AtomikSocialFlow.Platforms.Android.Instagram`** and
**`AtomikSocialFlow.Platforms.Android.TikTok`** — two real, shipped siblings of
`AtomikSocialFlow.Platforms.Android.YouTube` — as the worked examples, so a contributor (or an agent)
adding a fourth platform can read real code instead of a speculative sketch. Read
`docs/youtube-automation.md`, `docs/instagram-automation.md`, and `docs/tiktok-automation.md`
alongside this doc; each explains its platform's own screen-by-screen behaviour in depth, while this
document stays about the *shape* every platform follows.

`Platform.YouTube`, `Platform.Instagram`, and `Platform.TikTok` are the three values in the
`Platform` enum (`src/AtomikSocialFlow.Domain/Platform.cs`) with a registered implementation today.
Nothing in `Domain` or `Application` had to change to add the second and third platform — that is the
point of the capability/registry design in `docs/architecture.md` §4/§6.

## 1. New project: two siblings of `AtomikSocialFlow.Platforms.Android.YouTube`

`AtomikSocialFlow.Platforms.Android.Instagram` and `AtomikSocialFlow.Platforms.Android.TikTok` are
both siblings of YouTube's project, same shape:

- Plain `net10.0` TFM (inherited from `Directory.Build.props`; no WinUI reference — platform
  automation projects are UI-framework-agnostic).
- Project reference to `AtomikSocialFlow.Domain`, `AtomikSocialFlow.Application`,
  `AtomikSocialFlow.Platforms.Android` (for `UiDriver`, `IUiDriverFactory`, `IMusicMatcher`,
  `IAudioMixer`, the selector/screen types), and `AtomikSocialFlow.Infrastructure.Adb`'s
  `Abstractions` namespace only (`IAdbClient`, `UiHierarchy`, `AndroidIntent`) — never the
  concrete process runner or `AdbClient` class.
- Listed in `AtomikSocialFlow.slnx` next to `AtomikSocialFlow.Platforms.Android.YouTube.csproj`, with
  a matching `tests/AtomikSocialFlow.Platforms.Android.Instagram.Tests`/
  `tests/AtomikSocialFlow.Platforms.Android.TikTok.Tests` test project each.

`docs/plan/01-requirements-and-risks.md` §4/R14 still says: build one platform at a time, driven by
an actual need, not placeholder projects "for symmetry". Both were in fact delivered in the same
push (`docs/plan/09-tiktok-instagram.md` §0: "both platforms in parallel", an explicit user decision
for this particular batch of work, worked by two separate agents in parallel worktrees) — R14's rule
against *placeholder* projects with no implementation still held; nothing here shipped without a
working automation behind it.

## 2. Implement `IMobilePlatformAutomation`

`InstagramAndroidAutomation`/`TikTokAndroidAutomation : IMobilePlatformAutomation` implement the same
**eleven** members the interface declares
(`src/AtomikSocialFlow.Application/IMobilePlatformAutomation.cs`): `OpenAppAsync`,
`OpenCreatorAsync`, `SelectVideoAsync`, `SelectMusicAsync` + `VerifyMusicSelectedAsync`,
`ConfigureAudioMixAsync` + `VerifyAudioMixAsync`, `EnterMetadataAsync`, `NavigateToReviewAsync`,
`SaveDraftAsync`, and `DetectCurrentScreenAsync` (`SaveDraftAsync` was added after this doc's
original ten-member version — FR-13, `docs/plan/09` §5.2 — as **the one deliberate exception** to
"never add an eleventh member"; see below). As with `YouTubeAndroidAutomation`, each method delegates to
a small page object built around a `UiDriver` bound to the session's serial
(`IUiDriverFactory.Create(serial, catalog)` — see §7), one page object per screen: compare
`src/AtomikSocialFlow.Platforms.Android.Instagram/PageObjects/` (`EditorScreen`, `AudioPickerScreen`,
`AudioTrimmerScreen`, `TimelineScreen`, `ShareScreenScreen`, `SaveDraftSheetScreen`,
`GalleryPickerScreen`) and `src/AtomikSocialFlow.Platforms.Android.TikTok/PageObjects/`
(`EditorScreen`, `SoundSheetScreen`, `VolumeSheetScreen`, `PostPageScreen`, `WhoCanViewSheetScreen`)
against YouTube's own `PageObjects/` directory.

**Never add a twelfth member.** `SaveDraftAsync` is the *only* addition this contract has taken
since the original design, and it happened through the same review process a shared-contract change
requires (the orchestrator, after a specific user decision, `docs/plan/03-domain-and-interfaces.md`
§3) — not silently, by one platform's implementer. If a fourth platform needs something none of
these three do (e.g. a confirmation dialog it turns out you must dismiss), model it as a private
detail of a page object or an extra parameter on an existing method first.

## 3. Set `PlatformCapabilities` honestly

`InstagramCapabilities.Value`/`TikTokCapabilities.Value`
(`src/AtomikSocialFlow.Platforms.Android.Instagram/InstagramCapabilities.cs`,
`src/AtomikSocialFlow.Platforms.Android.TikTok/TikTokCapabilities.cs`, mirroring
`YouTubeCapabilities.Value`) are `PlatformCapabilities` records — the *only* place platform
differences reach the workflow engine. What the three shipped instances actually set:

| | YouTube | Instagram | TikTok |
|---|---|---|---|
| `SupportsMusicSelection` / `SupportsAudioMixing` | true / true | true / true | true (sheet tabs only) / true (set-only) |
| `SupportsTitle` / `SupportsDescription` | true / true (100 / 5000 chars) | true / **false** (one 2,200-char caption) | true / **false** (one 4,000-char caption) |
| `SupportsDrafts` | **true** | **true** | **true** |
| `RestrictsVisibility` | **true** | **false** | **false** |
| `VideoConstraints` | mp4, &lt;= 180 s, 9:16 | mp4/mov, &lt;= 90 s, 9:16, &lt;= 4 GB | mp4/mov/webm, &lt;= 600 s, 9:16, &lt;= 4 GB |

- **`SupportsDrafts` is `true` on all three today** (FR-13, `docs/plan/09-tiktok-instagram.md` §5.2,
  user decision 2026-09-22) — this doc originally said "false until the platform implements
  `SaveDraftAsync`"; all three now do, using their own review-screen draft control
  (`details.saveDraftButton`, `share.saveDraftButton`, `post.draftsButton`), each resolved by an
  exact id/text strategy and fixture-tested against the publish control beside it (§8).
- **`RestrictsVisibility`** (FR-14, also new since the original version of this doc) is `true` for
  YouTube only — it sets and reads back its most private visibility option before the review
  screen — and `false` for Instagram (no audience control was found on the confirmed review path,
  `docs/instagram-automation.md`, open question I-Q1) and for TikTok (user decision 2026-09-28,
  `docs/plan/11-music-failure-continues.md` D6: TikTok keeps its default "Everyone" and the
  automation never opens its "Who can view this post" sheet; the row is still read back, but only
  for logging, not as a gate). Setting it honestly to `false` when a control genuinely was not
  found, or was deliberately left alone, is the same discipline the original design asked for
  `SupportsDrafts`/`SupportsMusicSelection`.
- Instagram's and TikTok's single caption field is modelled as `SupportsTitle` carrying the whole
  text with `SupportsDescription: false`, rather than inventing a description field neither platform
  has — exactly as this doc originally recommended.
- `VideoConstraints` came from each platform's own published limits, not copied from YouTube's;
  none of the three has hardware-confirmed every boundary value yet (see each platform's own doc's
  "Known limitations"/"Hardware status").

## 4. Selectors, screens, and fixtures via diagnostic mode

`Selectors/instagram.selectors.json`/`Selectors/tiktok.selectors.json` are embedded resources, the
same shape as `youtube.selectors.json` (`docs/architecture.md` §6, `docs/updating-selectors.md` §3):
a `selectors` map of logical name -&gt; ordered strategies, and a `screens` map of screen name -&gt;
`activityRegex`/`requiredSelectors`/`forbiddenSelectors`/`anySelectors`/`correspondingState`/
`layerRootResourceId`/`layerPriority`. Loaded through `InstagramSelectorCatalogLoader`/
`TikTokSelectorCatalogLoader`, the same pattern as `YouTubeSelectorCatalogLoader`, supporting the
same override-directory hot-fix path (`AndroidAutomationOptions`/`TikTokAutomationOptions`'s
`SelectorOverrideDirectory`).

Fixtures were recorded the same way YouTube's were: `hierarchy.xml` + `activity.txt` (never a
committed `screenshot.png`) captured against the real app, into
`tests/Fixtures/instagram/447.0.0.55.81/<Screen>/` and `tests/Fixtures/tiktok/46.9.3/<Screen>/`. A
one-time UI survey preceded writing selectors from memory, following
`docs/plan/07-youtube-ui-survey.md`'s template, and its findings — entry-point behaviour, text-input
escaping, whether a video preview blocks `uiautomator dump`, whether screens stack, obfuscated ids —
are written up in `docs/plan/09-tiktok-instagram.md` §2/§3 (both platforms surveyed in one combined
document, unlike YouTube's own `07-youtube-ui-survey.md`). `tools/record-fixture.ps1` is **still
hard-coded to YouTube's `versionName`** (`dumpsys package com.google.android.youtube`) — it was
**not** extended with the `-Package` parameter this doc originally suggested; Instagram's and
TikTok's fixtures were captured with the app's own diagnostics page (`docs/diagnostics.md`) or ad hoc
`adb` commands instead. A fourth platform's contributor should either extend the script first or
budget the manual-`adb` path this doc's own recording playbook (`docs/updating-selectors.md` §1)
describes.

## 5. Choosing an entry strategy: share intent first, gallery second

YouTube's `IYouTubeEntryStrategy`/`CreateButtonEntryStrategy` taps Create, then picks the transferred
file from a gallery picker by matching its file name against thumbnail content descriptions. **Both
Instagram and TikTok instead register an `ACTION_SEND` `video/mp4` handler that opens their editor
directly with the shared clip already loaded** — `com.instagram.android/com.instagram.share.handleractivity.ReelShareHandlerActivity`
and `com.zhiliaoapp.musically/com.ss.android.ugc.aweme.share.SystemShareActivity`
(`docs/plan/09-tiktok-instagram.md` X1). `AndroidIntent.ShareVideo(component, contentUri)`
(`src/AtomikSocialFlow.Infrastructure.Adb/Abstractions/AdbTypes.cs`) builds this intent from the
transferred video's MediaStore content URI (`DeviceVideoReference.ContentUri`, already produced by
the transfer step) with `--grant-read-uri-permission`; `OpenCreatorAsync` sends it and waits for the
platform's own `Editor` screen, and `SelectVideoAsync` becomes a read-only re-confirmation rather
than an actual pick — no gallery-matching logic needed at all.

**When scoping a fourth platform, check which entry mechanism its own app actually offers before
assuming either shape:** the share-intent path is the *simpler* automation (no thumbnail-matching
heuristics, no scroll-and-search), but it only exists because both Instagram and TikTok happen to
register that intent filter for the video creator specifically; if a future platform does not, the
gallery-based approach YouTube's `CreateButtonEntryStrategy` demonstrates is the fallback template.
Neither Instagram's nor TikTok's automation implements a gallery-based fallback today — if the share
intent fails (no content URI, or the intent does not land as expected), both return a failure asking
the user to select the video in the platform's own gallery by hand, rather than attempting to match a
thumbnail the way YouTube's step does (`docs/plan/09` X2: neither gallery exposes the file name, so
gallery-matching would be unreliable for these two apps specifically).

## 6. `IMusicMatcher` / `IAudioMixer`, or `Unsupported` outcomes

`InstagramMusicMatcher`/`TikTokMusicMatcher : IMusicMatcher`
(`src/AtomikSocialFlow.Platforms.Android/IMusicMatcher.cs`) are pure and unit-testable, each parsing
its platform's actual result-row format into `MusicCandidate(Label, Title, Channel)` —
`InstagramTrackRow.Parse` for `"Select track <title> by <artist>,..."` content descriptions,
`TikTokSoundRow.Parse` for TikTok's separate `title`/`tv_author` text views — then reusing the same
normalize-and-score approach `YouTubeMusicMatcher` established (diacritics stripped, noise tokens
dropped, weighted token overlap, an ambiguity margin). This is **duplicated code today, not a shared
base class** — `docs/architecture.md` §6 notes the orchestrator would need to approve extracting a
common matcher into `Platforms.Android` before a fourth platform copies the same idiom a third time.

`InstagramAudioMixer`/`TikTokAudioMixer : IAudioMixer`
(`src/AtomikSocialFlow.Platforms.Android/IAudioMixer.cs`) show that "the same contract" does not mean
"the same mechanics": `YouTubeAudioMixer` taps a slider and reads a text label back;
`InstagramAudioMixer` **drags** a slider (a plain tap does nothing on Instagram's `IgEditSeekBar` —
survey I8) and reads a text label back the same way, via `UiDriver.DragAsync`; `TikTokAudioMixer`
**taps** a slider (`UiDriver.SetSliderFractionAsync`) but there is **no label to read at all** — it
verifies by scanning a raw screenshot for the slider thumb's pixel position
(`TikTokSliderPixelScanner`, via the new `UiDriver.CaptureRawScreenshotAsync`/`ReadPixelAsync`
helpers added for this and for YouTube's FR-14 visibility read-back). All three still share the
contract's actual promise — bounded retries/attempts, a small correction from the read-back, and
**only** `AudioMixOutcome.Applied` once a read-back (of whatever kind the platform allows) confirms
the target, `Unverified` for anything less (R5).

TikTok's music search took the "read the screen, not the tree" idea one step further: its search
results carry **no text at all**, not even pixels that map to a fixed value the way a slider thumb or a
radio button does — so `TikTokAndroidAutomation.SelectMusicAsync` reads them with real OCR
(`IScreenTextRecognizer`/`WindowsOcrScreenTextRecognizer`, `docs/tiktok-automation.md` "Music matching")
instead of a pixel-position heuristic. It is wired in as an *optional* constructor dependency, resolved
by DI when the Windows-only `AtomikSocialFlow.Infrastructure` project is in the same container and
silently absent otherwise (every platform test project, any non-Windows build) — the pattern to copy
if a future platform ever needs to read UI state that has neither text nor a fixed pixel meaning.

If either capability is `false` for a future platform, `SelectMusicAsync`/`ConfigureAudioMixAsync`
still need bodies because the interface requires them — return
`MusicSelectionOutcome.Unsupported`/`AudioMixOutcome.Unsupported` immediately; none of the three
shipped platforms exercises this path today (music and audio mixing are `true` on all three), so a
fourth platform without one of these features would be the first real test of it.

## 7. DI extension and registration

`AddInstagramAndroid(this IServiceCollection services, Action<AndroidAutomationOptions>? configure = null)`/
`AddTikTokAndroid(this IServiceCollection services, Action<TikTokAutomationOptions>? configure = null)`
(`src/AtomikSocialFlow.Platforms.Android.Instagram/ServiceCollectionExtensions.cs`,
`src/AtomikSocialFlow.Platforms.Android.TikTok/ServiceCollectionExtensions.cs`) mirror
`AddYouTubeAndroid` exactly:

1. Registers that platform's `<Platform>SelectorCatalog` wrapper (`InstagramSelectorCatalog`/
   `TikTokSelectorCatalog`, mirroring `YouTubeSelectorCatalog`) as a singleton, built by loading the
   embedded catalog (honouring the override directory) through that platform's own
   `<Platform>SelectorCatalogLoader`. Each platform's catalog is its **own** type, not a shared one —
   this is what lets `IUiDriverFactory.Create(serial, catalog)` (§6 below) hand any platform's
   automation a `UiDriver` bound to *its own* screens/selectors while every platform shares one
   factory instance.
2. `services.TryAddSingleton<IUiDriverFactory, UiDriverFactory>();` — **`TryAddSingleton`, not
   `AddSingleton`** — because `IUiDriverFactory` is shared cross-platform infrastructure
   (`docs/architecture.md` §1/§6): whichever of `AddYouTubeAndroid`/`AddInstagramAndroid`/
   `AddTikTokAndroid` runs first in `CompositionRoot.Configure` wins the one shared instance; the
   other two calls' own `TryAddSingleton` are no-ops, proven by
   `AddInstagramAndroid_CalledAfterAddYouTubeAndroid_DoesNotRegisterASecondUiDriverFactoryOrRegistry`/
   `AddTikTokAndroid_CalledAfterIUiDriverFactoryAlreadyRegistered_DoesNotReplaceIt`.
3. Registers the options instance, that platform's `IMusicMatcher`/`IAudioMixer`, and its
   `IMobilePlatformAutomation` — each a plain `AddSingleton`, since these are genuinely
   platform-specific, not shared.
4. `services.TryAddSingleton<IPlatformAutomationRegistry, PlatformAutomationRegistry>();` — the same
   share-once idiom as step 2. `PlatformAutomationRegistry` builds its `Platform` -&gt;
   `IMobilePlatformAutomation` map from *every* `IMobilePlatformAutomation` registered in the
   container by the time it is first resolved, which is why three (or four, or five)
   `AddXxxAndroid` calls "just work" together with zero registry-specific code, exactly as this doc
   originally predicted before a second platform existed.

Wired into `src/AtomikSocialFlow.App/CompositionRoot.cs` with one more call each, right after the
existing YouTube line:

```csharp
services.AddYouTubeAndroid(options => { options.SelectorOverrideDirectory = paths.SelectorsDirectory; options.DiscardExistingDraftOnEntry = discardExistingDraftOnEntry; });
services.AddInstagramAndroid(options => { options.SelectorOverrideDirectory = paths.SelectorsDirectory; options.DiscardExistingDraftOnEntry = discardExistingDraftOnEntry; });
services.AddTikTokAndroid(options => { options.SelectorOverrideDirectory = paths.SelectorsDirectory; options.DiscardExistingDraftOnEntry = discardExistingDraftOnEntry; });
```

Nothing else in `CompositionRoot` changes. This is the entire integration point — no `if/else` on
`Platform` anywhere in `Application` or `Presentation`. The UI's platform picker
(`PlatformSelectionViewModel`) enumerates `IPlatformAutomationRegistry.All()`, so it already lists
all three without code changes; it currently keeps exactly one selection at a time (a documented
"Phase 1" simplification, `docs/architecture.md` §3/§10) rather than the multi-select batch UI the
plan describes — a fourth platform's picker entry is automatic either way.

## 8. Tests to write

Same shape as `tests/AtomikSocialFlow.Platforms.Android.YouTube.Tests`, and present today for both
siblings (`tests/AtomikSocialFlow.Platforms.Android.Instagram.Tests`,
`tests/AtomikSocialFlow.Platforms.Android.TikTok.Tests`):

- **Fixture detection**: `InstagramScreenDetectionFixtureTests`/`ScreenDetectionFixtureTests`
  enumerating `tests/Fixtures/<platform>/<version>/` the way YouTube's does — every fixture's mapped
  screen scores &gt;= 0.8, every other screen &lt; 0.5 (AC-Y1 equivalent).
- **Step tests**: `InstagramAndroidAutomationTests`/`TikTokAndroidAutomationTests` drive every method
  against `FakeAdbClient` fed with fixture sequences, asserting the right taps/text per step and the
  right outcome when an expected screen doesn't appear.
- **Matcher/mixer unit tests**: `InstagramMusicMatcherTests`/`TikTokMusicMatcherTests`,
  `InstagramAudioMixerTests`/`TikTokAudioMixerTests`, plus row-parser tests
  (`InstagramTrackRowTests`, `TikTokSoundRowTests`) and, for TikTok's screenshot-based read-back,
  `TikTokSliderPixelScannerTests` (thumb-at-a-known-fraction, ambiguous-scan-returns-null cases).
- **Publish-safety reflection test**: a copy of `PublishSafetyReflectionTests` pointed at each new
  assembly pair — not optional. Any selector/screen/method name matching
  `/publish|post|submit|upload(?!Details|Activity|Intent)/i` must be allow-listed with a documented
  reason.
- **Forbidden-selector tests**: prove `UiDriver.TapAsync` throws `ForbiddenActionException` before
  any ADB call for each platform's own publish-adjacent controls (Instagram's `share_button`, the
  leave-editor sheet's "Save draft" row; TikTok's `Post`, "Your Story", the rail's "Share", "Send to
  friends") — the AC-Y8 equivalent, one assertion per forbidden selector.
- **Draft-selector fixture test** (new since this doc's original version, FR-13): a selector-catalog
  assertion, run against the recorded review-screen fixture, that each platform's draft control
  (`share.saveDraftButton`/`post.draftsButton`) resolves to a **different node** than the publish
  control beside it — `SelectorCatalog_ShareScreen_SaveDraftAndShareButtonResolveToDifferentNodes`,
  `SelectorCatalog_DraftsAndPostButtons_ResolveToDifferentNodesOnThePostPageFixture` — plus a step
  test that `SaveDraftAsync` taps the draft control and never the publish one
  (`SaveDraftAsync_OnReviewScreen_Taps...NotShare/Post...`).
- **Visibility tests** (new since this doc's original version, FR-14, on a platform whose capabilities
  set `RestrictsVisibility`): step tests proving `EnterMetadataAsync` sets and reads back the most
  private option before reporting a non-null `VerifiedVisibility`
  (`EnterMetadataAsync_HappyPath_TypesCaptionSetsOnlyYouVisibilityAndVerifiesBoth` for TikTok), and a
  test proving a failed/unreachable confirmation returns `null` rather than a guess
  (`EnterMetadataAsync_WhoCanViewSheetNeverOpens_ReturnsEnteredWithNullVisibility`). YouTube's
  equivalent (`VisibilityPixelReaderTests`, `EnterMetadataAsync_VisibilityStillPublicAfterTapping
  Private_...`) is the template for a platform whose visibility state is only readable from a
  screenshot rather than the accessibility tree.
- `ServiceCollectionExtensionsTests` for `AddInstagramAndroid`/`AddTikTokAndroid`, including the
  `TryAddSingleton`-does-not-double-register assertion from §7.

## 9. Hardware validation checklist

Before calling a platform support real (not just unit-tested), run the same hardware sequence
YouTube went through (`docs/hardware-test-log.md`, `docs/plan/05-test-plan.md` §4), on the actual
Pixel device the project is validating against. **Neither Instagram nor TikTok has completed this
yet** (`docs/instagram-automation.md`/`docs/tiktok-automation.md` "Hardware status") — both are
unit- and fixture-tested only, which is exactly the state this checklist exists to move a platform
out of:

- [ ] The platform launches from a cold app state to a known screen, the same way `OpenAppAsync`
      recovers YouTube from an arbitrary prior screen (for Instagram: note that this recovery is not
      yet implemented at all — see `docs/instagram-automation.md` "Recovery from a dirty phone" — so
      this item doubles as the trigger to build it, not just verify it).
- [ ] The creator/editor opens with the transferred video selected, verified by screen detection
      (not a fixed sleep) — for a share-intent platform, confirm the intent actually lands on the
      editor rather than a permission prompt or a gallery fallback.
- [ ] Music search/selection (if `SupportsMusicSelection`) returns real results for a catalog track
      and the matcher's threshold behaves the same as it did in unit tests against live data —
      including a deliberately ambiguous query, and, for TikTok specifically, confirming a
      favourited track actually appears in the sheet's tabs (T-Q1).
- [ ] Audio sliders (if `SupportsAudioMixing`) are readable and settable at the exact target
      percentages (or, for a set-only platform like TikTok, that the screenshot-scan read-back is
      trustworthy against the live app, not just recorded pixels).
- [ ] Caption/title and description (per capabilities) are entered and read back exactly, including
      a non-ASCII case (this triggered YouTube's `UnsupportedText` manual-action path — confirm the
      same fallback works here).
- [ ] Visibility (if `RestrictsVisibility`) is set and read back for real, not just against a
      recorded fixture — YouTube's and TikTok's remaining open item.
- [ ] The automation stops at the screen where the platform's own Publish/Post/Share control is
      visible, and a human confirms on the device that nothing was tapped.
- [ ] Saving a draft (if `SupportsDrafts`), if exercised, is confirmed by a human on the phone to
      have actually saved a draft and not published — YouTube's, Instagram's, and TikTok's shared
      open item.
- [ ] A new `docs/hardware-test-log.md` entry is added recording device, app version, Android
      build, and results — following the existing entries' format exactly (what passed, what
      failed, root cause, fix).

## 10. What must NOT change

- **`AtomikSocialFlow.Domain`**: no new members added to `IMobilePlatformAutomation`'s call
  signatures (beyond `SaveDraftAsync`, already added under full review — §2), `WorkflowState`,
  `WorkflowStateMachine`'s transition table (beyond `DraftSaved`, likewise), or any existing record,
  to accommodate a platform-specific need. If a future platform genuinely cannot be expressed through
  the existing capability model, that is a contract change requiring the same review the original
  design contract — and FR-13/FR-14 — got, not a silent addition.
- **`AtomikSocialFlow.Application`**: no `if (platform == Platform.Instagram)` (or `.TikTok`)
  branches in `PrepareShortWorkflow`, `IWorkflowStep` implementations, or any use case. Every
  platform difference is expressed through `PlatformCapabilities` data and through the
  `IMobilePlatformAutomation` implementation itself — never through conditionals in the
  platform-neutral engine. Grep `src/AtomikSocialFlow.Application` for `Platform.Instagram`/
  `Platform.TikTok` to confirm this holds as new platforms are added.
- **`AtomikSocialFlow.Presentation`/`AtomikSocialFlow.App`**: no direct reference to
  `Platforms.Android.Instagram`/`Platforms.Android.TikTok` types. The UI only ever sees
  `IPlatformAutomationRegistry`, `PlatformCapabilities`, and `PlatformDisplay`'s small per-platform
  string switches (name/short-form noun/creator name — the one place a new platform needs a case
  added, by design, not a violation of this rule).
- **Publish safety**: everything in `docs/architecture.md` §7 applies unchanged to every platform's
  Upload/Publish/Post/Share/"Your Story" control. A new platform is exactly as capable of
  "helpfully" tapping one of those as YouTube's automation was designed not to be — the four layers
  (no interface member for *that* action, no state-machine trigger, the `forbidden` selector flag +
  `UiDriver` guard, the reflection test) must all exist for a new platform from its first commit.
  `SaveDraftAsync`/drafts and visibility are the two narrow, deliberately-reviewed exceptions that
  *are* now allowed next to those controls (§2, §3) — never widen that list without the same review.
