# Atomik Social Flow

A local-only Windows 11 desktop application (C# / .NET 10 / WinUI 3) that drives the
**native YouTube, Instagram, and TikTok Android apps** over **ADB** to prepare a short video —
video, a track picked from a local music catalog, an audio mix, a title/caption and (on YouTube)
a description — and stops at each platform's own **review screen**. You publish it yourself, on
the phone; the app can optionally save a draft for you instead (see "Safety statement" below), but
it never presses Publish/Upload/Post/Share, with one opt-in exception: a YouTube release you schedule
yourself (see "Safety statement").

## Status

YouTube's end-to-end flow (device connect -> video transfer -> open YouTube -> Shorts creator ->
video selection -> music search/selection -> audio mix -> title/description -> Private visibility
-> ready for review) has passed multiple real, unassisted runs on hardware: a **Google Pixel 8,
Android 17 (SDK 37), YouTube 21.37.42-21.37.47**, see `docs/hardware-test-log.md` for the full run
log (including every issue those runs uncovered and how it was fixed). **Instagram and TikTok are
now implemented** — a full `IMobilePlatformAutomation` each, covered by unit and fixture tests
against recorded UI dumps — but neither has yet had an end-to-end hardware run; see
`docs/instagram-automation.md`/`docs/tiktok-automation.md` "Hardware status" for exactly what that
means and what's still open. Unit and fixture tests cover the Domain, Application, ADB, and all
three platform-automation layers; the full non-hardware suite runs in CI.

Read this status carefully before trusting a claim in this README:

- **Hardware-verified** means it has actually run against a real phone and a human confirmed the
  result on the device screen (`docs/hardware-test-log.md`).
- **Unit/fixture-tested** means it is covered by `dotnet test` against fakes and recorded UI
  dumps, but has not necessarily been re-confirmed against the live app since.

A second device (Pixel 11) and a wider range of app versions/locales/DPIs have not yet been
validated for any of the three platforms — see Roadmap below. A **multi-platform batch run**
(prepare the same video for several platforms in one push) is implemented and unit-tested at the
`PrepareBatchWorkflow` engine level (`docs/architecture.md` §3) but **not yet wired into the UI** —
today's Prepare page picks exactly one platform at a time.

## Safety statement

**Atomik Social Flow never publishes anything immediately.** The workflow automates preparation and
stops at the review screen, where the platform's own Publish/Upload/Post/Share button is visible but
is not tapped. The only exception is a **scheduled YouTube release**, off by default: when you pick a
date and time, the app sets YouTube's own schedule, reads it back twice, and only then taps "Upload
Short" once. The Short stays non-public until that time, which must be at least 15 minutes away. If
anything does not match, the app pauses and taps nothing (`docs/plan/12`; not yet verified on a phone).

Everything else is guarded:

- The platform automation interface (`IMobilePlatformAutomation`) has no publish, post,
  submit, or upload method.
- Any UI element recognized as a publish/upload/post/share control is tagged `forbidden` in the
  selector catalog; `UiDriver` throws before any ADB call is made. Only YouTube's upload button can be
  tapped, and only with a single-use authorization issued from the verified schedule.
- The workflow state machine has no automated transition into the "published" state — it can
  only be recorded after the fact, by the user, as an informational note.
- A reflection test fails the build if any new public name in the automation assemblies looks
  like a publish action.

You can additionally choose **"Save as draft"** as the run's finish instead of stopping at the
review screen: once the review screen is confirmed, the automation taps the platform's own
Save-draft control (a different, specifically-verified control next to the publish button) and
stops once the app has left its creation flow. **Saving a draft is not publishing** — nothing is
shared, posted, or made visible to anyone; it is the same "come back and finish later" control the
app itself already offers, just tapped for you after everything else is filled in. And by default,
every platform that restricts visibility (YouTube today) is automatically set to its **most private
option** ("Private") and read back before the run will report ready — a safety net so that even a
mistaken manual Publish afterwards would go out private, not public. TikTok is a deliberate
exception (user decision 2026-09-28): it keeps its default "Everyone" and is never touched by this
safety net. See `docs/architecture.md` §7 (and `docs/plan/02-architecture.md` §6, the original design
contract) for the full publish-safety architecture, the FR-13/FR-14 additions, and the tests that
enforce all of it.

## Not affiliated

Atomik Social Flow is an independent, unofficial tool. It is **not affiliated with, endorsed
by, or sponsored by Google, YouTube, Meta, Instagram, TikTok, or ByteDance**. All product
names, logos, and brands are property of their respective owners. The tool automates your own
device and your own account through each app's ordinary UI; you are responsible for complying
with the terms of service of any platform you use it with.

## What works today

