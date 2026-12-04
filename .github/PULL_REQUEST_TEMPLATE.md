## Summary

<!-- What does this change do, and why? -->

## Checklist

- [ ] Tests were written first (or alongside) the change — this is a TDD project, not backfilled after the fact.
- [ ] All tests are green (`dotnet test AtomikSocialFlow.slnx`, non-hardware suite).
- [ ] `dotnet format AtomikSocialFlow.slnx --verify-no-changes` passes.
- [ ] Docs updated if behavior or a contract changed (`docs/plan/*`, `docs/*.md`, `README.md`).
- [ ] No path was added that could press a Publish/Upload/Post/Submit control automatically (see `docs/architecture.md` §7). If this PR touches `Platforms.*` or the workflow state machine, explain how publish-safety is preserved below.

## Publish-safety note (required if this touches Platforms.* or the workflow state machine)

<!--
Explain how this change keeps the app from ever pressing Publish, e.g.:
- No new member on IMobilePlatformAutomation named publish/post/submit/upload.
- New/changed selectors that could match a Publish button are marked "forbidden": true.
- No new transition into ManualPublish other than the user-recorded MarkPublishedManually.
If this PR doesn't touch that area, write "N/A".
-->

## Test plan

<!-- How did you verify this? Commands run, tests added, manual/hardware verification if applicable. -->
