# Agent task breakdown, dependencies, roadmap, open-source considerations

## 1. Orchestrator responsibilities

- Owns `docs/plan/*`, the solution skeleton (`.sln`, `Directory.Build.props`, `Directory.Packages.props`, `global.json`, `.editorconfig`, `.gitignore`), and all cross-project interfaces listed in `03-domain-and-interfaces.md`.
- Reviews every agent's output against acceptance criteria before the next dependent agent starts; runs the full test suite between phases.
- Resolves interface changes: an agent that needs a contract change stops and reports; the orchestrator edits the contract and notifies affected agents.
- Performs the Phase 13 hardware UI survey on the Pixel 8 (plugged in since planning approval) and hands recorded fixtures to Agent 4.

## 2. Agents, inputs and outputs

| Agent | Scope (owns) | Inputs | Outputs | Must not touch |
|-------|--------------|--------|---------|----------------|
| **A1 Domain + Application** | `src/Domain`, `src/Application`, `tests/Domain.Tests`, `tests/Application.Tests`, `tests/Testing` (all fakes except FakeProcessRunner and FakeAdbClient) | plan docs 01–05, solution skeleton | Domain records / value objects, `WorkflowStateMachine`, ports, use cases, `PrepareShortWorkflow`, fakes, publish-safety tests, all green | Infrastructure, Platforms, UI |
| **A2 ADB infrastructure** | `src/Infrastructure.Adb` (implementation; `Abstractions/` is orchestrator-owned), `tests/Infrastructure.Adb.Tests`, `FakeProcessRunner`, `tests/Integration.Tests` (adb part), `docs/adb-setup.md`, `docs/android-setup.md` | `IAdbClient` contract, `UiHierarchy` shape, A1's `DeviceInfo` / `Result` | `AdbClient`, `AdbLocator`, parsers, `AdbDeviceService`, `AdbVideoTransferService` (adapter to A1's port), MediaStore scan/query helper (used by the transfer service), integration tests | Platforms, UI, Domain |
| **A3 Catalog + persistence + media** | `src/Infrastructure` (JsonStore, catalog repo, settings, diagnostics writer, Serilog setup, video probes, file system), `tests/Infrastructure.Tests` | A1 ports (`IMusicCatalog`, `ISettingsStore`, `IWorkflowStateStore`, `IDiagnosticsCollector`, `IVideoProbe`, `IFileSystem`) | Implementations + tests, sample `catalog.json` with "Atomik Circus - My Song", redaction enricher | Adb, Platforms, UI |
| **A4 Android + YouTube automation** | `src/Platforms.Android`, `src/Platforms.Android.YouTube`, their tests, `FakeAdbClient` in `tests/Testing`, `tests/Fixtures/youtube`, `tests/Hardware.Tests` (YouTube part), `docs/youtube-automation.md`, `docs/updating-selectors.md` | `IMobilePlatformAutomation`, `IAdbClient` abstractions, recorded fixtures + `07-youtube-ui-survey.md` | `UiDriver`, selector engine, screen detector, `YouTubeAndroidAutomation`, matcher, mixer, entry strategies, selector JSON, fixture tests, forbidden-selector guard | Application core, UI, ADB process code |
| **A5 WinUI app** | `src/Presentation`, `src/App`, `tests/Presentation.Tests` | A1 use cases + fakes, A2 / A3 DI registrations, progress / manual-action contracts | Main page, device panel, drop zone + picker, catalog editor, settings, progress + ACTION REQUIRED panel, diagnostics page, DI bootstrap, unpackaged publish profile | Any non-UI logic; no ADB or YouTube references |
| **A6 Testing / QA** | Cross-cutting: coverage config, `Integration.Tests` harness, `Hardware.Tests` harness + `hardware-test-log.md`, mutation check of publish safety, acceptance-criteria traceability matrix `docs/traceability.md`, code review of every agent's tests | All | Traceability matrix, gaps filed to the orchestrator, coverage thresholds in CI, flaky-test policy | Production code (may add tests only) |
| **A7 CI / docs / OSS** | `.github/workflows/ci.yml`, `README.md`, `CONTRIBUTING.md`, `SECURITY.md`, `LICENSE`, `docs/architecture.md`, `docs/adding-a-platform.md`, `docs/diagnostics.md`, issue / PR templates, `tools/record-fixture.ps1` | Final architecture and agent docs | Passing CI, complete docs | Source code except doc comments |

Duplication rules: `docs/adb-setup.md` and `docs/android-setup.md` are A2's; A7 links to them. Fakes live only in `tests/Testing`. DI registration extension methods live in each infrastructure project (`AddAdbInfrastructure()`, `AddInfrastructure()` + `AddInfrastructureLogging()` (call logging first), `AddYouTubeAndroid()`, `AddPresentation()`), composed only in `src/App`.