- **Three platforms**: YouTube Shorts (hardware-verified), Instagram Reels and TikTok (unit- and
  fixture-tested, hardware verification pending) — pick one on the Prepare page's platform picker;
  each has its own capabilities, video constraints, and text-field limits
  (`docs/youtube-automation.md`, `docs/instagram-automation.md`, `docs/tiktok-automation.md`).
- **Device detection** over USB via ADB: connected/disconnected/unauthorized/offline states,
  model and Android version, multiple-device selection (`docs/adb-setup.md`,
  `docs/android-setup.md`).
- **Video validation and transfer**: one video at a time by drag-and-drop or file picker,
  validated against the selected platform's own rules (container, duration, size, orientation)
  without ever modifying the source file; pushed to the device, scanned into MediaStore, and
  verified.
- **A local, extensible music catalog** (Artist + Title, aliases, platform IDs reserved for
  later), searched in each platform's own native audio picker and matched by a deterministic,
  diacritics/punctuation-normalizing scorer (TikTok's search results are not machine-readable, so
  matching there is limited to the sound sheet's own Favorites/Recent/For You tabs).
- **Manual fallback, by design, not as an afterthought**:
  - if no catalog track matches confidently (or two match too closely), the run **pauses**
    showing the exact expected `"Artist - Title"` and waits for a Continue;
  - if the audio-mix sliders can't be read back after being set, the run **pauses** showing the
    exact target percentages rather than ever reporting an unverified mix as applied;
  - if a title/caption/description can't be entered or verified (e.g. non-ASCII text `input text`
    can't deliver reliably), the run **pauses** naming the field, instead of failing the whole
    workflow or silently leaving it wrong;
  - an interrupted prior session can leave YouTube showing "Continue your draft video?" (or one of
    two other dirty-phone action sheets discovered since) — the automation stops and asks you,
    rather than guessing whether to discard your draft;
  - if a platform's most-private visibility option can't be confirmed, the run **pauses** instead
    of ever reporting ready for review (see "Safety statement" above).
- **Configurable audio mix** (default 100 % original / 30 % added music), applied through each
  platform's native volume controls and verified by reading them back (by a text label on YouTube
  and Instagram, by a screenshot pixel scan on TikTok, whose sliders expose no readable value at
  all).
- **Title/caption and description entry** with each platform's own limits enforced (YouTube 100 /
  5000 characters; Instagram 2,200; TikTok 4,000) and read back from the field to confirm an exact
  match.
- **Always-private-by-default visibility** on platforms that offer the choice (YouTube, TikTok):
  set and read back before the run will report ready, so a mistaken Publish afterwards goes out
  private, never public.
- **An optional "Save as draft" finish**: instead of stopping at the review screen, the run can tap
  the platform's own Save-draft control and confirm the app left its creation flow — still never
  publishing (see "Safety statement" above).
- **A guided "Prepare Short" workflow**: a step list, an ACTION REQUIRED panel with
  Continue/Cancel for every pause above, cancel at any point (kills the ADB operation, leaves
  the device untouched), and resume after an app restart from the last persisted state.
- **A diagnostics page** (screenshot, UI dump + element list, current activity, test tap/swipe/
  text, launch YouTube, record a fixture, test transfer) and **automatic failure-bundle
  capture** on any automation error — see `docs/diagnostics.md`.

## Prerequisites

- Windows 11.
- .NET 10 SDK, pinned in `global.json` (10.0.400).
- Android SDK Platform Tools (`adb`) — see `docs/adb-setup.md`.
- An Android phone with USB debugging enabled and authorized for this PC, kept unlocked/awake
  during a run (the app never unlocks it for you) — see `docs/android-setup.md`.

## Quick start

```powershell
git clone <repository-url>
cd atomik-social-flow
dotnet build AtomikSocialFlow.slnx
dotnet test AtomikSocialFlow.slnx --no-build
```

`dotnet test` runs on Microsoft.Testing.Platform (opted into this repo via `global.json`) and
excludes hardware tests by default (they require `ASF_HARDWARE=1` and a connected device — see
`CONTRIBUTING.md`). A third, UI-automation suite drives the *built* app end to end (device,
preview, catalog, Prepare, and optionally the whole run to the review screen on the phone); it is
opt-in too (`ASF_UI=1`, see `docs/testing.md` "UI end-to-end tests"). Building before testing (rather than letting `dotnet test` implicitly build)
avoids a known MTP quirk where `dotnet test` alone can silently run stale test binaries; see
`CONTRIBUTING.md` for details.

To launch the app itself, with a phone connected and authorized:

```powershell
dotnet run --project src/AtomikSocialFlow.App
```

(or run the built executable directly: `src/AtomikSocialFlow.App/bin/Debug/net10.0-windows10.0.19041.0/win-x64/AtomikSocialFlow.App.exe` after a build). It is an unpackaged, self-contained
win-x64 app.

