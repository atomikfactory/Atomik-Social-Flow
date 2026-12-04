# Security Policy

## Supported versions

Atomik Social Flow is pre-1.0 and has not made its first tagged release yet. Until a 1.0 is
tagged, only the latest `0.x` code on the default branch is supported with security fixes.

| Version | Supported |
|---------|-----------|
| 0.x (main) | yes |
| < 0.1 / pre-release snapshots | no |

This table will be replaced with a normal N / N-1 policy once the project reaches 1.0.

## Reporting a vulnerability

Please report security issues **privately**, not in a public issue, discussion, or pull
request. Use GitHub's private vulnerability reporting for this repository:

1. Go to the repository's **Security** tab.
2. Select **Report a vulnerability**.
3. Fill in the advisory form and submit.

This opens a private channel with maintainers where the report, discussion, and any fix can
stay confidential until a coordinated fix is ready. If private reporting is not enabled or
reachable for some reason, open a minimal public issue asking a maintainer to contact you for
a private channel — do not include vulnerability details in that issue.

## Scope

What this application does and does not handle, so you can judge what a report should cover:

- The app handles **no credentials, tokens, or account secrets**. It never logs into YouTube,
  Google, Instagram, TikTok, or any other service, and stores none of their passwords or
  session tokens.
- USB debugging authorization is a decision the **user makes on their own phone** (the
  "Allow USB debugging?" prompt); the app cannot grant, spoof, or bypass that authorization.
- The `adb` executable path is **user-controlled** (an explicit setting, falling back to
  well-known install locations) and is invoked as a fixed executable with an argument list —
  never via shell string concatenation. A report about argument/shell injection through
  filenames, catalog data, title/description text, or settings values is in scope.
- All persisted data (settings, music catalog, logs, workflow state, diagnostics bundles) is
  local to the machine, under `%LOCALAPPDATA%\AtomikSocialFlow\`. There is no server
  component, no network API, and no telemetry.
- The automation only interacts with apps already installed and authorized on the user's own
  device, through their ordinary UI (ADB input/taps/text and UIAutomator dumps) — not through
  any private API.

Out of scope: vulnerabilities in the YouTube, Instagram, or TikTok apps themselves, or in
`adb`/platform-tools — report those to their respective vendors.

## What to include in a report

- A clear description of the issue and its impact.
- Steps to reproduce, or a minimal example (sample selector JSON, catalog entry, filename,
  etc.) if the issue involves untrusted input.
- The application version/commit, .NET SDK version, and Windows build you tested on.
- Whether the issue requires a specific device state (e.g., a particular Android version) to
  reproduce.

## Diagnostics bundles and public issues

Diagnostics bundles (`%LOCALAPPDATA%\AtomikSocialFlow\diagnostics\...`) contain a
**screenshot and UI dump taken from your phone at the moment of failure**. They can include
your YouTube account name/avatar, video thumbnails, and other on-screen content.

**Do not attach a diagnostics bundle to a public issue, PR, or discussion without reviewing
and redacting it first.** If a maintainer asks for a diagnostics bundle to help debug a
security report, share it only through the private reporting channel above, and redact
anything unrelated to the issue before sending it.
