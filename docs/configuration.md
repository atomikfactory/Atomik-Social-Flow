# Configuration

Atomik Social Flow is local-only: everything it persists lives under one directory, and every
field in it is documented here. There is no cloud config, no account, and no environment-variable
configuration for normal use (environment variables are used only for hardware test opt-in — see
`CONTRIBUTING.md`).

## Data folder layout

`AppDataPaths` (`src/AtomikSocialFlow.Infrastructure/AppDataPaths.cs`) resolves everything relative
to one root, `%LOCALAPPDATA%\AtomikSocialFlow\` by default (tests pass a temporary directory
instead). Each subdirectory is created lazily — only when the corresponding path property is first
read, never eagerly on startup:

```
%LOCALAPPDATA%\AtomikSocialFlow\
  settings.json          user settings (see below)
  catalog.json            local music catalog, schema-versioned
  state\
    workflow.json         the most recent WorkflowSnapshot, used to resume after a restart
  logs\
    app-YYYYMMDD.log       daily-rolling Serilog file sink (14 files kept, size-bounded; see below)
  diagnostics\
    <yyyyMMdd-HHmmss>-<Step>\   one folder per automatic failure bundle (docs/diagnostics.md)
  selectors\
    youtube.selectors.json     optional override of the embedded YouTube catalog (see below)
    instagram.selectors.json   optional override of the embedded Instagram catalog
    tiktok.selectors.json      optional override of the embedded TikTok catalog
```

This matches `docs/plan/02-architecture.md` §5 exactly, with one clarification: `selectors\` holds
one file per platform automation project that chooses to support the override — YouTube's,
Instagram's, and TikTok's all do today, each looking only for its own file name in this same shared
directory (see `docs/adding-a-platform.md` §4, `docs/updating-selectors.md` §5).

## The file log (`logs\`)

Built by `LoggingSetup` (`src/AtomikSocialFlow.Infrastructure/Logging/LoggingSetup.cs`) and shared by
every entry point (the app, and anything else that calls `AddInfrastructureLogging`):

- **`Debug` by default.** Almost everything the platform automations log — `adb` command traces, UI
  dumps, wait/retry loops — is logged at `Debug`; a field log at `Information` alone had nothing in
  it to explain why a workflow step failed. Set `ASF_LOG_LEVEL` (see Environment variables below) to
  turn it back down (or up).
- **Typed text is never persisted.** `adb shell input text <chunk>` carries whatever was actually
  typed (a title, description, or catalog search) as its last argument; that argument is always
  logged as `<redacted>`, regardless of level. The existing `SensitiveDataRedactionEnricher` still
  masks any `{Token}`/`{Password}`/`{Secret}`/`{Authorization}`/`{Cookie}`-named property on top of
  that.
- **Daily rolling, size- and count-bounded.** Each day's file rolls again past ~20 MB
  (`app-YYYYMMDD_001.log`, `_002.log`, ...), and at most 14 files are kept in total — roughly 280 MB
  in the worst case, instead of growing unboundedly now that `Debug` is chattier than `Information`
  ever was.
- **Resilient to a locked file.** Serilog silently drops everything written to a file sink it
  couldn't open (nothing throws, nothing is logged about it) — which is exactly what happened in the
  field: a previous session's file sink was still being disposed (or something else briefly had the
  file open) at the moment the next run started, and that run's entire file log was lost even though
  the run itself worked fine. Before wiring up the file sink, `LoggingSetup` now probes whether
  today's file can actually be opened; if it can't, it falls back to a distinctly-named
  `app-fallback-<timestamp>-YYYYMMDD.log` for that run instead, and records *why* as a line in the
  ring buffer (`RingBufferLogSink`) — so it also lands in `adb-log.txt` if that run later fails (see
  `docs/diagnostics.md`) and is never itself silent.

## `settings.json` fields

Backed by `AppSettings` (`src/AtomikSocialFlow.Application/ISettingsStore.cs`) and persisted
through `ISettingsStore`/`JsonSettingsStore`:

| Field | Type | Meaning | Default |
|---|---|---|---|
| `AdbPathOverride` | `string?` | Explicit path to `adb.exe`, overriding the search order in `docs/adb-setup.md`. Must point at a file literally named `adb.exe`, or `AdbLocator` rejects it outright without falling back. | `null` (use the search order) |
| `DefaultAudioMix` | `AudioMix` (`OriginalVolume`, `AddedMusicVolume`, both a `Percentage` 0–100) | The audio mix pre-filled for a new "Prepare Short" run. | `100 / 30` (`AudioMix.Default`) |
| `LastDeviceSerial` | `string?` | The most recently used device serial, used to preselect a device when more than one is attached. | `null` |
| `ValidationOverrides` | `IReadOnlyDictionary<Platform, VideoConstraints>` | Per-platform overrides of the built-in `VideoConstraints` (allowed containers, max duration, max file size, minimum short side, preferred aspect ratio, whether vertical is required) — e.g. to raise YouTube's 180 s Shorts limit if that changes. | empty (use each platform's own `PlatformCapabilities.VideoConstraints`) |
| `LastPlatforms` | `IReadOnlyList<Platform>?` | The platform(s) selected on the Prepare page, persisted by `PlatformSelectionViewModel` whenever the selection changes; restored by `LoadAsync`, ignoring any entry no longer registered. Today's UI keeps exactly one selection at a time (`docs/architecture.md` §3/§10), so this is always a single-element list in practice even though the field is a list — the shape a future multi-select batch UI would use without a settings-schema change. | `[Platform.YouTube]` (`AppSettings.CreateDefault()`) |
| `LastFinish` | `RunFinish` (`StopAtReview` or `SaveDraft`) | The run finish (FR-13) chosen on the Prepare page, persisted whenever it changes; restored by `LoadAsync` and silently reset to `StopAtReview` if the restored platform doesn't support drafts (`PlatformSelectionViewModel.EnsureFinishIsSupported`). | `RunFinish.StopAtReview` |

`AppSettings.CreateDefault()` is what a fresh install starts from; `JsonSettingsStore` merges a
partial file over these defaults rather than requiring every field to be present, and a corrupt
file is backed up (`settings.json.bak-<timestamp>`) with a warning rather than crashing the app
(the same pattern the music catalog uses — see `docs/plan/05-test-plan.md`, `AC-C4`).

## `catalog.json`

The local music catalog (`IMusicCatalog`/`JsonMusicCatalog`), a schema-versioned list of
`MusicTrack` records: `TrackId`, `Artist`, `Title`, `PlatformReferences` (a map of `Platform` to an
optional platform-specific track id/URL — reserved for exact matching later, unused by the
matcher today), `Aliases`, and optional `Album`/`Notes`. `DisplayName` is always `"{Artist} -
{Title}"`. A sample entry ("Atomik Circus - My Song") ships as the default catalog seed referenced
throughout the acceptance criteria and hardware log.

