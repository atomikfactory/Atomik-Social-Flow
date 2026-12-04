# Acceptance criteria

Given / When / Then. IDs map to tests in `05-test-plan.md`. "Hardware" criteria are verified on the Pixel 11 and recorded in `docs/hardware-test-log.md`.

## Device (AC-D)

- AC-D1 Given adb is installed at a known location and no override, when the app starts, then the adb path is resolved and shown in Settings; if not found, a clear message with the setup link is shown and the rest of the UI stays usable.
- AC-D2 Given no device, then Device panel shows "No device connected" and Prepare is disabled.
- AC-D3 Given an unauthorized device, then panel shows "Authorize USB debugging on the phone" and Prepare is disabled.
- AC-D4 Given one authorized device, then panel shows model + Android version + "Connected" within 3 s of plugging in.
- AC-D5 Given two devices, then the user must pick one; the workflow binds to that serial.
- AC-D6 Given a running workflow and the device disconnects, then the workflow fails with `DeviceLost`, diagnostics are written (what is capturable), the UI shows the failure and offers Retry from the last achieved state.

## Video (AC-V)

- AC-V1 Dropping a single `.mp4` file selects it and shows name, duration, resolution, orientation, size.
- AC-V2 Dropping multiple files selects none and shows "One video at a time".
- AC-V3 Dropping a non-video file shows an unsupported-format error.
- AC-V4 A 200 s video is rejected for YouTube (max 180 s) with an explicit message; the limit is editable in Settings.
- AC-V5 A landscape video shows a warning but is allowed.
- AC-V6 The original file's bytes and timestamps are unchanged after the whole workflow.

## Catalog (AC-C)

- AC-C1 Add track (Artist, Title) -> appears in the dropdown as "Artist - Title" and persists across restarts.
- AC-C2 Blank artist or title is rejected.
- AC-C3 Catalog file with an older `schemaVersion` is migrated on load without data loss.
- AC-C4 A corrupt catalog file is backed up (`catalog.json.bak-<ts>`) and an empty catalog is loaded with a warning.

## Audio / metadata inputs (AC-A, AC-M)

- AC-A1 Default mix is 100 / 30; values outside 0–100 are rejected in the UI.
- AC-M1 Title over 100 chars or empty disables Prepare with an inline message; description over 5000 chars likewise.

## Workflow (AC-W)

