# 11 — TikTok 47.1.3 sound search, and a failed music step no longer stops the run (2026-09-28)

## Field report

Run `d683f11f` on the Pixel 11 (2026-09-28 09:17 and 09:21, batch YouTube then TikTok): YouTube reached its review
screen; TikTok failed twice at `MusicSelection` with "Selector 'sound.searchButton' did not resolve against the current
screen" (diagnostics `20260928-151731-MusicSelection`, `20260928-152153-MusicSelection`). TikTok auto-updated from
46.9.3 to **47.1.3** on 2026-09-25.

User request, same day: fix the TikTok search, and "for the searching for music and music selected, if that step
failed, it should not stop the workflow and move to the next step => entering caption". Do not change the YouTube
workflow and do not run YouTube tests.

## Findings (orchestrator survey on the phone, 47.1.3, fixtures in `tests/Fixtures/tiktok/47.1.3`)

| # | Finding | Fix |
|---|---------|-----|
| M1 | The sound sheet's search icon lost its `content-desc="Search"` (46.9.3: `c5a` + "Search"; 47.1.3: `c5k`, no text, no description). It is the only clickable `ImageView` at the right end of the tab row (Hot / For You / Favorites / Recent). | Keep `contentDesc=Search`; add an id-free fallback that finds the clickable ImageView right of the last tab, vertically inside the tab row. Never rely on the obfuscated id alone. |
| M2 | The search screen's EditText id changed (`ht8` → `hvc`), so `SoundSearch` / `SoundSearchResults` detection would have failed next. The screen has exactly one EditText, inside `ChooseMusicActivity`. | Id-free strategies (`className=android.widget.EditText`, with the existing text / textRegex clauses), still scoped by the activity regex. |
| M3 | Opening the sound sheet made TikTok apply a sound by itself ("Drive", first For You row, shown as "Current sound: Drive" on the search screen). Leaving the sheet without deselecting it would ship the wrong music. | The music-exit path deselects the selected row before closing the sheet (T6 toggle). |
| M4 | Unchanged in 47.1.3: `tv_top_text`, `vertical_item_music_new_rl`, `volume_click_view`, `volume_layout`, `tv_music_select_name`, `tv_search_action`, "Done", 2 SeekBars, search result row layout (215 px FrameLayouts under the "Videos with related sounds" carousel). | Fixture-test them on 47.1.3. The post page was not surveyed (the classifier blocked a manual tap on Next); the guarded hardware run covers it. |
| M5 | A failed music step ended the whole run (and, in a batch, the platform), although the caption and visibility steps do not depend on music. | Engine: music failure → leave the picker → skip audio mix → caption, with a visible warning. |

## Decisions (defaults, per "plan first but do not stall")

- D1. Only a **failed** music step continues (automation error, selector miss, timeout, crash). *Not found* and
  *ambiguous* keep today's ACTION REQUIRED pause, where the user picks the sound in the open picker. A
  "Continue without music" button on that pause is a possible follow-up.
- D2. Lock, lost device and cancel keep today's behaviour (pause on UnlockDevice / fail / cancel); they never skip music.
- D3. A skipped music step also skips the audio mix (there is no added music to balance) and goes to `MetadataEntry`
  through a new trigger `WorkflowTrigger.MusicSkipped` (`MusicSelection → MetadataEntry`).
- D4. The engine still captures a diagnostics bundle for the music failure, and the run records a warning:
  "Music not added on TikTok: <error>. Add "<track>" on the phone before publishing." The review/summary shows it.
- D5. The platform leaves its picker through `IMobilePlatformAutomation.LeaveMusicPickerAsync` (default
  `Unsupported`). TikTok and Instagram implement it; **YouTube does not** (unchanged: a YouTube music failure still
  fails the run). If leaving the picker fails, the run fails with the original music error, as before.

- D6 (user, same day, overrides FR-14 for TikTok only): "for tiktok, skip the 'only you can view this post' for
  'who can view this post', keep the default to everyone". TikTok no longer opens the Who-can-view sheet or taps
  "Only you"; `TikTokCapabilities.RestrictsVisibility` is false. YouTube (Private) and Instagram (Close Friends)
  are unchanged.

## Contract (orchestrator, already in the tree)

- `IMobilePlatformAutomation.LeaveMusicPickerAsync(session, ct)` → `Result<MusicPickerExit>`, default interface
  implementation returns `MusicPickerExit.Unsupported`.
- `MusicPickerExit`: `BackInEditor` | `BackInEditorWithSound(string SoundLabel)` | `Unsupported`.

## Work packages

- **A-TT** (M1–M4 + TikTok `LeaveMusicPickerAsync`): TikTok project, its tests, 47.1.3 fixtures, docs/tiktok-automation.md.
- **A-ENG** (M5, D1–D4): Domain trigger + state table, engine skip path, warnings surfaced through `WorkflowProgress`,
  `PrepareShortWorkflow`, `PrepareBatchWorkflow` and `WorkflowViewModel`; Domain/Application/Presentation tests.
- **A-IG** (D5): Instagram `LeaveMusicPickerAsync` from its audio picker screens back to the editor, fixture-tested.
- **Orchestrator**: contract, merge, the three verification gates, the TikTok hardware run on the Pixel 11 (no YouTube).
