# 08 — UI redesign proposal

Status: **validated and implemented 2026-09-22** (phases U1–U6; see §10 for the decisions and `CHANGELOG.md` for what shipped). Deviations from the proposal: no Mica (gradient background instead, per Q2), the "Test adb" button was dropped (resolved path + Check again cover the need), and the video-constraints override stays settings-file only. It follows the
project's rule that the user validates a plan before code is written (`06-agents-and-roadmap.md`),
and it is scoped to the WinUI shell and the three pages. No change to the Domain, Application,
Platforms, or ADB layers is proposed here.

## 1. Why

The first end-user install (2026-09-22, via the installer) produced this feedback: "the UI is
terrible, I want something more modern overall", "can't see any preview of the video", "Add Track
popup does not work", "Device not connected". The last two turned out to be bugs (background-thread
mutations of bound state; the `track-devices` stream parser) and are fixed separately, together
with a first video preview. What remains is that the Main page is a flat grid of grey cards with
no hierarchy, no guidance on the order of steps, no visual feedback, no icons, and a default
window with a plain left pane. It does not look or feel like a Windows 11 app.

## 2. Goals and non-goals

Goals:

- Look native on Windows 11: Fluent design, Mica backdrop, Segoe Fluent Icons, WinUI 3 controls
  used the way the platform guidelines intend, light and dark themes, sensible at 1100×900 and
  when maximized.
- Make the happy path obvious: connect → drop video → pick track → set mix → write title →
  Prepare. The user should always see which step they are on and what is blocking the next one.
- Show the artefacts the user is working with (video preview, chosen track, mix, character
  counters), not only text summaries.
- Make errors and manual-action prompts impossible to miss and unambiguous about what to do.
- Keep the publish-safety statement visible: the UI states it stops at the review screen.

Non-goals:

- No new automation behaviour; no Instagram/TikTok UI; no batch/queue features.
- No change to `Presentation` public surface beyond what the new views need (listed in §5);
  view models remain WinUI-free and unit-tested as today.
- No MSIX/Store work, no localization framework yet (strings stay in XAML/C# for now, English;
  see open question Q4).

## 3. Shell (MainWindow)

- **Mica backdrop** (`MicaBackdrop`), custom title bar (`ExtendsContentIntoTitleBar`) with the app
  name and, at the right, a **device status pill** (icon + "Pixel 8 · Android 17" / "No device" /
  "Authorize on phone"), always visible on every page.
- `NavigationView` in **Top** mode (three destinations only: *Prepare*, *Music catalog*,
  *Diagnostics*), with *Settings* on the built-in settings item. Left pane replaced because three
  items do not justify a rail and the current one wastes 320 px.
- Minimum window size 960×720; layout collapses from two columns to one below 1200 px.
- Application icon (`.ico`, also used by the installer and the Start Menu shortcut).

## 4. Pages

### 4.1 Prepare (replaces Main)

A **guided vertical flow** — one card per step, numbered, each with a status glyph (empty circle /
spinner / check / warning) and a one-line summary when collapsed:

1. **Device** — status text, "How to enable USB debugging" link (opens `docs/android-setup.md`),
   device picker only when more than one; when adb is missing, an `InfoBar` (Error) saying so
   with a "Set adb path" button that jumps to Settings (closes the AC-D1 gap).
2. **Video** — a 9:16 drop zone with a dashed border and a large "Drop your Short here or *browse*"
   prompt. Once accepted: the `MediaPlayerElement` preview (compact transport controls, paused on
   first frame), the file name, and a chips row (duration · resolution · portrait/landscape ·
   size). Validation errors under the chips as red text; warnings in amber. "Replace" button.
3. **Music** — the chosen track as a card ("Artist — Title", music note icon) with *Change…*
   opening a `ContentDialog` that hosts the catalog picker (search box filtering on
   artist/title/alias, list, and an *Add new track* form inline at the bottom). Replaces the
   `ComboBox` + `Flyout` pair. Empty catalog state: "No tracks yet — add your first".
4. **Audio mix** — two `Slider`s (original / added music) with live percentage badges, and a
   "Reset to default (100 / 30)" link. Replaces the two `NumberBox`es.
5. **Title & description** — same fields, with a live `N / 100` and `N / 5000` counter that
   turns red at the limit, and a note that non-ASCII text may require the manual fallback.
6. **Prepare** — a sticky **bottom action bar**: primary *Prepare Short* button (disabled until
   steps 1, 2 and 5 are valid, with a tooltip saying what is missing), *Cancel* while running, and
   the safety sentence "Stops at YouTube's review screen; you publish on the phone."

