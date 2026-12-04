# Updating selectors

Each platform's idea of "what does each screen look like" lives entirely in its own catalog JSON,
an embedded resource, plus its own recorded fixtures — one catalog and one fixture tree per platform
project, all the same shape:

| Platform | Catalog | Fixtures |
|---|---|---|
| YouTube | `src/AtomikSocialFlow.Platforms.Android.YouTube/Selectors/youtube.selectors.json` | `tests/Fixtures/youtube/<app-version>/<Screen>/` |
| Instagram | `src/AtomikSocialFlow.Platforms.Android.Instagram/Selectors/instagram.selectors.json` | `tests/Fixtures/instagram/<app-version>/<Screen>/` |
| TikTok | `src/AtomikSocialFlow.Platforms.Android.TikTok/Selectors/tiktok.selectors.json` | `tests/Fixtures/tiktok/<app-version>/<Screen>/` |

This is the playbook for updating any of the three when its app ships a UI change or a new version —
one playbook, since the catalog/fixture/loader/override shape (`docs/architecture.md` §6) is
identical across platforms; only the package name, fixture folder, and file name change per
platform. Each platform's own automation doc (`docs/youtube-automation.md`,
`docs/instagram-automation.md`, `docs/tiktok-automation.md`) explains what that platform's specific
screens/selectors actually do; this doc stays about the mechanics of recording and editing.

## 1. Record a fixture from the device