- AC-W1 Given connected device, valid video, catalog track, valid mix and metadata, when Prepare Short runs against `FakePlatformAutomation`, then steps execute in order and the final state is `ReadyForReview`, status `Completed`.
- AC-W2 The platform fake records no call whose name contains "publish"; the state machine has no automated transition to `ManualPublish` (publish-safety test).
- AC-W3 When music is `NotFound`, the workflow pauses in `MusicSelection` with an ACTION REQUIRED showing "Atomik Circus - My Song"; Continue calls `VerifyMusicSelectedAsync`; on verified (or unverifiable but user-confirmed) it proceeds to `AudioConfiguration`.
- AC-W4 When audio returns `Unverified`, the workflow pauses with instructions "Original audio: 100 %, Added music: 30 %"; Continue re-verifies, then proceeds; the log never contains "audio applied" for an unverified mix.
- AC-W5 Cancel during transfer stops the push process within 2 s, status `Cancelled`, no partial file reported as transferred.
- AC-W6 Any step failure writes a diagnostics folder containing screenshot, hierarchy, activity, adb log, workflow state and summary; the UI links to it.
- AC-W7 After app restart with a persisted `Paused` snapshot, Resume re-detects the screen and continues, or reports why it cannot.
- AC-W8 A platform whose capabilities disable music and audio runs a workflow with no music / audio steps (proves platform independence with a capability-only fake).
- AC-W9 *(FR-13)* With Finish = SaveDraft on a platform whose capabilities allow drafts, the workflow reaches `ReadyForReview` first, then calls `SaveDraftAsync` exactly once and ends in `DraftSaved`, status `Completed`; the fake records no call whose name contains publish/post/share/upload. With Finish = StopAtReview (the default) `SaveDraftAsync` is never called.
- AC-W11 *(FR-14)* On a platform whose capabilities set `RestrictsVisibility`, `MetadataOutcome.Entered` must carry the platform's verified most-private visibility for the workflow to transition to `ReadyForReview`; an outcome without it (or `PartiallyEntered` listing "visibility") pauses the run in `MetadataEntry` with ACTION REQUIRED ("set the visibility to <most private option> on the phone, then continue"). Proven on `FakePlatformAutomation`.
- AC-K8 *(superseded 2026-09-28, plan 11 D6 — was FR-14, hardware)* Originally: TikTok's post page "Who can watch this video" is set to **Only you** and read back before `ReadyForReview`. User decision 2026-09-28 reversed this: TikTok keeps its default **Everyone**, the automation never opens the "Who can view this post" sheet, `TikTokCapabilities.RestrictsVisibility` is `false`, and the post page's visibility row is read back for logging only, never gating `ReadyForReview`.
- AC-I8 *(FR-14, hardware)* Instagram: if the share flow offers an audience choice, the most restrictive option is set and read back before `ReadyForReview`; if it offers none, `RestrictsVisibility` is `false` and nothing is tapped.
- AC-Y-visibility *(FR-14, hardware)* The YouTube automation opens the Visibility option, selects Private, reads the checked option back, returns to the upload details screen, and never returns `ReadyForReview` while the option is Public or Unlisted.
- AC-W10 *(FR-13)* When `SaveDraftAsync` returns `Unverified`, the run pauses with an ACTION REQUIRED ("save the draft on the phone, then continue") and never retries the tap by itself; when the platform's capabilities have `SupportsDrafts = false`, choosing SaveDraft is rejected at draft-creation time with a validation issue, before any device action.

## Transfer (AC-T)

- AC-T1 File `My Short (final) & más.mp4` is pushed under a sanitized unique name, size matches, MediaStore returns an ID, the remote path is recorded.
- AC-T2 A 1.5 GB file transfers with progress updates and no managed-memory growth beyond baseline (+50 MB).
- AC-T3 Push failure (device lost) yields `DeviceLost`, not a generic error.

## YouTube automation (AC-Y, hardware unless noted)

- AC-Y1 (unit, fixtures) Every recorded screen fixture is detected as exactly its screen with confidence >= 0.8 and no other screen >= 0.5.
- AC-Y2 YouTube launches to Home from any prior app state.
- AC-Y3 Shorts creator opens with the transferred video selected (intent path or UI path), verified by screen detection.
- AC-Y4 Sound picker opens; searching "Atomik Circus My Song" lists results; the matcher picks the row only if score >= threshold; otherwise manual mode.
- AC-Y5 Volume sheet: sliders set to 100 / 30 and read back; if not readable -> Unverified.
- AC-Y6 Title and description fields contain exactly the entered text (read back from the hierarchy) for ASCII text; non-ASCII text triggers the documented policy.
- AC-Y7 Final screen shows the Publish / Upload control; the automation stops; the UI shows "Ready for review — publish manually on the phone".
- AC-Y8 Tapping a forbidden selector through `UiDriver` throws before any ADB tap is sent (unit).

## Diagnostics (AC-X)

- AC-X1 Diagnostic page: each button produces its artifact and shows the result inline (screenshot preview, element list with resource-id / text / content-desc / bounds, current activity string).
- AC-X2 "Record fixture" saves `hierarchy.xml`, `screenshot.png`, `activity.txt` to the chosen screen name under the fixtures folder.

## Quality gates (AC-Q)

- AC-Q1 `dotnet build -warnaserror` passes; `dotnet format --verify-no-changes` passes.
- AC-Q2 All non-hardware tests pass on CI; coverage report published; Domain/Application >= 85 %.
- AC-Q3 README lets a new developer build and run in under 15 minutes; `docs/adding-a-platform.md` walks through Instagram as a worked example without code.
