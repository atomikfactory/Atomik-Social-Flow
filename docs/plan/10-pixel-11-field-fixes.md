# 10 — Pixel 11 field fixes (2026-09-23)

First real use on the user's own phone (Pixel 11 Pro, Android 17, YouTube 21.37.42, TikTok 46.9.3,
Instagram 448.0.0.52.84, 1080x2410 @ 420 dpi, a full camera roll) failed on every platform. TikTok and
Instagram had never run end-to-end on hardware before (plan 09 left that owed). Done means: every platform,
alone and in a batch, reaches its review screen from the published app on the Pixel 11 with the user's real
kind of input (40 s Short, "Atomik Circus - Godzilla", a description with an em dash and line breaks), with no
manual action.

## Findings (all reproduced on the phone)

| # | Where | Finding | Fix |
|---|-------|---------|-----|
| F1 | Transfer | `adb push` keeps the PC mtime; YouTube "Recents" sorts by `date_modified`, so older renders were buried (survey S21). | `touch` before `scan_file` (done, hardware-verified). |
| F2 | All, metadata | `input text` cannot type non-ASCII (throws on Android 17) and the WinUI description box writes `\r` line breaks, so real descriptions ("—", accents, emoji, curly quotes) always fell back to manual. | Normalize CR/CRLF to LF in `PublishMetadata`; non-ASCII text goes through an on-device clipboard helper (our own ~3 KB dex run with `app_process` as the shell user, calling `IClipboard.setPrimaryClip`) then `KEYCODE_PASTE`. Prototype verified: "Café — ça marche ✓ “quoted” 🎸" pasted into TikTok. |
| F3 | YouTube, select video | After gallery Next, YouTube 21.37.42 on this phone opens the editor directly (no trim screen). | Accept `ShortsEditor` as well as `TrimScreen` after Next. |
| F4 | TikTok, music | Sound search results are drawn without text in the accessibility tree (T5), so only Favorites/Recent/For You were searchable; the user's track was not there on the first run. The rows, cover and ✓ button do have bounds. | Search tab + Windows OCR (`Windows.Media.Ocr`, offline, built in) on each row's text column (icons masked), match title and artist separately, tap the row's ✓ (returns to the sound sheet with the sound selected). Prototype OCR read "Godzilla / Atomik Circus / 01:00 • 1 post" exactly. |
| F5 | TikTok, volume | The pixel scanner classified the white sheet background and the 240-grey empty track as "thumb", so it always read 50 %; the drawn track is inset 16 dp inside the SeekBar bounds, and fraction 1.0 tapped x = 1080 (off-screen). | Scanner keyed on the red fill / grey track boundary with the Pixel 11 colours; taps mapped onto the drawn track and clamped on-screen. |
| F6 | App | The installed app wrote nothing to `logs\app-*.log` for the whole 08:36 session (the in-memory ring buffer had entries). | Root-cause and fix; a run must always leave a log. |
| F7 | YouTube | A failed run leaves a Shorts session; the next run stops at "Continue your draft video?" or "Discard edits". | Existing guidance stands (production never discards); verify the messages lead the user out. |
| F8 | YouTube music/metadata, Instagram | Not yet reproduced (blocked by F3/F7). | Hardware runs after the fixes above. |

## Work packages

- **A-text** (F2): clipboard helper source + build script + embedded dex, `AdbClient.SendTextAsync` routing, CR normalization.
- **A-ocr** (F4): `IScreenTextRecognizer` (Application) + Windows OCR implementation (Infrastructure) + TikTok search fallback.
- **A-volume** (F5): scanner and tap geometry, fixture from the real Pixel 11 screenshot.
- **A-log** (F6): file-log root cause; WinRT video probe also rejects forward-slash paths (normalize).
- **Orchestrator** (F3, F7, F8): YouTube and Instagram on the phone; merges; every hardware verification.

Hardware runs use `PlatformRunHardwareTests` (one platform per run, Debug log to a file, production draft
policy) with the user's replayed metadata, then the batch through the published app.

## Found during the campaign

| # | Where | Finding | Fix |
|---|-------|---------|-----|
| F9 | TikTok, metadata | A caption ending in a hashtag opens a suggestion list over the post page; the visibility tap picked a suggestion and rewrote the tag (T14). | One space after a trailing tag (`UiDriver.CloseTagSuggestionsAsync`). |
| F10 | Instagram, open app | Home was defined as `InstagramMainActivity`; the feed is `MainTabActivity` (I13). | Home by tab bar, recorded fixture. |
| F11 | Instagram, timeline | First-use full-window hint; later the timeline plays and never idles; a tap on the preview closes it (I14). | Hint screen; `asf.Dump`, a hierarchy dump without the idle wait, as `AdbClient`'s fallback. |
| F12 | Instagram, volume | Relative slider; drags started on the exclusive right edge (I15). **Adding music mutes the clip's narration** (I16). | Relative drags with a learned scale; unmute from the video track's toggle. |
| F13 | Instagram, caption / FR-14 | Caption editor left open ("OK"), hashtag dropdown swallowing "OK" (I17); Audience "Everyone" below the fold (I18). | Space + "OK"; Audience Close Friends with read-back; `RestrictsVisibility` true. |
| F14 | Instagram, music | "Atomik Circus - Godzilla" is not in Instagram's library. | None: the correct pause. |
| F15 | All, batch | A locked phone failed the platform's run (only `OpenAppAsync` checked the lock), and the batch's "This platform failed" bar offered Continue, which skipped YouTube and started TikTok (user report). | The engine checks the lock before every step. A lock, or a failure on a locked phone, pauses on `UnlockDevice` (ACTION REQUIRED) instead of failing. Continue retries the same step, or the same manual-action check, on the same platform. |

## Status (2026-09-23)

All packages merged into the working tree (not committed). Unit suite green (880 passed, 1 skipped), format clean.
On the Pixel 11 each platform passes `PlatformRunHardwareTests` end to end with the user's real kind of input:
YouTube (real text, Godzilla, Private), TikTok (real text, Godzilla from Recent and Congratz through the OCR search,
Only you), Instagram (real Short, Congratz, narration unmuted, real caption, Close Friends). *(TikTok's "Only you"
is superseded 2026-09-28, plan 11 D6: TikTok no longer restricts visibility — this line records the run as it
happened on 2026-09-23.)* The published app's YouTube + TikTok batch through the real UI is the final gate.