## 3. Dependencies

```
Orchestrator: skeleton + contracts
      |
      v
     A1 (Domain, Application, fakes)  ----------------------------+
      |                    |                    |                 |
      v                    v                    v                 v
     A2 (ADB)             A3 (Persistence)     A5 (UI on fakes)   A6 (traceability starts)
      |                    |                    |
      +----> Orchestrator + user: Phase 13 hardware UI survey (needs A2 + diagnostics page from A5)
                           |
                           v
                          A4 (Android core, YouTube automation, fixtures)
                           |
                           v
              A5 wires real platform; A6 hardware suite; A7 CI/docs finalization
```

A2, A3, A5 run in parallel after A1. A4 starts its platform-neutral part (`UiDriver`, selectors, screen detector) as soon as A2's `IAdbClient` + `UiHierarchy` compile, and its YouTube part only after fixtures exist. A7 scaffolds CI early (build + tests) and finishes docs last.

## 4. Roadmap (phases mapped to agents)

| Phase | Deliverable | Agent | Exit criterion |
|-------|-------------|-------|----------------|
| 1 Requirements | `01-requirements-and-risks.md` | Orchestrator | User validation |
| 2 Architecture | `02-architecture.md`, solution skeleton compiles (empty projects) | Orchestrator | `dotnet build` green |
| 3 Acceptance criteria | `04-acceptance-criteria.md` | Orchestrator | User validation |
| 4 Test plan | `05-test-plan.md` | Orchestrator | — |
| 5 Domain models | Domain project | A1 | Domain tests green |
| 6 Unit tests | Application workflow + fakes + publish-safety | A1 (+A6 review) | AC-W1..W8 green on fakes |
| 7 ADB abstraction | `IAdbClient`, parsers | A2 | Adb tests green |
| 8 Fake ADB | `FakeAdbClient`, `FakeProcessRunner` | A1 / A2 | Used by Application tests |
| 9 Device detection | `AdbDeviceService`, tracking | A2 | AC-D1..D5 (D4 hardware) |
| 10 Video transfer | `AdbVideoTransferService`, MediaStore | A2 | AC-T1..T3 (hardware for T1 / T2) |
| 11 WinUI shell | App + Presentation on fakes | A5 | App runs with fake platform end-to-end |
| 12 Music catalog | Persistence + catalog UI | A3 + A5 | AC-C1..C4 |
| 13 Diagnostic mode | Diagnostics page + fixture recording; **hardware UI survey with the user** | A5 + Orchestrator | Fixtures for all YouTube screens committed |
| 14 YouTube automation | Entry, creator, video selection | A4 | AC-Y1..Y3 |
| 15 Music selection | Sound picker + matcher + manual fallback | A4 | AC-Y4, AC-W3 on hardware |
| 16 Audio configuration | Volume sheet + verification | A4 | AC-Y5, AC-W4 |
| 17 Title / description | Text entry + read-back | A4 | AC-Y6 |
| 18 Manual review state | Navigate to review, stop | A4 + A5 | AC-Y7, AC-W2 |
| 19 Hardware tests | Hardware suite + log | A6 | Suite green on Pixel 11, log committed |
| 20 CI / docs / packaging | CI, docs, publish profile, release checklist | A7 | AC-Q1..Q3 |

## 5. Open-source considerations

- **License**: GPL-3.0-or-later (user decision 2026-09-21). SPDX headers optional; LICENSE file holds the full text. Dependencies must be GPL-compatible (all chosen packages are MIT/Apache-2.0).
- **Trademarks**: README states the project is not affiliated with Google / YouTube / Meta / TikTok; no logos in the repo.
- **Terms of service**: docs make clear the tool automates the user's own device and own account through the public UI, never publishes automatically, and users are responsible for complying with platform terms.
- **Security**: `SECURITY.md` with private disclosure contact; no credentials handled; adb path is user-controlled and validated as an existing executable (no shell string concatenation).
- **Privacy**: no telemetry; diagnostics bundles may contain screenshots of the user's phone, so docs warn before sharing them in issues and provide a redaction checklist.
- **Contributing**: CONTRIBUTING covers TDD expectation, how to record fixtures, how to update selectors, commit style, PR checklist; issue templates for "YouTube UI changed" with fixture attachment instructions.
- **Reproducibility**: `global.json`, central package management, deterministic builds, pinned GitHub Actions versions.
- **Repo hygiene**: `.gitignore` for .NET / VS / WinUI (`bin/`, `obj/`, `*.user`, `.vs/`, `AppPackages/`), `.editorconfig` with C# style rules matching analyzers, `CODEOWNERS` placeholder.
- **Versioning**: SemVer, `CHANGELOG.md` (Keep a Changelog), release built by CI on tag (unpackaged zip, MSIX later).