## `state\workflow.json`

The latest `WorkflowSnapshot` (run id, `WorkflowState`, `WorkflowStatus`, the `ShortDraft` being
prepared, device serial, the transferred `DeviceVideoReference` if any, the pending
`ManualActionRequest` if paused, and a timestamp). `ResumeWorkflowUseCase` reads this after an app
restart and re-detects the actual on-screen state before trusting it — see
`docs/architecture.md` §3 and §8.

## `selectors\` overrides

Dropping a `youtube.selectors.json`, `instagram.selectors.json`, or `tiktok.selectors.json` file into
`%LOCALAPPDATA%\AtomikSocialFlow\selectors\` (or whatever directory each platform's own
`SelectorOverrideDirectory` option points at — the app wires all three to the same
`AppDataPaths.SelectorsDirectory` in `CompositionRoot`) replaces the **entire** embedded catalog for
that one platform, logged at Information level when it happens. This is an iteration aid
for trying a selector fix against the live app without rebuilding — see
`docs/updating-selectors.md` §5 — not a supported end-user configuration surface; once a change
works, fold it back into the project's own `Selectors/*.selectors.json` and delete the override.

## What is *not* configurable (by design)

There is deliberately no setting for: enabling automatic publish (no such code path exists at
all — see `docs/architecture.md` §7; `LastFinish`/`RunFinish.SaveDraft` only ever reaches the
platform's own Save-draft control, never Publish/Upload/Post/Share), telemetry (there is none),
cloud sync (there is none), or running with the phone locked (the app detects a locked/dozing
device and pauses with a manual "please unlock" prompt rather than exposing a way around it — see
`docs/android-setup.md`).

## Environment variables

- `ASF_DATA_ROOT=<folder>` — redirects the whole data folder described above (settings, catalog,
  workflow state, logs, diagnostics, selector overrides) for that process. Used by the UI
  end-to-end tests so they never touch your real data; also a way to run a portable copy. Unset:
  `%LOCALAPPDATA%\AtomikSocialFlow\`.
- `ASF_LOG_LEVEL=<level>` — overrides the file/ring-buffer log's minimum level (see "The file log"
  above) for that process: one of Serilog's `LogEventLevel` names (`Verbose`, `Debug`,
  `Information`, `Warning`, `Error`, `Fatal`), case-insensitive. An unset, blank, or unrecognized
  value is ignored. Unset: `Debug`.
- The application also accepts a video file path as its first command-line argument
  (`AtomikSocialFlow.App.exe "C:\clips\short.mp4"`, or drop a file onto the executable): the file is
  selected at startup exactly as if it had been dropped on the drop zone.
