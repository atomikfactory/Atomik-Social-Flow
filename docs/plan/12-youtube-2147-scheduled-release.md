# Plan 12 — YouTube 21.47 entry fix, transfer cleanup, scheduled release (FR-20)

Status: implemented and merged, AC-12.1 verified on the phone, AC-12.4 (scheduled release) pending (2026-12-03). Contract for the agents of this round; the orchestrator owns this file.

## 0. Trigger and evidence

Run `0b9c9f4e` (2026-12-03 20:57 UTC, Pixel, `sample-short-04.mp4`) failed at
`PlatformAppOpened`: *"None of the screens [ShortsCamera, DraftPrompt] was reached within 00:00:15. Last
detected: 'GalleryPicker' (1.00)"*. Bundle: `%LOCALAPPDATA%\AtomikSocialFlow\diagnostics\20261203-205711-PlatformAppOpened`.
The run at 20:52 failed identically.

## 1. Survey of YouTube 21.47.483 (S30–S41, recorded 2026-12-03 on a Pixel 11 Pro)

Fixtures: `tests/Fixtures/youtube/21.47.483/<Screen>/{hierarchy.xml,activity.txt}` (no screenshots: they show the account).

| # | Finding | Consequence |
|---|---|---|
| S30 | YouTube auto-updated 21.37.47 → **21.47.483**. Home's `Create` now opens the **"Create from gallery" bottom sheet directly** (activity `CreationModesActivity`; header buttons `Drafts` / `Create video`; grid `media_grid_recycler_view`). The Shorts camera is skipped. Fixture `GalleryPicker`. | Root cause of the failure. `CreateButtonEntryStrategy` must accept `GalleryPicker` as a direct outcome of tapping Create (alongside `ShortsCamera` → gallery button, and `DraftPrompt`). The existing `GalleryPicker` screen definition already matches (confidence 1.00). |
| S31 | Tapping a thumbnail: `selected_state` badge "1", a thumbnail tray (`thumbnail_row_item`), `multi_select_next_button` "Next". Fixture `GalleryPickerSelected`. | Existing selectors still match. |
| S32 | Next goes **straight to the Shorts editor** (no trim screen), now with an extra "Help me edit" button. Fixture `ShortsEditorNoTrim`. | Existing no-trim path (Pixel 11, plan 10) must be fixture-tested against 21.47. |
| S33 | Upload details unchanged: `shorts_snapshot_bottom_button` "Save draft", `upload_bottom_button` "Upload Short". Fixture `UploadDetails`. | — |
| S34 | Visibility picker unchanged (NAF rows, Private pre-selected). Fixture `VisibilityPicker`. | — |
| S35 | Tapping the "Schedule" row (nafRowIndex 4) collapses "Publish now" (row 0 becomes the collapsed "Publish now" header) and shows "Schedule / Publish as public" plus a **date field whose `content-desc` is the current value**, e.g. `Dec 4, 2026, 12:00 a.m.` (U+202F narrow no-break space before `a.m.`/`p.m.`). Fixture `VisibilityPickerScheduleExpanded`. | Tree read-back of the schedule is possible: no pixel/OCR needed. |
| S36 | Tapping the date field opens the stock Android **DatePicker** dialog: `android:id/date_picker_header_year`, `date_picker_header_date` ("Fri, Dec 4"); day cells with `content-desc="dd MMMM yyyy"` (e.g. `10 December 2026`); `android:id/next` "Next month" (and "Previous month"); `button1` OK, `button2` CANCEL. Fixtures `ScheduleDatePicker`, `ScheduleDatePickerSelected`. | Navigate months until the target day's content-desc is present, tap it, OK. |
| S37 | OK opens the stock **TimePicker** dialog in clock mode (`android:id/hours`, `minutes`, `am_label`, `pm_label`, `toggle_mode` "Switch to text input mode for the time input."). Fixture `ScheduleTimePickerClock`. | Always switch to text mode: dragging the dial is not reliable. |
| S38 | Text mode: `android:id/input_hour`, `input_minute` (EditText, 12-hour), `am_pm_spinner` (Spinner showing `text1` "a.m."/"p.m."). **When the keyboard opens the whole dialog moves up ~410 px** (fixture `ScheduleTimePickerTextKeyboard`); a tap at a stale coordinate lands outside and dismisses the dialog (value unchanged). Spinner dropdown lists `text1` "a.m." / "p.m." (`ScheduleAmPmDropdown`). Filled: `ScheduleTimePickerFilled`. | Re-resolve every selector from a fresh dump right before tapping (UiDriver already does). A device in 24-hour format will have no `am_pm_spinner`: type the 24-hour hour then. Cancel/dismiss leaves the previous value, so a failed attempt is never half-applied; the read-back is the source of truth. |
| S39 | After OK the field reads `Dec 10, 2026, 9:30 p.m.`. Fixture `VisibilityPickerScheduled`. Phone time zone: `getprop persist.sys.timezone` → an IANA id such as `America/Denver`. | Read-back parses this text; time-zone conversion PC → phone via `TimeZoneInfo` (IANA id). |
| S40 | Back to details: the visibility row shows "Visibility • Scheduled / Dec 10, 2026, 9:30 p.m." **on screen only** (NAF row, no text in tree). **The final button stays `upload_bottom_button` "Upload Short"** — there is no distinct Schedule button. Fixture `UploadDetailsScheduled`. | Scheduling requires tapping the same control as an immediate publish. See §3 for the guard. The re-verification reopens the picker (tree-readable) instead of reading the details row. |
| S41 | Exiting the editor shows a sheet `close_bottom_sheet_reshoot` "Discard edits" / `close_bottom_sheet_exit` "Save as draft" (`EditorCloseSheet`); Discard lands on the Shorts camera (`ShortsCamera`). | Recovery paths unchanged in spirit; fixture-test the screen detection. |
| S42 | Every retry pushes a new uniquely-suffixed copy (`<name>_<8 hex>.mp4`) to `/sdcard/Movies/AtomikSocialFlow/`; the gallery showed 4 copies of the same video. | Workflow improvement: before pushing, delete earlier copies of the same video from the app's own folder and from MediaStore (§4). |

