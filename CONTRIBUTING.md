# Contributing to Atomik Social Flow

Thank you for considering a contribution. This project is early-stage; the design contract
lives in `docs/plan/` and is treated as authoritative — if your change needs a different
contract (an interface signature, a new state, a new port), open an issue or discussion
first rather than diverging from the docs silently.

## Test-driven development is expected

Every production type is expected to be introduced by a failing test, in the same commit
series: **RED → GREEN → REFACTOR**.

- **RED**: write a test that names the behavior (`Method_Scenario_Expectation`) and watch it
  fail for the right reason.
- **GREEN**: write the minimum code to pass it.
- **REFACTOR**: clean up with the tests green.

Pull requests that add production code without a preceding or accompanying test will be
asked to add one before review continues. See `docs/plan/05-test-plan.md` for the shared
fakes, the per-project test breakdown, and naming conventions already in use.

## Build, test, and format

```powershell
dotnet restore AtomikSocialFlow.slnx
dotnet build AtomikSocialFlow.slnx -c Release -warnaserror
dotnet format AtomikSocialFlow.slnx --verify-no-changes
dotnet test AtomikSocialFlow.slnx
```

Tests run on **Microsoft.Testing.Platform**, opted into this repository via `global.json`
(`test.runner: Microsoft.Testing.Platform`) and `tests/Directory.Build.targets`. Arguments
meant for the test platform itself (as opposed to `dotnet test`) go after a bare `--`, for
example:

```powershell
dotnet test AtomikSocialFlow.slnx -- --filter-not-trait "Category=Hardware"
```

**Always build before you test, and pass `--no-build` to `dotnet test`:**

```powershell
dotnet build AtomikSocialFlow.slnx
dotnet test AtomikSocialFlow.slnx --no-build
```

Letting a bare `dotnet test` do an implicit build is not reliable under Microsoft.Testing.Platform in this
repo's configuration (`UseMicrosoftTestingPlatformRunner`/`TestingPlatformDotnetTestSupport` in
`tests/Directory.Build.targets`): it can pick up a stale test binary from a previous build rather
than actually rebuilding first, silently running old tests. Building explicitly first, then
testing with `--no-build`, avoids that quirk entirely and is also faster on repeat runs.

### Hardware tests

Tests under `tests/AtomikSocialFlow.Hardware.Tests` (and any test tagged
`[Trait("Category", "Hardware")]`) exercise a real Android device over `adb` and are
**excluded from CI**. They are controlled by three environment variables:

| Variable | Meaning | Required? |
|---|---|---|
| `ASF_HARDWARE=1` | Opt-in switch; without it every hardware test calls `Assert.Skip(...)` rather than failing. | Yes, to run any hardware test. |
| `ASF_HARDWARE_SERIAL=<serial>` | The device to target. Falls back to the sole attached device (via `adb devices`) when unset — only required with more than one device attached. | Only if more than one device is attached. |
| `ASF_HARDWARE_VIDEO=<path to a local .mp4>` | A short local test clip for the end-to-end `EndToEndPrepareShortHardwareTests` run (a 5–10 s vertical color-bar clip is enough; see `docs/hardware-test-log.md` for the one used so far). | Only for the end-to-end hardware test. |

To run them locally:

```powershell
$env:ASF_HARDWARE = "1"
# $env:ASF_HARDWARE_SERIAL = "<serial>"       # only if more than one device is attached
# $env:ASF_HARDWARE_VIDEO = "C:\path\to\clip.mp4"   # only for the end-to-end test
dotnet build tests/AtomikSocialFlow.Hardware.Tests
dotnet test tests/AtomikSocialFlow.Hardware.Tests --no-build
```

Never assume a hardware test ran just because CI is green — CI only proves the non-hardware
suite passes.

**Never unlock the phone yourself (and never write code that does).** Every doc and every test
in this project treats an unlocked, awake phone as a precondition the *human* is responsible for
(`docs/android-setup.md` — Stay awake, or a long screen timeout, set before a run). If a hardware
test or a manual session finds the phone locked or dozing, stop and unlock it by hand, then
re-run; do not add a workaround that taps through, enters a PIN, or otherwise bypasses the lock
screen. This applies to contributors and to any agent working on this repository equally — it is
not a suggestion, it is the same rule `docs/plan/01-requirements-and-risks.md` (R9-adjacent) and
the app's own runtime behavior enforce.

### Recording a fixture with `tools/record-fixture.ps1`

`tools/record-fixture.ps1` captures a YouTube UI fixture from a real device without needing the
app built or running — it locates `adb.exe` itself (same search order as `docs/adb-setup.md`),
reads YouTube's installed `versionName`, and writes `hierarchy.xml` + `screenshot.png` +
`activity.txt` into `tests/Fixtures/youtube/<version>/<ScreenName>/`:

```powershell
powershell -ExecutionPolicy Bypass -File tools/record-fixture.ps1 -ScreenName ShortsEditorWithSound
```

Pass `-Serial <serial>` if more than one device is attached, and `-AdbPath <path>` to bypass the
search order. The script is read-only with respect to the phone's own state — it never taps,
swipes, types, or launches anything; put the phone on the screen you want to capture yourself
first. It prints a reminder at the end that `screenshot.png` is git-ignored on purpose and that
any personal file/track names visible in `hierarchy.xml` (see survey finding S7 in
`docs/plan/07-youtube-ui-survey.md`) must be replaced with the repo's neutral test fixture names
before committing. See `docs/updating-selectors.md` for what to do with a recorded fixture next,
and `docs/diagnostics.md` for the equivalent capture from inside the app's own diagnostics page.