With the phone unlocked, on the screen you want to capture (`export MSYS_NO_PATHCONV=1` first in Git
Bash so paths like `/dev/tty` aren't rewritten to Windows paths):

```bash
ADB="$LOCALAPPDATA/Android/Sdk/platform-tools/adb.exe"
SERIAL=<device serial>
PLATFORM=<youtube|instagram|tiktok>
SCREEN=<ScreenName>          # e.g. ShortsEditorWithSound / ShareScreen / PostPage
VERSION=<app-version>        # e.g. 21.37.42 / 447.0.0.55.81 / 46.9.3
DEST="tests/Fixtures/$PLATFORM/$VERSION/$SCREEN"
mkdir -p "$DEST"

"$ADB" -s "$SERIAL" exec-out uiautomator dump /dev/tty > "$DEST/hierarchy.xml"
"$ADB" -s "$SERIAL" shell dumpsys activity activities \
  | grep -E "topResumedActivity|ResumedActivity" > "$DEST/activity.txt"
```

`tools/record-fixture.ps1` automates the same two captures, but **only for YouTube today** — it is
still hard-coded to read YouTube's `versionName` via `dumpsys package com.google.android.youtube`
and was never extended with a `-Package` parameter, so Instagram's and TikTok's fixtures (and any
future platform's) are recorded with the raw `adb` commands above or the app's own diagnostics page
(`docs/diagnostics.md`) instead.

Notes:

- `uiautomator dump` fails with `ERROR: could not get idle state.` while a video preview animates
  (the trim screen, the editor). Tap the preview first (it pauses playback) and re-run the dump.
- Do **not** commit a screenshot alongside the fixture — screenshots show the user's own photos/videos
  and channel and are git-ignored on purpose (see `.gitignore`). `hierarchy.xml` and `activity.txt` are
  the only inputs the automation and its tests read.
- If you're capturing a *variant* of an existing screen (typed text, a tapped row, an adjusted
  slider), name the folder descriptively (`SoundSearchTyped`, `SoundResultTapped`,
  `VolumeSheetAdjusted`) — these map to their *base* screen in
  `ScreenDetectionFixtureTests.FixtureToScreen`, they don't get their own catalog entry.

## 2. Find the ids/descriptions you need

```bash
grep -o 'resource-id="[^"]*"' "$DEST/hierarchy.xml" | sort -u
grep -o 'content-desc="[^"]*"' "$DEST/hierarchy.xml" | sort -u
```

Prefer, in order: a stable `resource-id` &gt; a stable `content-desc` &gt; a `text` that won't change
per-locale &gt; a `className`+`index`/`nafRowIndex` (last resort, for NAF rows with no id/desc at all —
see `details.addDescriptionRow` in the JSON for the pattern, and the "stacked layers" note below for
when a screen needs a `layerRootResourceId`).

## 3. Edit the catalog

Selector shape (`SelectorStrategy` in `AtomikSocialFlow.Platforms.Android.Selectors`):

```json
"editor.soundAdded": {
  "strategies": [ { "resourceId": "sound_button_title", "textRegex": "^(?!Add sound$).+$" } ]
}
```

Every non-null field on one strategy object is ANDed together (a superset of the single-field
examples in `docs/plan/03-domain-and-interfaces.md` §5) — combine `resourceId` + `text`/`textRegex` to
disambiguate a control by its *current value*, or `resourceId` + `index` to pick the Nth match (0-based)
when several nodes share an id (the volume sheet's two `track_gain` labels, for example).

Screen shape (`ScreenDefinition`):

```json
"ShortsEditorWithSound": {
  "activityRegex": ".*CreationModesActivity$",
  "requiredSelectors": [ "editor.addSoundButton", "editor.nextButton", "editor.soundAdded" ],
  "forbiddenSelectors": [ "editor.soundNotAdded" ],
  "anySelectors": [ "editor.volumeButton" ],
  "correspondingState": "MusicSelection"
}
```

- `requiredSelectors` must **all** resolve or the screen scores 0.
- `forbiddenSelectors` must **all** be absent or the screen scores 0 (use this to rule out a sibling
  screen that shares most of the same selectors — e.g. "sound added" vs. "sound not added").
- `anySelectors` contribute proportional confidence (0.1 max) — use for screens that don't need a hard
  disambiguator.
- If the screen can appear stacked under (or over) another screen in the same dump (survey S4 — the
  sound picker's browse/search layers, the volume sheet), set `layerRootResourceId` to that layer's own
  root node id, and `layerPriority` (higher wins) relative to any *other* screen that shares a
  simultaneously-present layer root. Document *why* in a comment if the priority isn't obvious.
- A control that must never be tapped (Upload/Publish/Post/Share, "Your Story", ...) is
  `"forbidden": true` on the *selector*, not the screen — `UiDriver` refuses to act on it regardless
  of which screen resolved it. A platform's own draft control (e.g. `details.saveDraftButton`,
  `share.saveDraftButton`, `post.draftsButton`) is a documented exception: it stays **not**
  `forbidden` so `SaveDraftAsync` alone can tap it (FR-13, `docs/architecture.md` §7) — it must
  resolve by an exact id/text strategy only (never `index`/bounds/proximity), and a fixture test must
  prove it never resolves to the same node as the forbidden publish control beside it.
- `"releaseControl": true` marks the one `forbidden` selector a verified scheduled release may tap
  (YouTube's `details.uploadButton`, FR-20, `docs/plan/12` §3). The loader accepts it only on a `forbidden`
  selector whose strategies are all exact id/text/content-desc matches. Never add it to another selector.
- A system dialog that can appear *instead of* the screen a step normally waits for (e.g. `DraftPrompt`,
  the "Continue your draft video?" alert shown when a prior creation was interrupted — survey S14) is
  just another screen entry: its selectors use the dialog's own resource ids (`android:id/alertTitle`,
  `android:id/button1`/`button2`, not `com.google.android.youtube:id/...`, since it's an Android system
  dialog, not app UI), and the calling code uses `UiDriver.WaitForAnyScreenAsync([Expected, DraftPrompt],
  ...)` instead of `WaitForScreenAsync` so it can branch on which one actually showed. Reach for this
  pattern any time a step needs to tolerate a plausible interstitial rather than treating it as a
  screen-detection failure.
- `correspondingState` must be a real `AtomikSocialFlow.Domain.WorkflowState` member name (parsing is
  case-insensitive but must match exactly otherwise) or omitted entirely.
- `appVersionRange` (top-level) is a comma-separated list of `>=`/`<=`/`>`/`<`/`==` clauses against
  `Version`-style dotted numbers, e.g. `">=19.0"` or `">=19.0,<22.0"`.

## 4. Run the fixture tests

```bash
dotnet build tests/AtomikSocialFlow.Platforms.Android.YouTube.Tests      # or .Instagram.Tests / .TikTok.Tests
dotnet test tests/AtomikSocialFlow.Platforms.Android.YouTube.Tests --no-build
```

Each platform's own `ScreenDetectionFixtureTests` (YouTube: AC-Y1; Instagram/TikTok: their own
equivalents in `docs/traceability.md`) runs every fixture folder under
`tests/Fixtures/<platform>/<version>/` through `ScreenDetector.DetectAll` and asserts the mapped
screen scores &gt;= 0.8 and every other screen scores &lt; 0.5, printing every screen's score on
failure — the fastest way to see exactly which selector needs a
`forbiddenSelectors`/`requiredSelectors` tweak. Each platform's own `<Platform>MusicMatcherTests`/
`<Platform>AudioMixerTests` cover the matcher and slider mechanics against the same fixtures. New
fixtures are picked up automatically (the test enumerates the fixture directory); a new *screen*
needs an entry added to `FixtureToScreen` only if its folder name differs from the catalog screen
name (a `*Typed`/`*Tapped`/`*Adjusted` variant, as above).

## 5. Iterating without rebuilding (override directory)

`AddYouTubeAndroid(services, o => o.SelectorOverrideDirectory = "C:\\path\\to\\dir")` (and the
identically-shaped `AddInstagramAndroid`/`AddTikTokAndroid`) makes a `youtube.selectors.json` (or
`instagram.selectors.json`/`tiktok.selectors.json`) file in that directory replace the embedded
catalog entirely (logged at Information level when used) — useful for trying a selector change
against the live app without a full rebuild. All three platforms can share one override directory
(`CompositionRoot` wires all three to `AppDataPaths.SelectorsDirectory`), since each loader only
ever looks for its own file name in it. Once a change works, fold it back into
`src/AtomikSocialFlow.Platforms.Android.<Platform>/Selectors/<platform>.selectors.json` and delete
the override; the override is a debugging aid, not a shipped configuration surface.

## 6. PR checklist

- [ ] New/changed fixture under `tests/Fixtures/<platform>/<version>/<Screen>/` (`hierarchy.xml` +
      `activity.txt` only — no screenshot).
- [ ] Catalog change explained: which selector/screen, why (link the survey finding or describe the
      UI change).
- [ ] `dotnet test tests/AtomikSocialFlow.Platforms.Android.<Platform>.Tests` green, including
      `ScreenDetectionFixtureTests` and `PublishSafetyReflectionTests`.
- [ ] Any newly-forbidden or newly-un-forbidden selector called out explicitly (this is the one kind
      of change that needs a second pair of eyes — publish safety depends on it).
- [ ] `dotnet format AtomikSocialFlow.slnx --verify-no-changes` passes.