## 2. Requirements added/changed (user decisions 2026-12-03)

- **FR-20 Scheduled release (YouTube only).** On the Prepare page the user can enable "Schedule YouTube release" and
  pick a date (calendar) and time, interpreted in the **PC's local time zone** and converted to the phone's time
  zone before it is typed. When set, the YouTube draft's finish is `RunFinish.ScheduleRelease` and after the
  review screen the automation sets the schedule, verifies it, and **taps YouTube's final control itself**.
  Other platforms in the same batch keep the finish the user chose (stop at review / save draft).
- When no date is set, behaviour is unchanged (Private, stop at review or save draft). Scheduling is opt-in per run.
- **FR-12 amended:** "No code path presses Publish" now has exactly one guarded exception: the YouTube
  `ScheduleReleaseAsync` path may tap `details.uploadButton` only with a fresh `ReleaseAuthorization` (§3).
  Immediate public publishing remains impossible.
- FR-14 unchanged: visibility is still forced to Private during metadata entry; the schedule step changes it to
  Scheduled only afterwards, so any failure before the final tap leaves a Private short.

## 3. Safety design for the one authorised tap (three layers + time guard)

1. **Data.** `details.uploadButton` stays `"forbidden": true`; `UiDriver.TapAsync`/`TypeIntoAsync` keep throwing
   `ForbiddenActionException` for it. A new selector-definition flag `"releaseControl": true` marks it as the only
   selector the authorised path may tap. `SelectorCatalogLoader` rejects `releaseControl` on a selector that is not
   also `forbidden`, and on any selector whose strategies use index/bounds/nafRowIndex (id/text-exact only).
2. **Driver.** `UiDriver.TapAuthorizedAsync(string selectorName, ReleaseAuthorization authorization, CancellationToken)`
   is the only method that can tap a `forbidden` selector, and only when (a) the selector has `releaseControl`,
   (b) the authorization was issued less than 60 s ago (clock-injected), (c) the authorization has not been used
   before (single use), and (d) the authorization's `PublishAt` is still ≥ now + `ReleaseSchedule.MinimumLeadTime`.
   Any violation throws `ForbiddenActionException` before any ADB call.
3. **Token.** `ReleaseAuthorization` (Platforms.Android, sealed, no public constructor) is issued only by
   `ReleaseAuthorization.TryIssue(ReleaseSchedule schedule, DateTime observedPhoneWallClock, TimeZoneInfo phoneZone, DateTimeOffset now)`,
   which succeeds only when the observed wall-clock time, interpreted in `phoneZone`, equals `schedule.PublishAt`
   to the minute and the lead-time rule holds. The YouTube automation obtains it only from the **second**
   read-back (picker re-opened after Back) — never from the first.
4. **Engine.** `ScheduleReleaseStep` exists only for `RunFinish.ScheduleRelease` drafts on platforms with
   `SupportsScheduledRelease`, re-checks `ReleaseSchedule.IsStillValidAt(clock.Now)` before calling the port, and
   maps `Held`/`TappedUnconfirmed` to a `ManualActionKind.ScheduleRelease` pause whose text says
   whether the final control was tapped. Continue after that pause completes with a warning; it never re-taps.
   The state machine gets `ReadyForReview --ReleaseScheduled--> ReleaseScheduled` guarded by the capability.