### UI end-to-end tests

`tests/AtomikSocialFlow.Ui.Tests` launches the built `AtomikSocialFlow.App.exe` and drives it through
Windows UI Automation (device panel, video preview playback, "Add track" flyout, title, Prepare, and
optionally the whole run to "Ready for review" on the phone). Also excluded from CI; controlled by
`ASF_UI=1`, `ASF_UI_APP`, `ASF_UI_VIDEO`, `ASF_HARDWARE`, `ASF_UI_RUN_WORKFLOW` — see
`docs/testing.md` "UI end-to-end tests" for the table and the exact commands. Any change to the
main page must keep its `AutomationProperties.AutomationId` values (or update the test), and any
user-facing fix should be followed by this run against the published build, not only the unit suite.## Coding standards

Enforced by `.editorconfig` and `Directory.Build.props`, and checked in CI:

- **Warnings are errors.** `TreatWarningsAsErrors`, `CodeAnalysisTreatWarningsAsErrors`, and
  `EnforceCodeStyleInBuild` are all on; `AnalysisLevel` is `latest-recommended`. A small,
  deliberate `NoWarn` list exists in `Directory.Build.props` (`CA2007`, `CA1848`, `CS1591`) —
  do not add to it without discussion.
- **Nullable reference types** are enabled solution-wide (`Nullable=enable`); do not suppress
  warnings with `!` unless the nullability truly cannot be expressed, and prefer proving it
  to the compiler.
- **File-scoped namespaces** (`csharp_style_namespace_declarations = file_scoped`).
- **`this.`-qualification is off**; rely on the analyzer-enforced style rather than manual
  qualification.
- **`var`** is preferred where the type is apparent or built-in.
- Line endings are pinned per file type in `.gitattributes` (`*.cs`/`*.xaml`/`*.csproj` are
  CRLF; `*.md`/`*.yml`/`*.sh` are LF) — do not fight `.gitattributes` with editor settings.
- Central package management: add or bump package versions only in `Directory.Packages.props`,
  never with an inline `Version` on a `PackageReference`.

Run `dotnet format AtomikSocialFlow.slnx` before committing; CI runs it with
`--verify-no-changes` and will fail on any drift.

## Adding a hardware log entry

Every real run against a physical device — a hardware test suite run or a manual end-to-end
session — gets an entry in `docs/hardware-test-log.md`, whether it passed or not. Follow the
existing entries' format: a dated `##` heading naming the device, then device/app/Android version
details, then a table of what was run, the result, where it stopped (if it failed), the root
cause, and the fix that followed. Record failures with the same care as passes — the three
already-recorded fixes (the trim-screen preview/idle race, the duplicated sound-result rows, and
the draft-continuation prompt) are exactly the kind of entry future contributors need when a
similar failure recurs on a different device or app version. Never overwrite or delete a previous
entry; append a new dated section.

## Releasing

There is no CI/CD; everything below is run locally by the maintainer.

1. Bump `<Version>` in `Directory.Build.props` (SemVer) and move the `CHANGELOG.md` "Unreleased"
   entries under a new `## [X.Y.Z] - YYYY-MM-DD` heading.
2. Build and test the solution: `dotnet build AtomikSocialFlow.slnx -c Release -warnaserror`,
   `dotnet test AtomikSocialFlow.slnx --no-build -c Release -- --filter-not-trait "Category=Hardware" --ignore-exit-code 8`,
   `dotnet format AtomikSocialFlow.slnx --verify-no-changes --no-restore`.
3. Build and smoke-test the installer locally: `./tools/build-installer.ps1`, then
   `./tools/test-installer.ps1 -Installer (Get-ChildItem artifacts/installer/*-Setup.exe).FullName`
   (see `docs/installing.md`).
4. Merge to `main`, tag the merge commit `vX.Y.Z`, and push the tag.
5. Create the GitHub release yourself and attach the installer, the portable zip, and
   `SHA256SUMS.txt` from `artifacts/installer/` (e.g. `gh release create vX.Y.Z artifacts/installer/*-Setup.exe artifacts/installer/*.zip artifacts/installer/SHA256SUMS.txt --generate-notes`).
   Review the generated notes against the changelog before publishing.

## Commit messages

Use [Conventional Commits](https://www.conventionalcommits.org/): `type(scope): summary`,
for example `feat(domain): add Percentage value object` or
`fix(adb): retry uiautomator dump on empty output`. Common types: `feat`, `fix`, `test`,
`refactor`, `docs`, `chore`, `ci`. Keep the summary imperative and under ~72 characters; use
the body to explain why, not what (the diff already shows what).

## Pull request checklist

Before requesting review, confirm:

- [ ] Tests were written first (or alongside) the change, not backfilled after the fact.
- [ ] `dotnet test AtomikSocialFlow.slnx` is green locally (non-hardware suite).
- [ ] `dotnet format AtomikSocialFlow.slnx --verify-no-changes` passes.
- [ ] Relevant docs (`docs/plan/*`, `docs/*.md`, `README.md`) are updated if behavior or a
      contract changed.
- [ ] No path was added that could press a Publish/Upload/Post/Submit control automatically —
      see the publish-safety architecture in `docs/architecture.md` §7 (and
      `docs/plan/02-architecture.md` §6, the original design contract). If your change touches
      `Platforms.*` or the workflow state machine, call this out explicitly in the PR
      description.

The repository's own `.github/PULL_REQUEST_TEMPLATE.md` mirrors this checklist.

## Code of conduct

This project follows the Contributor Covenant. See `CODE_OF_CONDUCT.md`.