While running, the step list (today's `ListView` of Status + Label) becomes a **progress rail**
inside step 6: each workflow step with its glyph, the current one animated, elapsed time.
The three `InfoBar`s (ACTION REQUIRED, draft prompt, failure) and the success bar keep their
semantics but move into that card, directly under the progress rail, and the ACTION REQUIRED one
gets the expected value in a copyable `TextBox` (read-only) instead of a `TextBlock`.

### 4.2 Music catalog (new page)

The full catalog as a `ListView` with search, multi-select delete, inline edit of artist/title,
and alias management; *Import JSON* / *Export JSON* buttons (the store is already JSON — this is
a file copy through the picker, no new persistence code). Same `ContentDialog` as step 3 for
adding. This is where the "Add track" feature lives properly; step 3 only picks.

### 4.3 Settings

- **adb**: the resolved path (read-only, with "Copy" and "Open folder"), the search order that
  found it, or an Error `InfoBar` "adb.exe not found" with the install steps from
  `docs/adb-setup.md`; the override `TextBox` with *Browse…* (file picker filtered to `adb.exe`)
  and *Test* (runs `adb version`, shows the output).
- **Audio defaults**: the same two sliders as step 4, saved as defaults.
- **Video constraints override** per platform, as today but in an `Expander`.
- **Advanced**: "Discard existing draft on entry" toggle (with the restart-required note), data
  folder path with *Open*, "Reset settings" (confirm dialog).
- **About**: version, license, "Not affiliated" statement, links to docs.

### 4.4 Diagnostics

Keep the content; restyle as a two-pane layout (screenshot left with zoom-to-fit, hierarchy tree
right with search), a command bar on top (Capture, Record fixture, Open bundles folder), and the
redaction warning as an `InfoBar` (Informational) instead of body text.

## 5. Presentation-layer changes needed (all unit-testable, WinUI-free)

- `DeviceViewModel`: `AdbStatus` (Found(path) / NotFound(message)) surfaced from a new
  `IAdbLocator`-backed `Application` port query, so the UI can distinguish "no adb" from "no
  phone" (today both show "No device connected").
- `VideoViewModel`: `HasAsset`, `IsPortrait`, `StatusGlyph`; no behaviour change.
- `MusicViewModel`: `SearchText` + filtered `FilteredTracks`, `UpdateTrackCommand`,
  `ImportCommand`/`ExportCommand` (via `IFilePicker` extensions), selection kept as today.
- `AudioMixViewModel`: `ResetToDefaultCommand`.
- `WorkflowViewModel`: `MissingPrerequisites` (list of strings feeding the Prepare tooltip),
  `ElapsedText`, per-step glyph state; `Steps` items gain an `IsCurrent` flag.
- `SettingsViewModel`: `ResolvedAdbPath`, `TestAdbCommand` (runs `adb version` through
  `IAdbClient`), `BrowseAdbCommand`, `OpenDataFolderCommand`.
- New `MainShellViewModel` exposing the title-bar device pill (delegates to `DeviceViewModel`).

Everything stays on the UI thread's synchronization context (see `UiThreadAffinityTests`);
only `DeviceViewModel` marshals explicitly.

## 6. App-layer work

- Theme resources: one `Styles.xaml` merged dictionary (card style, step header style, chip
  style, dashed drop-zone border, section spacing tokens).
- Converters: `StepStatusToGlyph`, `BoolToOpacity`, `CountToVisibility`.
- Title bar + Mica + icon plumbing in `MainWindow`.
- Pages: `PreparePage`, `CatalogPage`, `SettingsPage`, `DiagnosticsPage`; `MainPage` removed.
- Installer: reference the new `.ico` (`SetupIconFile`, shortcut icon).

## 7. Acceptance criteria (UI)

- AC-UI1 With no adb installed, Prepare step 1 shows the "adb not found" bar with a working link
  to Settings; with adb but no phone, it shows "No device connected" and the USB-debugging link.
- AC-UI2 Dropping a valid portrait video shows the preview within 2 s and the chips row; dropping
  two files or a non-video shows the error text in the drop zone without changing the preview.
- AC-UI3 Adding a track from the picker dialog adds it to the list, selects it, and clears the form;
  blank artist or title shows the validation message inside the dialog.
- AC-UI4 The Prepare button is disabled until device, video and title are valid, and its tooltip
  lists exactly what is missing.
- AC-UI5 Light and dark themes both render every page without unreadable text (manual checklist).
- AC-UI6 No publish/upload/post control anywhere in the UI (the existing reflection test extends to
  the new pages' names).

## 8. Plan of work

| Phase | Scope | Agent | Verification |
| --- | --- | --- | --- |
| U1 | Presentation changes of §5, tests first | A5 | `Presentation.Tests` green, coverage gate |
| U2 | Shell: Mica, title bar, top nav, icon, styles | A5 | Manual checklist, screenshots in README |
| U3 | Prepare page | A5 | AC-UI1..UI4 on hardware (Pixel 8) |
| U4 | Catalog + Settings pages | A5 | AC-UI1, AC-UI3, `SettingsViewModelTests` |
| U5 | Diagnostics restyle | A5 | Manual |
| U6 | Docs (README screenshots, configuration.md, installing.md icon note) + CHANGELOG | A7 | Review |

Estimated at 3–4 agent-days. U1 can start as soon as this plan is validated; U2–U5 depend on U1.

## 9. Open questions for the user

- Q1 Top navigation (proposed) or keep a left rail?
- Q2 Accent colour: follow the Windows accent (proposed) or a fixed brand colour?
- Q3 Should the catalog editor be its own page (proposed) or stay a dialog only?
- Q4 English only for now (proposed), or English + French from the start (the installer already
  ships both)?
- Q5 Any screenshots or apps whose look you want to match?

## 10. Decisions (user, 2026-09-22)

- Q1 **Top navigation.**
- Q2 **Synthwave / 80s palette, super clean UI/UX.** Dark-first: deep navy-to-purple background,
  hot-pink accent (`#FF2A6D`) for the primary action, cyan (`#05D9E8`) for status/success and
  focus, violet (`#7B2FF7`) for secondary emphasis, warm yellow (`#F9F002`) only for warnings.
  Light text `#F5F0FF`, muted `#A89CC8`. Flat cards with thin neon borders, generous spacing,
  no decorative noise; Segoe Fluent Icons; no Mica (a gradient reads better with this palette).
- Q3 **Catalog editor as its own page** (the Prepare step only picks, through a dialog).
- Q4 **English only** for now.
- Q5 No reference apps.