## Installing

Each GitHub release ships a Windows installer, `AtomikSocialFlow-<version>-win-x64-Setup.exe`
(per-user by default, no admin rights, no prerequisites — .NET and the Windows App SDK are
bundled), a portable zip of the same files, and `SHA256SUMS.txt`. The installer is not
code-signed yet, so expect a SmartScreen prompt on first run. `adb` is **not** bundled; install
Android SDK Platform Tools separately (`docs/adb-setup.md`). Upgrades replace the previous
version in place and never touch your data folder; uninstalling asks before deleting it. Full
guide, unattended flags, and how to build the installer yourself with
`tools/build-installer.ps1`: [`docs/installing.md`](docs/installing.md).

## Settings

Everything is local; there is no account and no cloud config. `settings.json` (adb path
override, default audio mix, last-used device, per-platform video-constraint overrides), the
music catalog, workflow resume state, logs, and diagnostics bundles all live under
`%LOCALAPPDATA%\AtomikSocialFlow\`. Full field-by-field reference: `docs/configuration.md`.

## Screenshots

Taken by the UI end-to-end test (`ASF_UI_SCREENSHOTS`), so they always match the shipped build.

| Prepare: phone and video steps | Prepare: music, mix and metadata |
|---|---|
| ![Prepare page, video selected](docs/images/prepare-video.png) | ![Prepare page, steps 3 to 5](docs/images/prepare-steps.png) |

| Music catalog | Settings |
|---|---|
| ![Music catalog page](docs/images/catalog.png) | ![Settings page](docs/images/settings.png) |

| A completed run |
|---|
| ![Prepare page after a completed run: every step done, "Ready for review"](docs/images/prepare-completed.png) |

Phone screenshots from diagnostics bundles are never posted here; see `docs/diagnostics.md`.

## Repository layout

```
AtomikSocialFlow.slnx            solution file (new .slnx format)
Directory.Build.props            shared build settings: net10.0, nullable, warnings-as-errors
Directory.Packages.props         central package versions
global.json                      pinned .NET SDK version
.editorconfig  .gitignore  .gitattributes
LICENSE  README.md  CONTRIBUTING.md  SECURITY.md  CODE_OF_CONDUCT.md  CHANGELOG.md
.github/ISSUE_TEMPLATE/          bug report, YouTube-UI-changed report
src/
  AtomikSocialFlow.Domain/                     entities, value objects, workflow state machine
  AtomikSocialFlow.Application/                use cases, workflow engine, ports
  AtomikSocialFlow.Infrastructure/             persistence, media probe, logging, diagnostics
  AtomikSocialFlow.Infrastructure.Adb/         ADB client, process runner, UI-hierarchy parser
  AtomikSocialFlow.Platforms.Android/          generic Android automation (UiDriver, selectors)
  AtomikSocialFlow.Platforms.Android.YouTube/  YouTube screens, selectors, music matcher, mixer
  AtomikSocialFlow.Platforms.Android.Instagram/ Instagram Reels screens, selectors, matcher, mixer
  AtomikSocialFlow.Platforms.Android.TikTok/   TikTok screens, selectors, matcher, mixer
  AtomikSocialFlow.Presentation/                ViewModels (no WinUI references)
  AtomikSocialFlow.App/                        WinUI 3 app, unpackaged, self-contained win-x64
installer/
  AtomikSocialFlow.iss      Inno Setup script for the Windows installer (docs/installing.md)
tests/
  AtomikSocialFlow.Testing/                    shared fakes and fixture loader
  AtomikSocialFlow.<Project>.Tests/             one test project per src project
  AtomikSocialFlow.Integration.Tests/          real adb.exe, no device required
  AtomikSocialFlow.Hardware.Tests/             [Category=Hardware], needs a real device
  Fixtures/youtube/<app-version>/<Screen>/     recorded UI dumps used by fixture tests
  Fixtures/instagram/<app-version>/<Screen>/   same, Instagram Reels
  Fixtures/tiktok/<app-version>/<Screen>/      same, TikTok
docs/
  plan/            the original design contract (requirements, architecture, domain, acceptance
                    criteria, test plan, roadmap)
  architecture.md           layering, workflow engine, publish-safety, data flow (as-built)
  adb-setup.md              installing and locating adb
  android-setup.md          enabling and authorizing USB debugging on the phone
  youtube-automation.md     how the YouTube automation works, screen by screen
  instagram-automation.md   how the Instagram Reels automation works, screen by screen
  tiktok-automation.md      how the TikTok automation works, screen by screen
  adding-a-platform.md      worked examples of adding a platform (Instagram, TikTok)
  updating-selectors.md     recovering from a UI change on any of the three platforms
  diagnostics.md            reading and sharing a diagnostics bundle
  configuration.md          settings.json fields and the data folder layout
  installing.md             installer, portable zip, upgrade/uninstall, building the installer
  hardware-test-log.md      dated log of real end-to-end hardware runs
  traceability.md           acceptance-criteria-to-test traceability matrix
