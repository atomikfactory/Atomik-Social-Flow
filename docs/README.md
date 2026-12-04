# Documentation index

## Design plan (`docs/plan/`)

The original design contract the codebase was built against. Agents and contributors treat it
as authoritative baseline; where the as-built docs below note a difference from the plan, that
note — not a silent edit of the plan itself — is how the discrepancy is recorded.

- [`01-requirements-and-risks.md`](plan/01-requirements-and-risks.md) — functional and
  non-functional requirements, out-of-scope list, technical risks and mitigations.
- [`02-architecture.md`](plan/02-architecture.md) — layering, solution layout, technology
  choices, key runtime components, data locations, publish-safety architecture.
- [`03-domain-and-interfaces.md`](plan/03-domain-and-interfaces.md) — domain model, workflow
  state machine, platform and ADB interfaces, selector JSON format.
- [`04-acceptance-criteria.md`](plan/04-acceptance-criteria.md) — Given/When/Then acceptance
  criteria, grouped by area (device, video, catalog, audio/metadata, workflow, transfer,
  YouTube automation, diagnostics, quality gates).
- [`05-test-plan.md`](plan/05-test-plan.md) — TDD rule, shared test doubles, unit tests by
  project, integration and hardware test plans, coverage gates.
- [`06-agents-and-roadmap.md`](plan/06-agents-and-roadmap.md) — agent task breakdown,
  dependencies, phased roadmap, open-source considerations.
- [`07-youtube-ui-survey.md`](plan/07-youtube-ui-survey.md) — the Phase 13 hardware UI survey
  findings (screen catalogue, navigation path, edge cases) that seeded the YouTube selector
  catalog and fixtures.
- [`08-ui-redesign.md`](plan/08-ui-redesign.md) — proposed redesign of the WinUI shell and the
  Main/Settings/Diagnostics pages (guided step flow, video preview, catalog editor, resolved adb
  path), implemented 2026-09-22 (top navigation, synthwave palette, catalog page).
- [`09-tiktok-instagram.md`](plan/09-tiktok-instagram.md) — Phase 14 UI survey findings for
  Instagram Reels and TikTok, the capability/entry-strategy decisions, the multi-platform batch
  run and Save-as-draft (FR-13) and always-private-visibility (FR-14) rule changes, and the
  per-platform work packages; implementation started 2026-09-22 (evening).

## Operational docs

Guides referenced from the plan and from `README.md`, describing the app as actually built:

- [`architecture.md`](architecture.md) — as-built layering, the workflow engine and state
  machine, platform/ADB abstractions, selector catalog and screen detection, publish-safety
  (including FR-13 drafts and FR-14 visibility), and the data flow of a "Prepare Short" run;
  also notes where the code and the original plan differ.
- [`adb-setup.md`](adb-setup.md) — installing Android SDK Platform Tools and locating
  `adb.exe`.
- [`android-setup.md`](android-setup.md) — enabling developer options and authorizing USB
  debugging on the phone.
- [`youtube-automation.md`](youtube-automation.md) — how the YouTube automation works, screen
  by screen.
- [`instagram-automation.md`](instagram-automation.md) — how the Instagram Reels automation
  works, screen by screen.
- [`tiktok-automation.md`](tiktok-automation.md) — how the TikTok automation works, screen by
  screen.
- [`adding-a-platform.md`](adding-a-platform.md) — worked examples of the two shipped platform
  plug-ins (Instagram, TikTok) as a walkthrough of the extension points for a future one.
- [`updating-selectors.md`](updating-selectors.md) — recovering from a UI change on any of the
  three platforms: recording a fixture and editing the selector catalog.
- [`diagnostics.md`](diagnostics.md) — the diagnostics page, the automatic failure bundle, and
  redacting a bundle before sharing it.
- [`configuration.md`](configuration.md) — `settings.json` fields and the full
  `%LOCALAPPDATA%\AtomikSocialFlow\` data folder layout.
- [`hardware-test-log.md`](hardware-test-log.md) — dated log of hardware test runs (device,
  Android build, app versions, results, root causes and fixes for anything that failed).
- [`traceability.md`](traceability.md) — acceptance-criteria-to-test traceability matrix, per
  `docs/plan/06-agents-and-roadmap.md`'s QA agent scope.

## Tools

- [`../tools/record-fixture.ps1`](../tools/record-fixture.ps1) — records a YouTube UI fixture
  (`hierarchy.xml`, `screenshot.png`, `activity.txt`) from a real device from the command line,
  without building or running the app. See `updating-selectors.md` and `diagnostics.md`.
- [`../tools/build-installer.ps1`](../tools/build-installer.ps1) — publishes the app and compiles
  [`../installer/AtomikSocialFlow.iss`](../installer/AtomikSocialFlow.iss) into the Windows
  installer plus a portable zip and checksums. See `installing.md`.
- [`../tools/test-installer.ps1`](../tools/test-installer.ps1) — silent install / upgrade /
  uninstall smoke test of a built installer, as run by the release workflow.

## Where things live

- Root-level open-source files (`LICENSE`, `README.md`, `CONTRIBUTING.md`, `SECURITY.md`,
  `CODE_OF_CONDUCT.md`, `CHANGELOG.md`) and CI/issue/PR templates under `.github/` are
  documentation-adjacent but live at the repository root, not under `docs/`.
- Source code documentation (XML doc comments) lives alongside the code in `src/`.