Tests that must bite (mutation-checked by the orchestrator): TapAsync on `details.uploadButton` still throws;
TapAuthorizedAsync throws for expired / reused / too-soon / non-releaseControl; YouTube automation never taps upload
when either read-back mismatches; StopAtReview and SaveDraft runs never call `ScheduleReleaseAsync`; reflection
tests on the port still pass (`ScheduleReleaseAsync` matches no forbidden word).

## 4. Work packages and ownership

| Agent | Owns (may edit) | Deliverables |
|---|---|---|
| CORE | `src/AtomikSocialFlow.Domain/**` (logic only; enum values and signatures in §2–3 are fixed), `src/AtomikSocialFlow.Application/**` (not the port signature), `src/AtomikSocialFlow.Infrastructure/Persistence/**`, `src/AtomikSocialFlow.Testing/**` (if present) / `tests/AtomikSocialFlow.Testing/**`, `tests/AtomikSocialFlow.Domain.Tests/**`, `tests/AtomikSocialFlow.Application.Tests/**`, `tests/AtomikSocialFlow.Infrastructure.Tests/Persistence/**` | `ReleaseSchedule.Create/IsStillValidAt`; `ShortDraft.Create` validation (`ShortDraft.ReleaseRequired`, `ShortDraft.ReleaseNotExpected`, `ShortDraft.ScheduledReleaseNotSupported`); state-machine transition; `ScheduleReleaseStep` + wiring after ReadyForReview; batch with mixed finishes (`PrepareBatchRequest` doc + outcome reporting `ReleaseScheduled`); fake automation support (`ScheduleReleaseAsync` scripted outcomes + call log); snapshot persistence round-trips `Release`; safety tests from §3.4. |
| YT | `src/AtomikSocialFlow.Platforms.Android/**`, `src/AtomikSocialFlow.Platforms.Android.YouTube/**`, their test projects, `tests/Fixtures/youtube/**` | Entry fix (S30) + fixture tests for all 21.47.483 screens; selectors JSON `appVersionRange` widened; `releaseControl` flag + loader validation; `ReleaseAuthorization` + `UiDriver.TapAuthorizedAsync`; YouTube `ScheduleReleaseAsync` (S35–S40) incl. phone time-zone read (`getprop persist.sys.timezone`), month navigation, text-mode time entry, 12/24 h, double read-back, final tap, wait for Home/ShortsCamera; `YouTubeCapabilities.SupportsScheduledRelease = true`; new screen definitions for the schedule dialogs. |
| UI | `src/AtomikSocialFlow.Presentation/**`, `src/AtomikSocialFlow.App/**` (not `CompositionRoot.cs` unless needed for nothing new), `tests/AtomikSocialFlow.Presentation.Tests/**` | Prepare page: "Schedule YouTube release" toggle (visible when YouTube is selected) + `CalendarDatePicker` + `TimePicker`, PC time-zone caption, inline validation (≥ 15 min ahead), explicit warning text that the app will tap Upload Short after verifying the schedule; builds the YouTube draft with `RunFinish.ScheduleRelease` + `ReleaseSchedule`; progress/finish text "Scheduled for …"; manual-action panel for `ScheduleRelease`; settings persistence not required. |
| ADB | `src/AtomikSocialFlow.Infrastructure.Adb/**`, `tests/AtomikSocialFlow.Infrastructure.Adb.Tests/**`, `src/AtomikSocialFlow.Application/TransferVideoUseCase.cs` only if the stale-copy rule needs the base name (coordinate via orchestrator) | S42: before pushing, remove earlier copies of the same video (`<base>_<8 hex>.<ext>`, same base and extension, **only** inside `/sdcard/Movies/AtomikSocialFlow/`) and their MediaStore rows; never touch any other path; a failed cleanup logs a warning and never fails the transfer. |

Orchestrator: contracts (done: Domain enum values/types, port member, `ReleaseOutcome`), fixtures (done), plan/docs,
verification, hardware run.

## 5. Acceptance criteria

- AC-12.1 Given YouTube 21.47.483, when Prepare runs, Create → GalleryPicker is accepted and the run reaches the review screen (hardware).
- AC-12.2 Given a 21.37 phone (camera first), the old path still works (fixture tests).
- AC-12.3 Given a schedule < 15 min ahead, the UI refuses it and the engine refuses it again at run time (no tap).
- AC-12.4 Given a verified schedule, YouTube ends in `ReleaseScheduled`, the video is listed as Scheduled in YouTube Studio at the expected local time (hardware).
- AC-12.5 Given any read-back mismatch, the run pauses with `ScheduleRelease` manual action and `upload_bottom_button` was never tapped (unit, fake ADB call log).
- AC-12.6 Given a batch YouTube+TikTok with a schedule, only the YouTube draft carries `ScheduleRelease`.
- AC-12.7 Given three earlier copies of a video on the phone that are at least 24 h old, a new transfer leaves exactly one copy. Younger copies are kept: another platform in the same batch, or an upload in progress, may still need them.