tools/
  record-fixture.ps1        contributor-facing fixture capture, no app build required (YouTube only)
  build-installer.ps1       publish + Inno Setup compile + portable zip (release artifacts)
  test-installer.ps1        silent install / upgrade / uninstall smoke test of a built installer
```

## Documentation

- [`docs/README.md`](docs/README.md) — full index of the docs folder.
- [`docs/architecture.md`](docs/architecture.md) — layering, the workflow engine and state
  machine, platform/ADB abstractions, selector catalog and screen detection, publish-safety
  (including drafts and visibility), and the data flow of a "Prepare Short" run.
- [`docs/installing.md`](docs/installing.md) — installing, upgrading, and uninstalling the app;
  building the installer.
- [`docs/adb-setup.md`](docs/adb-setup.md) — installing and locating `adb`.
- [`docs/android-setup.md`](docs/android-setup.md) — enabling and authorizing USB debugging.
- [`docs/youtube-automation.md`](docs/youtube-automation.md) — how the YouTube automation
  works, screen by screen.
- [`docs/instagram-automation.md`](docs/instagram-automation.md) — how the Instagram Reels
  automation works, screen by screen.
- [`docs/tiktok-automation.md`](docs/tiktok-automation.md) — how the TikTok automation works,
  screen by screen.
- [`docs/adding-a-platform.md`](docs/adding-a-platform.md) — worked examples of the two shipped
  platform plug-ins (Instagram, TikTok), for adding a future one without touching core code.
- [`docs/updating-selectors.md`](docs/updating-selectors.md) — recovering from a UI change on
  any of the three platforms by editing its selector catalog.
- [`docs/diagnostics.md`](docs/diagnostics.md) — reading and sharing a diagnostics bundle.
- [`docs/configuration.md`](docs/configuration.md) — `settings.json` fields and the data
  folder layout.
- [`docs/hardware-test-log.md`](docs/hardware-test-log.md) — dated log of real hardware runs.
- [`docs/traceability.md`](docs/traceability.md) — acceptance-criteria-to-test traceability
  matrix.

See also the full plan set under `docs/plan/`: requirements and risks, architecture, domain
and interfaces, acceptance criteria, test plan, and the agent/roadmap breakdown — treated as
the design contract the codebase is built against.

## Roadmap

- Run Instagram's and TikTok's automations against real hardware and record the results in
  `docs/hardware-test-log.md`, the same way YouTube's were validated — both are unit- and
  fixture-tested only today (`docs/instagram-automation.md`/`docs/tiktok-automation.md` "Hardware
  status"); implement the dirty-phone recovery Instagram's automation is currently missing
  (`docs/instagram-automation.md` "Recovery from a dirty phone").
- Wire the multi-platform batch run into the UI: `PrepareBatchWorkflow` (prepare the same video
  for several platforms in one push, pausing per platform or saving a draft on each) is
  implemented and unit-tested at the Application layer, but the Prepare page still picks exactly
  one platform at a time (`docs/architecture.md` §3/§10, `docs/traceability.md` AC-P3/AC-P4).
- Validate the full flow on a second device (**Pixel 11**) and a wider range of
  locale/DPI/dark-vs-light-mode combinations; re-derive the hard-coded preview-tap fallback
  point for its resolution (see `docs/youtube-automation.md`); TikTok's obfuscated resource ids
  make English locale effectively required today (`docs/tiktok-automation.md`).
- Confirm Instagram's visibility/audience control (if any exists) once the screen past its "Next"
  button is surveyed by hand (open question I-Q1, `docs/instagram-automation.md`).
- MSIX packaging (and possibly Store distribution) once the unpackaged self-contained build has
  had more real-world mileage; today the Inno Setup installer (`docs/installing.md`) covers
  end-user installs. Code-sign the installer once the project has a certificate, and trim the
  unused Windows App SDK machine-learning payload from the publish output.

## Privacy

Atomik Social Flow is local-only. There is no cloud sync, no account, and no telemetry.
Settings, the music catalog, logs, and workflow state are stored under
`%LOCALAPPDATA%\AtomikSocialFlow\`. When something goes wrong, the app can write a diagnostics
bundle (screenshot, UI hierarchy, current activity, ADB output, workflow state) to help debug
it — **these bundles contain screenshots taken from your phone** and may show your account
name, video thumbnails, or other on-screen content. Do not attach a diagnostics bundle to a
public issue without reviewing and redacting it first (see `SECURITY.md` and
`docs/diagnostics.md`).

## License

GPL-3.0-or-later. See [`LICENSE`](LICENSE) for the full text.
