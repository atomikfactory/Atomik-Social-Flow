# Atomik Social Flow — Requirements analysis and technical risks

Status: planning baseline (2026-09-21). Owner: orchestrator. Implementation agents treat `docs/plan/` as the contract; conflicts are resolved by the orchestrator, never by an agent changing another agent's area.

## 1. Product statement

A local-only Windows 11 desktop application (C# / .NET 10 / WinUI 3) that drives the **native YouTube Android app** over **ADB** to prepare a YouTube Short (video + catalog music + audio mix + title + description) and stops at **ReadyForReview**. The user publishes manually. Instagram and TikTok are future platform plug-ins; only the extension points are built now.

## 2. Functional requirements (FR)

| ID | Requirement | Notes |
|----|-------------|-------|
| FR-01 | Detect an Android device over USB via ADB; show connected/disconnected, model, Android version, authorization status. | Use `adb track-devices` stream when possible, fallback to `adb devices -l` every 2 s. No busy polling. |
| FR-02 | Handle no device, unauthorized device, offline device, multiple devices (user picks one), disconnect mid-workflow. | Multiple devices: selector in UI; a workflow run binds to one serial. |
| FR-03 | Accept one video via drag-and-drop or file picker. | One at a time in v1. |
| FR-04 | Validate video: exists, readable, container/extension, duration, resolution, orientation, aspect ratio, file size. Never modify or re-encode the source. | Rules are per-platform data (`PlatformCapabilities.VideoConstraints`). Some rules are warnings (landscape), some errors (unsupported container, duration above platform max). |
| FR-05 | Local music catalog with Artist + Title; extensible metadata (platform IDs, URLs, aliases, album, notes). | JSON file, schema-versioned, migratable. |
| FR-06 | Enter title and description. | Enforce platform limits (YouTube: title <= 100 chars, description <= 5000 chars). |
| FR-07 | Configurable audio mix, default original 100 % / added music 30 %. | Integers 0–100. |
| FR-08 | "Prepare Short" runs the workflow: transfer -> open YouTube -> Shorts creator -> select video -> music -> audio -> metadata -> ReadyForReview. | |
| FR-09 | Transfer video with ADB, make it visible to MediaStore/YouTube, verify integrity. | Spaces, special chars, large files, cancel, disconnect. |
| FR-10 | Music search in YouTube's native audio picker; auto-select on confident match; otherwise pause with clear instructions and a **Continue** button. | Reliability over automation. |
| FR-11 | Audio mix applied through native controls and **verified**; if unverifiable, pause and ask the user to set values manually. Never report unverified success. | |
| FR-12 | Workflow terminates at ReadyForReview. **No code path presses Publish.** *Amended 2026-12-03 (user decision, plan 12):* exactly one guarded exception, FR-20 — the YouTube scheduled-release path may tap `upload_bottom_button` only with a fresh, single-use `ReleaseAuthorization` issued from a second schedule read-back at least 15 min before the release time. Immediate public publishing stays impossible. | Hard requirement, enforced by architecture and tests (plan 12 §3). |
| FR-13 | *(added 2026-09-22, user decision)* The user may choose **Save as draft** as the run's finish instead of stopping at the review screen: after the review screen is confirmed, the automation taps the platform's own Save-draft control, verifies the platform left the creation flow, and ends in `DraftSaved`. Saving a draft is **not** publishing; FR-12 still holds. | Per platform, behind `PlatformCapabilities.SupportsDrafts`; the default finish stays "stop at review". |
| FR-20 | *(added 2026-12-03, user decision)* **Scheduled release (YouTube only).** The user may pick a release date and time (calendar + time, PC local time zone) for the YouTube draft. The automation converts it to the phone's time zone, sets YouTube's own Schedule option, reads it back twice, and then taps the final Upload Short control itself (YouTube 21.47 has no separate Schedule button, survey S40); the Short stays non-public until the release time. Any doubt before the tap pauses with ACTION REQUIRED and nothing is tapped. Without a date the run behaves as before. | `RunFinish.ScheduleRelease`, `PlatformCapabilities.SupportsScheduledRelease`; docs/plan/12. |
| FR-14 | *(added 2026-09-22, user decision: "keep it private if in doubt"; amended 2026-09-28, plan 11 D6 — TikTok is now exempt, see below)* **Visibility is always set to the platform's most private option** before the review screen is reached, on every platform whose capabilities restrict visibility, as a safety net: if a human (or a bug) ever presses Publish by mistake, the post goes out private, never public. YouTube: Visibility → **Private**; Instagram: the most restrictive audience option its share flow offers (to be confirmed with I-Q1). TikTok is excluded by user decision 2026-09-28 (plan 11 D6): "Who can view this post" stays at its default **Everyone**, the automation never opens that sheet, and `TikTokCapabilities.RestrictsVisibility` is `false` (superseding the original 2026-09-22 decision to set it to "Only you"). The automation selects the option and reads it back (by tree or by screenshot pixel where the tree is silent) on the platforms that still restrict visibility; if the most private option cannot be confirmed there, the run pauses with ACTION REQUIRED instead of reporting `ReadyForReview`. The user widens the audience by hand when publishing. | Every platform, behind `PlatformCapabilities.RestrictsVisibility`; a platform with no such control (TikTok included, since 2026-09-28) sets it `false` and the step is skipped. |
| FR-13 | Progress UI with step list; ACTION REQUIRED panel with Continue / Cancel. | |
| FR-14 | Diagnostic mode: screenshot, UI dump, current activity, list visible elements, test tap / swipe / text, launch YouTube, launch creator, test transfer, record fixture. | Developer-facing; also the tool that records selector fixtures. |
| FR-15 | On any automation failure auto-capture screenshot, UI hierarchy, current activity, ADB output, workflow state, timestamp into a local diagnostics bundle folder. | |
| FR-16 | Structured local logging (Debug / Info / Warning / Error), no secrets. | Serilog rolling files + in-app log view. |
| FR-17 | Local persistence of settings, catalog, logs, workflow state. No cloud, no account, no telemetry. | `%LOCALAPPDATA%\AtomikSocialFlow\`. |
| FR-18 | Resume an interrupted workflow (pause / app restart) from persisted state where safe. | Re-detect current screen before resuming. |
| FR-19 | Cancel at any point; cancellation kills ADB child processes and leaves the device untouched (no destructive cleanup). | |

## 3. Non-functional requirements (NFR)

- NFR-01 Clean architecture, MVVM, DI. No ADB calls in UI. YouTube specifics live in exactly one project.
- NFR-02 TDD (red / green / refactor). Coverage target: >= 85 % lines on Domain, Application, Platforms.YouTube logic, Adb parsing. Fakes for everything hardware-related.
- NFR-03 Async everywhere; `CancellationToken` on every I/O API; per-command ADB timeouts; UI thread never blocked.
- NFR-04 No credentials, tokens, private APIs, backend scraping, or security bypass. USB debugging authorization is performed by the user on the phone.
- NFR-05 Selectors, navigation steps, music-matching rules and audio-control strategies are data-driven and versioned, so a YouTube UI change is fixed by editing selectors and fixtures, not by rewriting the core.
- NFR-06 Open-source ready: README, CONTRIBUTING, SECURITY, LICENSE (GPL-3.0-or-later, confirmed by the user 2026-09-21), .gitignore, .editorconfig, analyzers with warnings-as-errors, GitHub Actions CI.
- NFR-07 Lightweight: never load video bytes into managed memory (probe metadata only), low-rate device polling, single ADB server instance.

## 4. Out of scope for v1

Instagram / TikTok implementations, batch uploads, scheduling (in scope for YouTube since 2026-12-03, FR-20), thumbnails, visibility / comments settings, cloud sync, MSIX Store publishing, wireless ADB (may later be added as a second transport behind the same `IAdbClient`).

**Rule change 2026-09-22 (user decision):** saving a draft on the platform was excluded from v1 and every Save-draft control was `forbidden`. It is now **in scope for every platform** as an optional run finish (FR-13, `docs/plan/09-tiktok-instagram.md` §5.2). Publish / Post / Share / Upload controls stay forbidden without exception.

## 5. Environment baseline (verified 2026-09-21)

- Windows 11 Pro 10.0.26200; .NET SDK 10.0.400 (8.0.406 also present); Visual Studio 18 with `android` and `maui-windows` workloads.
- adb 36.0.2 at `%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe`. It is **not on PATH**, so the app must probe well-known locations and allow an override in settings.
- ffprobe is installed (optional probe backend). Primary video probe will use WinRT `Windows.Storage.FileProperties.VideoProperties` to avoid a hard external dependency.
- Hardware targets: **Pixel 8** (serial redacted, Android 17, SDK 37, 1080x2400 @420dpi, YouTube 21.37.42) is the first target, confirmed attached 2026-09-21. Pixel 11 is the second target. An offline emulator entry (emulator-5562) is also present, a real multi-device case.

## 6. Technical risks and mitigations

| # | Risk | Likelihood / impact | Mitigation |
|---|------|---------------------|------------|
| R1 | **YouTube UI changes** break selectors and navigation. | High / High | Selector catalog in JSON keyed by logical element name with ordered strategies (resource-id, content-desc, text regex, class + index, bounds-derived coordinate fallback). Fixture-based screen-detection tests recorded from the real device. Diagnostic mode makes re-recording a five-minute job. Documented procedure in `docs/updating-selectors.md`. |
| R2 | **Entry into the Shorts creator is ambiguous**: the `+` Create button, a share intent (`ACTION_SEND` to YouTube's upload activity), or gallery route; YouTube may route a short vertical clip to the Shorts editor or to the long-form uploader. | High / High | Two entry strategies behind one interface (intent-first, UI-navigation fallback) chosen by config. Verified on hardware in Phase 13 *before* the automation is coded. Screen detection after every step. |
| R3 | **MediaStore visibility**: a pushed file does not appear in YouTube's picker until scanned (scoped storage on Android 16 / 17). | High / Medium | Push to `/sdcard/Movies/AtomikSocialFlow/`, trigger `content call --method scan_file` with legacy broadcast fallback, verify with `content query` on `external/video/media`, keep the MediaStore ID / URI for intent-based selection. |
| R4 | **Text input**: `adb shell input text` mishandles spaces, quotes, `&`, `%`, `<`, and unicode. | High / Medium | Escaper with property-based tests; chunked input; non-ASCII detection -> optional documented ADB-keyboard IME (opt-in) or manual action request. Verify entered text by reading the field node after typing. |
| R5 | **Audio sliders are not machine-readable or verifiable.** | Medium / High | Read SeekBar node text / content-desc / progress; else compute tap by bounds fraction and re-read; still unverifiable -> `AudioMixOutcome.Unverified` -> ACTION REQUIRED. By design, never "success". |
| R6 | **Music search results ambiguous** (covers, remixes, similar titles). | Medium / Medium | Deterministic matcher with normalization and a score threshold; below threshold -> manual mode showing the exact expected `Artist - Title`. Catalog already reserves platform IDs for future exact matching. |
| R7 | **UIAutomator dump flakiness** (idle-state errors, animations, empty or stale dumps). | High / Medium | Retry with backoff, `exec-out uiautomator dump /dev/tty`, settle waits keyed on expected screen, screenshot-only diagnostics as last resort. |
| R8 | **ADB server / device state**: unauthorized, offline, multiple devices, server restart, USB drop mid-push. | Medium / Medium | Serial-bound commands (`-s`), state-parsing tests, `track-devices` stream, transfer verification (size + optional hash), idempotent push retry. |
| R9 | **Accidental publish** via a mis-tap or a selector that matches the Publish / Upload button. | Low / Critical | No publish member on any interface; `forbidden: true` flag on selectors -> UiDriver throws before tapping; tests assert both; final navigation stops on the screen where Publish is *visible*, never tapped. Since Save-draft controls may now be tapped (FR-13), each one is a distinct selector that must **never share a strategy** with the publish control next to it (TikTok: `Drafts` is 20 px from `Post`; Instagram: `save_draft_button` next to `share_button`; YouTube: `shorts_snapshot_bottom_button` next to `upload_bottom_button`): id/text-exact strategies only, no index or bounds strategies, and a unit test per platform proving the draft selector does not resolve to the publish node in the review-screen fixture. |
| R10 | **WinUI 3 friction** (unpackaged deployment, drag-drop, UI testing). | Medium / Low | ViewModels in a UI-free project with full unit tests; WinUI project holds XAML and thin code-behind only; unpackaged self-contained build; drag-drop via `DragOver` / `Drop` with `StorageItems`. |
| R11 | **ADB process leaks** on cancel / timeout. | Medium / Medium | Process runner kills the process tree on cancel; every command has a timeout; tests with a fake slow process. |
| R12 | **DPI / resolution / dark mode** breaking coordinate fallbacks. | Medium / Low | Coordinates are never stored; fallbacks are derived from node bounds in the live dump. |
| R13 | **Video too long or landscape** silently producing a non-Short. | Medium / Medium | Error for duration above the platform max (YouTube Shorts: 180 s, configurable), warning for non-vertical, user confirms. |
| R14 | **Scope creep toward Instagram / TikTok.** | Medium / Low | Capabilities model and platform registry only; no placeholder projects. |
