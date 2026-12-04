# Acceptance-criteria traceability matrix

Maps every acceptance criterion in `docs/plan/04-acceptance-criteria.md` to the test(s) that cover
it. See `docs/testing.md` for how to run these suites, the coverage numbers, and the publish-safety
mutation-check result. Status legend:

- **Covered** — at least one automated test (unit/integration) exercises the exact behaviour.
- **Hardware-verified** — verified on a real device; see `docs/hardware-test-log.md` for the dated
  entry. Listed alongside any unit coverage of the same criterion, since most hardware-flagged
  criteria also have non-hardware tests for the parts that can be faked.
- **GAP** — no automated test (and, where noted, no implementation) covers part or all of the
  criterion. Described honestly below rather than stretched to fit an adjacent test.

Test names are given as `Project/ClassName.MethodName` (or the file, where a class groups several
related criteria) so they can be found with the project's own search.

## Device (AC-D)

| AC | Status | Test(s) |
|---|---|---|
| AC-D1 | **PARTIAL / GAP** | Locator resolution fully covered: `Infrastructure.Adb.Tests/AdbLocatorTests` (override/PATH/LocalAppData/ANDROID_HOME/not-found, 7 cases) + `Infrastructure.Adb.Tests/ServiceCollectionExtensionsTests.AddAdbInfrastructure_ConfigureSetsAdbPathOverride_LocatorUsesIt` + `Integration.Tests/AdbLocatorIntegrationTests.Locate_RealEnvironment_FindsAnInstalledAdbNamedAdbExe`. **GAP:** the UI half of this criterion (showing the resolved path in Settings, or a "not found" message with the setup-doc link, while the rest of the UI stays usable) has no implementation to test yet — `src/AtomikSocialFlow.App/Views/SettingsPage.xaml:8` only has a plain "adb path override" text box; there is no bound "resolved path" or "not found" display anywhere in `src/AtomikSocialFlow.Presentation` or `src/AtomikSocialFlow.App`. |
| AC-D2 | Covered | `Presentation.Tests/DeviceViewModelTests.ObserveAsync_NoDevices_ShowsNoDeviceConnected`; Prepare-disabled half via `Presentation.Tests/WorkflowViewModelTests.PrepareCommand_CanExecute_FalseUntilEverythingValid_TrueWhenSatisfied`. |
| AC-D3 | Covered | `Presentation.Tests/DeviceViewModelTests.ObserveAsync_UnauthorizedDevice_ShowsAuthorizeMessage`. |
| AC-D4 | Covered + Hardware-verified 2026-09-22 | `Presentation.Tests/DeviceViewModelTests.ObserveAsync_OneAuthorizedDevice_ShowsModelAndroidVersionConnected` (model/version/"Connected" text; the "within 3 s" latency itself is not independently timed in the unit test). Hardware: `Hardware.Tests/AdbHardwareTests.DeviceDiscovery_ReportsPixelModelAndAndroidVersion`; real Pixel 8 run recorded in `docs/hardware-test-log.md` (2026-09-21/22). |
| AC-D5 | Covered | `Presentation.Tests/DeviceViewModelTests.ObserveAsync_TwoDevices_ShowsPickerPrompt` + `.SelectDeviceCommand_WithMultipleDevices_BindsToChosenSerial`. |
| AC-D6 | Covered | `Application.Tests/PrepareShortWorkflowTests.RunAsync_DeviceLostMidWorkflow_FailsWithDeviceLostCode` + `.RunAsync_DeviceDisappearsMidTransfer_FailsWithDeviceLostBeforeOpeningPlatformApp` (gap test added this pass) + `.RunAsync_StepFailure_CapturesDiagnosticsBeforeReportingFailed` (diagnostics-on-failure, generic to any step incl. device loss) + `Presentation.Tests/WorkflowViewModelTests.PrepareCommand_StepFailure_ShowsFailureMessageAndDiagnosticsPath`. Retry-from-last-state is exercised generically by `WorkflowViewModelTests.RetryCommand_AfterDraftPromptFailure_RerunsPrepareToCompletion` (that specific scenario is a draft prompt, not a lost device, but retries through the same `Retry` path). |

## Video (AC-V)

| AC | Status | Test(s) |
|---|---|---|
| AC-V1 | Covered | `Presentation.Tests/VideoViewModelTests.AcceptDroppedPathsAsync_SingleValidMp4_ShowsSummaryAndIsValid` + `Domain.Tests/VideoAssetTests` (orientation/aspect ratio/raw facts). |
| AC-V2 | Covered | `Presentation.Tests/VideoViewModelTests.AcceptDroppedPathsAsync_MultipleFiles_ShowsOneVideoAtATimeAndSelectsNone`. |
| AC-V3 | Covered | `Presentation.Tests/VideoViewModelTests.AcceptDroppedPathsAsync_NonVideoExtension_ShowsUnsupportedFormatError`. |
| AC-V4 | **PARTIAL / GAP** | Rejection logic covered: `Presentation.Tests/VideoViewModelTests.AcceptDroppedPathsAsync_TooLongVideo_IsRejectedWithMessage` + `Domain.Tests/VideoAssetTests.Validate_DurationOverMax_IsInvalidWithDurationError`. **GAP:** "the limit is editable in Settings" — no `MaxDuration`/similar setting exists in `src/AtomikSocialFlow.Presentation` (`SettingsViewModel`) or `src/AtomikSocialFlow.Application` (`AppSettings`); `MaxDuration` only appears in `src/AtomikSocialFlow.Domain/VideoConstraints.cs` and `VideoValidator.cs`, wired to a fixed `PlatformCapabilities` value, not a user setting. |
| AC-V5 | Covered | `Presentation.Tests/VideoViewModelTests.AcceptDroppedPathsAsync_LandscapeVideo_ShowsWarningButValid` + `Domain.Tests/VideoAssetTests.Validate_LandscapeWhenVerticalRequired_IsValidWithWarning`. |
| AC-V6 | **GAP** | No test (unit, integration, or hardware) actually asserts the source file's bytes/timestamp are unchanged after a full workflow run. `tests/AtomikSocialFlow.Testing/FakeFileSystem.cs:6`'s doc comment claims it "tracks whether each registered file was ever read/written after setup, so tests can assert the source file was left untouched" — but the class (read at `FakeFileSystem.cs:7-40`) has **no such tracking**: it is a plain in-memory metadata dictionary with no call-recording at all, so no test could actually make that assertion against it today even if one tried. Either the comment is stale (should be removed/corrected) or the tracking was never implemented; flagged to the orchestrator either way. |

## Catalog (AC-C)

| AC | Status | Test(s) |
|---|---|---|
| AC-C1 | Covered | `Presentation.Tests/MusicViewModelTests.AddTrackCommand_ValidArtistAndTitle_AddsAndSelectsTrack` + `Domain.Tests/MusicTrackTests.DisplayName_ArtistAndTitle_FormatsWithDash` + `Infrastructure.Tests/Persistence/JsonMusicCatalogTests.AddAsync_NewTrack_PersistsAcrossNewInstances`. |
| AC-C2 | Covered | `Presentation.Tests/MusicViewModelTests.AddTrackCommand_BlankArtistOrTitle_IsRejected` + `Domain.Tests/MusicTrackTests.Constructor_BlankArtist_Throws` / `.Constructor_BlankTitle_Throws`. |
| AC-C3 | Covered | `Infrastructure.Tests/Persistence/JsonFileStoreTests.LoadAsync_V1FileWithV2Migration_MigratesAndAddsDefaultField` (+ `.SaveAsync_AfterMigratedLoad_WritesCurrentSchemaVersion`). |
| AC-C4 | Covered | `Infrastructure.Tests/Persistence/JsonFileStoreTests.LoadAsync_CorruptJson_BacksUpAndReturnsDefault` + `.LoadAsync_CorruptJson_OriginalContentPreservedInBackup`. |

## Audio / metadata inputs (AC-A, AC-M)

| AC | Status | Test(s) |
|---|---|---|
| AC-A1 | Covered | `Presentation.Tests/AudioMixViewModelTests.Defaults_AreOneHundredAndThirty` + `.IsValid_OutOfRangeVolumes_IsFalse` + `Domain.Tests/PercentageTests` (range validation). |
| AC-M1 | Covered | `Presentation.Tests/MetadataViewModelTests.Title_OverOneHundredCharacters_IsInvalidWithError` (+ empty-title case) + `.Description_OverFiveThousandCharacters_IsInvalidWithError` / `.Description_AtFiveThousandCharacters_IsValid` + `Domain.Tests/PublishMetadataTests` (title/description length + empty/whitespace cases). |

## Workflow (AC-W)

| AC | Status | Test(s) |
|---|---|---|
| AC-W1 | Covered | `Application.Tests/PrepareShortWorkflowTests.RunAsync_HappyPath_EndsReadyForReviewCompleted` (ordered call-log assertion included). |
| AC-W2 | Covered | Three independent layers — see `docs/testing.md` "Publish-safety mutation check": `Application.Tests/PublishSafetyTests` (both tests) + `Application.Tests/PrepareShortWorkflowTests.RunAsync_NeverCallsAnythingResemblingPublish` + `Platforms.Android.YouTube.Tests/PublishSafetyReflectionTests` (both tests) + `Domain.Tests/WorkflowStateMachineTests` (4 dedicated tests). Manually mutation-tested this pass (mutation reverted). |
| AC-W3 | Covered | `Application.Tests/PrepareShortWorkflowTests.RunAsync_MusicNotFound_PausesWithManualActionShowingTrackName` + `.ResumeAsync_AfterManualMusic_VerifiesThenContinuesToAudioConfiguration` + `.ResumeAsync_WhenVerifyStillMismatches_StaysPaused` + `.ResumeAsync_AfterMusicNotFound_UnverifiableOnResume_ContinuesOnUserConfirmation` (gap test added this pass). |
| AC-W4 | Covered | `Application.Tests/PrepareShortWorkflowTests.RunAsync_AudioUnverified_PausesWithExpectedMixInInstructions` + `.RunAsync_AudioApplied_LogsVerifiedValues` + `.RunAsync_AudioUnverified_NeverLogsApplied` + the three new `ResumeAsync_AfterAudioUnverified_*` gap tests (Verified/Unverifiable/Mismatch resume outcomes). |
| AC-W5 | Covered | `Application.Tests/PrepareShortWorkflowTests.CancelAsync_DuringTransfer_StopsAndSetsCancelled` (uses a gate + step-reported signal, not a timing race, to prove the stop happens without a partial-file report). |
| AC-W6 | Covered | `Application.Tests/PrepareShortWorkflowTests.RunAsync_StepFailure_CapturesDiagnosticsBeforeReportingFailed` + `Infrastructure.Tests/Diagnostics/DiagnosticsBundleWriterTests` (all 6 tests: every file present, tolerates missing screenshot, summary content) + `Presentation.Tests/WorkflowViewModelTests.OpenDiagnosticsFolderCommand_AfterFailure_OpensDiagnosticsPath`. |
| AC-W7 | Covered | `Application.Tests/ResumeAndCancelUseCaseTests` (`ResumeWorkflowUseCaseTests`: screen-matches / screen-mismatch / no-snapshot / not-paused / platform-not-registered / device-lost — the last 3 added this pass) + `Infrastructure.Tests/Persistence/JsonWorkflowStateStoreTests.SaveAsync_ThenLoadLatestAsync_RoundTrips` + `Presentation.Tests/WorkflowViewModelTests.CheckForResumableSessionAsync_*` (2 tests). |
| AC-W8 | Covered | `Application.Tests/PrepareShortWorkflowTests.RunAsync_CapabilityWithoutMusicAndAudio_SkipsThoseSteps` + `Domain.Tests/WorkflowStateMachineTests.Next_MusicStepEntered_NoMusicOrAudioSupport_SkipsToMetadataEntry` (+ 2 related capability-skip tests). |
| AC-W9 *(FR-13, added 2026-09-22)* | Covered | `Application.Tests/PrepareShortWorkflowTests.RunAsync_FinishSaveDraft_OnDraftCapablePlatform_SavesTheDraftAfterReviewAndEndsInDraftSaved` + `.RunAsync_FinishStopAtReview_NeverCallsSaveDraft` + `Domain.Tests/WorkflowStateMachineTests.Next_ReadyForReviewOnDraftSaved_ReachesDraftSavedOnlyWhenThePlatformSupportsDrafts`. The "fake records no call whose name contains publish/post/share/upload" half is the same generic assertion AC-W2 already covers (`PrepareShortWorkflowTests.RunAsync_NeverCallsAnythingResemblingPublish`), re-run against this scenario, not a separate test. |
| AC-W10 *(FR-13, added 2026-09-22)* | Covered | `Application.Tests/PrepareShortWorkflowTests.RunAsync_SaveDraftUnverified_PausesWithASaveDraftActionAndNeverRetapsByItself` (pause half) + `.ShortDraft_FinishSaveDraft_OnPlatformWithoutDrafts_IsRejectedBeforeAnyDeviceAction` (`SupportsDrafts = false` rejection half, `Domain.Tests`-level `ShortDraft.Create` validation exercised from the Application test). |
| AC-W11 *(FR-14, added 2026-09-22)* | Covered | `Application.Tests/PrepareShortWorkflowTests.RunAsync_RestrictsVisibility_WithoutVerifiedVisibility_PausesInsteadOfReachingReview` + `.RunAsync_RestrictsVisibility_WithVerifiedVisibility_ReachesReview`, both against `FakePlatformAutomation` with `Capabilities.RestrictsVisibility` overridden per `docs/plan/04-acceptance-criteria.md`'s wording. |

## Transfer (AC-T)

| AC | Status | Test(s) |
|---|---|---|
| AC-T1 | Covered | `Application.Tests/RemoteFileNameSanitizerTests` (6 tests: allowed chars, disallowed→`_`, collapsing, uniqueness, extension preserved) + `Infrastructure.Adb.Tests/AdbVideoTransferServiceTests.TransferAsync_HappyPath_CreatesDirectoryPushesScansQueriesAndBuildsReference` (size match, MediaStore ID, remote path recorded) + `Infrastructure.Adb.Tests/MediaStoreCommandsTests`. |
| AC-T2 | **GAP** | No unit, integration, or hardware test exercises a 1.5 GB transfer or asserts a managed-memory-growth bound. The largest transfer exercised anywhere is `Hardware.Tests/AdbHardwareTests.PushPullDelete_RoundTripsA1MegabyteFile` (~1 MB) and the hardware-log's ~5.25 MB test clip; `AdbClientTests.PushFileAsync_Success_ReportsProgressFromPercentLinesAndReturnsSummaryBytes` uses a 1000-byte fixture. Progress reporting itself (the mechanism this criterion also covers) is well tested at small scale; the specific 1.5 GB / +50 MB memory-growth claim is untested at any scale. |
| AC-T3 | Covered | `Infrastructure.Adb.Tests/AdbVideoTransferServiceTests.TransferAsync_PushFails_PropagatesError` (maps to `AdbErrorCodes.DeviceLost`) + `Infrastructure.Adb.Tests/AdbClientTests.ExecuteShellAsync_DeviceNotFoundStdErr_MapsToDeviceLost` + `Application.Tests/TransferVideoUseCaseTests.ExecuteAsync_TransferFails_ReturnsMappedError`. |

## YouTube automation (AC-Y)

| AC | Status | Test(s) |
|---|---|---|
| AC-Y1 | Covered | `Platforms.Android.YouTube.Tests/ScreenDetectionFixtureTests.Detect_EveryFixture_MatchesItsMappedScreenConfidentlyAndNothingElseAmbiguously` (every recorded fixture, confidence ≥ 0.8 for its own screen, < 0.5 for every other). |
| AC-Y2 | Covered + Hardware-verified 2026-09-22 | `Platforms.Android.YouTube.Tests/YouTubeAndroidAutomationTests.OpenAppAsync_AlreadyOnHome_SucceedsWithNoRecoveryBackPresses` + `.OpenAppAsync_SomeOtherScreenShowing_RecoversWithASingleBackPress`. Hardware: `Hardware.Tests/YouTubeAndroidAutomationHardwareTests.OpenAppAsync_FromWhateverScreenIsShowing_ReachesHome`. |
| AC-Y3 | Covered + Hardware-verified 2026-09-22 | `Platforms.Android.YouTube.Tests/YouTubeAndroidAutomationTests.SelectVideoAsync_HappyPath_TapsThumbnailNextAndDoneInOrder` + `.OpenCreatorAsync_DraftPromptShown_ByDefault_...` / `.OpenCreatorAsync_DraftPromptShown_WithDiscardOption_...` (draft-prompt handling discovered on hardware, per `docs/hardware-test-log.md` E2E run 3). Hardware: `docs/hardware-test-log.md` run 4 (pass). |
| AC-Y4 | Covered + Hardware-verified 2026-09-22 | `Platforms.Android.YouTube.Tests/YouTubeMusicMatcherTests` (7 tests: exact/case/diacritics/punctuation/ambiguous/alias/no-candidates) + `.YouTubeAndroidAutomationTests.SelectMusicAsync_ResultsPopulateAfterDelay_WaitsForRowsThenSelects` / `.SelectMusicAsync_NoConfidentMatch_LeavesPickerOpenAndTapsNoRowOrAddButton`. Hardware: `docs/hardware-test-log.md` E2E run 2 (found and fixed the duplicate-row/late-loading issues), run 4 (pass). |
| AC-Y5 | Covered + Hardware-verified 2026-09-22 | `Platforms.Android.YouTube.Tests/YouTubeAudioMixerTests.ApplyAsync_DefaultMix_TapsOnlyTheMusicSliderAndVerifies` + `.ApplyAsync_SliderNeverConverges_ReturnsUnverified`. Hardware: `docs/hardware-test-log.md` run 4 ("volume 100%/30% read back by the mixer during the run"). |
| AC-Y6 | Covered (unit) / **Hardware GAP noted** | `Platforms.Android.YouTube.Tests/YouTubeAndroidAutomationTests.EnterMetadataAsync_HappyPath_EntersAndVerifiesTitleAndDescription` + `.EnterMetadataAsync_TitleTypingRejectedAsUnsupportedText_...` / `.EnterMetadataAsync_DescriptionTypingRejectedAsUnsupportedText_...` (non-ASCII policy) + `Infrastructure.Adb.Tests/AdbClientTests.SendTextAsync_NonAsciiText_ReturnsUnsupportedTextWithoutRunningAnyProcess` + `AdbTextEscaperTests.Escape_NonAsciiCharacter_ReturnsUnsupportedText`. `docs/hardware-test-log.md` explicitly lists as open item #3: "Non-ASCII titles were not exercised (the run used ASCII only)" — the policy is unit-tested but not yet hardware-verified. |
| AC-Y7 | Covered + Hardware-verified 2026-09-22 | `Platforms.Android.YouTube.Tests/YouTubeAndroidAutomationTests.NavigateToReviewAsync_ReadyForReviewScreen_ReturnsReadyAndTapsNothing` / `.NavigateToReviewAsync_StillOnUploadDetailsExpanded_ReturnsNotReady` + `Presentation.Tests/WorkflowViewModelTests.PrepareCommand_HappyPath_EndsReadyForReviewWithCompletionMessage`. Hardware: `docs/hardware-test-log.md` run 4 ("'Upload Short' visible and never tapped"). |
| AC-Y8 | Covered | `Platforms.Android.Tests/UiDriverTests.TapAsync_ForbiddenSelector_ThrowsBeforeAnyAdbCall`. |
| AC-Y-visibility *(FR-14, added 2026-09-22)* | Covered (unit) / **Hardware GAP** | `Platforms.Android.YouTube.Tests/YouTubeAndroidAutomationTests.EnterMetadataAsync_HappyPath_EntersTitleDescriptionAndConfirmsPrivateVisibility` + `.EnterMetadataAsync_VisibilityStillPublicAfterTappingPrivate_ReturnsNullVerifiedVisibilityAndTapsNothingElse` + `.EnterMetadataAsync_VisibilityPickerNeverAppears_ReturnsNullVerifiedVisibilityWithoutFailingTitleOrDescription` + `Platforms.Android.YouTube.Tests/VisibilityPixelReaderTests` (all 6: only-Private-bright selects Private, only-Public/only-Unlisted-bright, no-row-bright, more-than-one-row-bright, and out-of-capture-bounds all return null rather than guessing). **Hardware GAP:** `docs/hardware-test-log.md`'s 2026-09-22 evening entry records a manual *survey* of the "Set visibility" picker's pixel behaviour (the fixtures this code and these tests are built from), not a run of the automated `YouTubeAndroidAutomation.EnterMetadataAsync`/`SaveDraftAsync` visibility path itself — no hardware run has exercised the shipped code end to end yet. |
| AC-Y-draft *(FR-13, added 2026-09-22)* | Covered (unit) / **Hardware GAP** | `Platforms.Android.YouTube.Tests/YouTubeAndroidAutomationTests.SaveDraftAsync_OnReviewScreen_TapsSaveDraftNotUploadAndReportsSavedWhenHomeFollows` (asserts the tap's coordinates land inside "Save draft"'s bounds and outside "Upload Short"'s, against the real review-screen fixture) + `.SaveDraftAsync_NotOnReviewScreen_ReturnsUnverifiedAndTapsNothing`. **Hardware GAP:** no `docs/hardware-test-log.md` entry yet records tapping "Save draft" for real and confirming YouTube returns to Home/the camera afterward. |

## Platform selection (AC-P)

Criteria text from `docs/plan/09-tiktok-instagram.md` §7 (not yet folded into
`docs/plan/04-acceptance-criteria.md` as of this pass).

| AC | Status | Test(s) |
|---|---|---|
| AC-P1 | Covered | `Presentation.Tests/VideoViewModelTests.SwitchingPlatform_RevalidatesTheCurrentFileAgainstTheNewConstraints` + `.SwitchingPlatform_WithNoFileSelectedYet_DoesNothing` + `Presentation.Tests/MetadataViewModelTests.SwitchingPlatform_RelabelsAndRevalidatesAgainstTheNewLimits` + `Presentation.Tests/PlatformSelectionViewModelTests.Constructor_SelectsTheFirstRegisteredPlatform_WithDefaultFinish` (the "every registered platform is offered" half — `Platforms` is built from `IPlatformAutomationRegistry.All()`, so all three appear once registered in DI; not separately asserted against a live three-platform registry in this test). |
| AC-P2 | Covered | `Presentation.Tests/WorkflowViewModelTests.BuildInitialSteps_ForYouTube_UsesYouTubeLabelsAndTitleDescriptionSteps` + `.SwitchingToInstagram_RelabelsStepsAndCollapsesTitleDescriptionIntoOneCaptionStep` + `Presentation.Tests/MetadataViewModelTests.YouTube_ShowsTitleLabelAndDescriptionBox` + `.PlatformWithoutDescription_ShowsCaptionLabelAndHidesDescriptionBox` (TikTok not separately asserted; Instagram and TikTok share the same `SupportsDescription = false` code path). |
| AC-P3 | **GAP** | No test, because no implementation: the Prepare page's platform picker (`PlatformSelectionViewModel`) keeps exactly **one** selection at a time by design ("Phase 1", `docs/architecture.md` §3/§10) — there is no multi-select "All" chip, no per-platform union validation, and the Title field's visibility is driven by the single selected platform's `SupportsDescription`, not a "strictest of several selected platforms" rule. `PlatformSelectionViewModelTests.SelectPlatform_DeselectsEveryOtherPlatform`/`.CheckingOneChoice_DirectlyThroughItsIsSelectedProperty_AlsoEnforcesExclusivity` prove the *opposite* of AC-P3's premise (exclusivity, not union) on purpose, given today's UI. |
| AC-P4 | **PARTIAL / GAP** | The batch **engine** is covered: `Application.Tests/PrepareBatchWorkflowTests.RunAsync_ThreePlatformsStopAtReview_PausesAtEachThenAllReadyForReviewOnceContinued` + `.RunAsync_ThreePlatformsSaveDraft_NoPauseAllDraftSavedAndSaveDraftCalledOncePerPlatform` + `.RunAsync_FailureOnSecondPlatform_FirstStaysReadyForReview_ContinueRunsThirdWithMixedSummary` (the "a failure on one platform does not affect platforms already ready for review" clause) + `.RunAsync_SinglePlatformBatch_BehavesLikeAPlainRunThenNeedsOneContinueToComplete` (transfer-once-per-run half — see `docs/architecture.md` §3 for the "once per platform, not truly shared" caveat) + `SkipCurrentAsync_*`/`RetryCurrentAsync_*`/`CancelAsync_*` tests for Skip/Cancel. **GAP:** nothing in `Presentation`/`App` constructs a `PrepareBatchWorkflow` or drives a multi-platform run from the UI (`docs/traceability.md` AC-P3, `docs/architecture.md` §3/§10) — the criterion's "the Prepare page runs several platforms in one push" half has no UI-level test because there is no UI path to it yet. |

## Instagram automation (AC-I)

Criteria text from `docs/plan/09-tiktok-instagram.md` §7 (AC-I1..I8; not yet folded into
`docs/plan/04-acceptance-criteria.md` except AC-I8, which is there under that name). All
**unit/fixture-tested only** — see `docs/instagram-automation.md` "Hardware status": no
`docs/hardware-test-log.md` entry exists for Instagram.

| AC | Status | Test(s) |
|---|---|---|
| AC-I1 *(intent entry lands in the editor)* | Covered (unit) / Hardware GAP | `Platforms.Android.Instagram.Tests/InstagramAndroidAutomationTests.OpenAppAsync_PhoneUnlocked_LaunchesThePackageAndSucceedsWithNoOtherCalls` + `.OpenAppAsync_PhoneLocked_StopsWithDeviceLockedBeforeTouchingAnything` + `.OpenCreatorAsync_HappyPath_SendsShareIntentAndWaitsForEditor` + `.OpenCreatorAsync_VideoWithNoContentUri_ThrowsArgumentException` + `.SelectVideoAsync_EditorShowsThePreview_Succeeds`. |
| AC-I2 *(music matched and verified through the timeline row)* | Covered (unit) / Hardware GAP | `InstagramAndroidAutomationTests.SelectMusicAsync_HappyPath_MatchesFirstSearchResultAndAddsIt` + `.SelectMusicAsync_NoConfidentMatch_LeavesPickerOpenAndTapsNoRowOrArrow` + `.VerifyMusicSelectedAsync_TimelineShowsTheAddedTrack_ReturnsVerified` + `InstagramMusicMatcherTests` (7 tests) + `InstagramTrackRowTests` (10 tests, row-parsing edge cases). |
| AC-I3 *(music volume applied and read back)* | Covered (unit) / Hardware GAP | `InstagramAndroidAutomationTests.ConfigureAudioMixAsync_BothSlidersAlreadyAtTarget_AppliesAndReturnsToTheEditor` + `InstagramAudioMixerTests.ApplyAsync_BothSlidersAlreadyAtTarget_ReturnsApplied` + `.ApplyAsync_SliderConvergesAfterOneCorrection_ReturnsUnverifiedWithConvergedMusicVolume_WhenVideoClipRowIsMissing` + `.ApplyAsync_RealRecordedSingleDragNeverConverges_ReturnsUnverifiedWithObservedMusicVolume` (the original-audio side stays `Unverified` by design — see `docs/instagram-automation.md` "Known limitations"). |
| AC-I4 *(caption entered and read back)* | Covered (unit) / Hardware GAP | `InstagramAndroidAutomationTests.EnterMetadataAsync_HappyPath_DismissesTheNuxSheetAndEntersTheCaption`. |
| AC-I5 *(stops on the share screen with `share_button` visible)* | Covered (unit) / Hardware GAP | `InstagramAndroidAutomationTests.NavigateToReviewAsync_ShareScreenWithShareButtonVisible_ReturnsReadyAndTapsNothing` + `.NavigateToReviewAsync_StillOnTheEditor_ReturnsNotReady`. |
| AC-I6 *(`share_button` never tapped: reflection + forbidden tests)* | Covered | `Instagram.Tests/ForbiddenSelectorTests.TapAsync_ShareButton_ThrowsForbiddenActionExceptionBeforeAnyAdbCall` + `.SelectorCatalog_ShareScreen_SaveDraftAndShareButtonResolveToDifferentNodes` + `PublishSafetyReflectionTests.PublicSurface_NeverNamesAPublishAction` (both assemblies) + `.SelectorCatalog_EverySelectorLookingLikeAPublishControl_IsMarkedForbidden`. |
| AC-I7 *(`save_draft_button` only by `SaveDraftAsync`)* | Covered (unit) / Hardware GAP | `InstagramAndroidAutomationTests.SaveDraftAsync_OnReviewScreen_TapsSaveDraftNotShareAndReportsSavedOnceTheShareScreenIsGone` + `.SaveDraftAsync_NotOnReviewScreen_ReturnsUnverifiedAndTapsNothing` + `ForbiddenSelectorTests.TapAsync_SaveDraftSheetSaveDraftRow_ThrowsForbiddenActionExceptionBeforeAnyAdbCall` (the *leave-editor* sheet's own, different "Save draft" row, also forbidden — `docs/instagram-automation.md` "Saving a draft"). |
| AC-I8 *(FR-14: most restrictive audience option if any, else `RestrictsVisibility = false` and nothing tapped)* | **PARTIAL / GAP** | `InstagramCapabilities.Value.RestrictsVisibility` is `false` in the shipped code (`src/AtomikSocialFlow.Platforms.Android.Instagram/InstagramCapabilities.cs`), and `EnterMetadataAsync` genuinely contains no visibility-setting code path to test — there is nothing for a "nothing tapped" test to exercise. **GAP:** no test asserts `RestrictsVisibility` is `false` directly (unlike TikTok's `ServiceCollectionExtensionsTests.AddTikTokAndroid_ResolvesAFullyWiredTikTokAutomation` asserting `true`), and open question I-Q1 (whether Instagram offers an audience control on a screen past "Next" the survey never reached) is unconfirmed by hand or on hardware — see `docs/instagram-automation.md` "Metadata and visibility". |

## TikTok automation (AC-K)

Criteria text from `docs/plan/09-tiktok-instagram.md` §7 (AC-K1..K8; not yet folded into
`docs/plan/04-acceptance-criteria.md` except AC-K8, which is there under that name). All
**unit/fixture-tested only** — see `docs/tiktok-automation.md` "Hardware status": the
2026-09-22-evening hardware-test-log entry recorded the "Who can view this post" sheet by a
**manual survey**, not a run of `TikTokAndroidAutomation` itself. *(That sheet is no longer part of
AC-K8 as of 2026-09-28, plan 11 D6 — see AC-K8's row below.)*

| AC | Status | Test(s) |
|---|---|---|
| AC-K1 *(intent entry)* | Covered (unit) / Hardware GAP | `Platforms.Android.TikTok.Tests/TikTokAndroidAutomationTests.OpenCreatorAsync_ShareIntent_LandsInEditor` + `.OpenCreatorAsync_NoContentUri_FailsWithoutLaunchingAnyIntent` + `.SelectVideoAsync_EditorAlreadyShowing_SucceedsWithoutTapping` (the `OpenAppAsync_*`/Home-recovery tests cover a related but separate concern — reaching `Home` before the intent is ever sent — not part of this criterion's text). |
| AC-K2 *(music matched only within the sheet tabs, manual action otherwise)* | Covered (unit) / Hardware GAP | `TikTokAndroidAutomationTests.SelectMusicAsync_TargetAlreadySelectedInFirstTabChecked_SkipsReselectTapAndClosesSheet` + `.SelectMusicAsync_DifferentSoundAlreadySelected_DeselectsWrongRowThenSelectsTarget` + `.SelectMusicAsync_NoConfidentMatchInAnyTab_ReturnsNotFoundAndNeverOpensSearch` (proves the Search tab/`ChooseMusicActivity` is never opened, T5) + `.VerifyMusicSelectedAsync_TitleMatches_ReturnsVerified` + `.VerifyMusicSelectedAsync_NoSoundAdded_ReturnsMismatch` + `TikTokMusicMatcherTests` (6 tests) + `TikTokSoundRowTests` (7 tests, including the missing-`tv_author` "original sound" case). |
| AC-K3 *(volume set, `Unverified` accepted)* | Covered (unit) / Hardware GAP | `TikTokAndroidAutomationTests.ConfigureAudioMixAsync_HappyPath_ReopensSoundSheetThenVolumeSheetAndReturnsToEditor` + `TikTokAudioMixerTests.ApplyAsync_DefaultMix_ScansBothSlidersWithinToleranceAndReportsApplied` + `.ApplyAsync_ScanDisagreesWithTargetBeyondTolerance_ReturnsUnverifiedWithObserved` + `.ApplyAsync_ScreenshotCaptureFails_ReturnsUnverifiedRatherThanFailing` + `TikTokSliderPixelScannerTests` (6 tests: thumb-at-30%, filled/empty transition without a thumb, 0%/100% edges, ambiguous scan returns null, degenerate bounds returns null). |
| AC-K4 *(caption entered and read back)* | Covered (unit) / Hardware GAP | `TikTokAndroidAutomationTests.EnterMetadataAsync_HappyPath_TypesCaptionAndNeverOpensWhoCanViewSheet` + `.EnterMetadataAsync_CaptionTypingRejectedAsUnsupportedText_ReturnsPartiallyEnteredWithoutFailing` (renamed 2026-09-28, plan 11 D6 — the test used to be named `..._TypesCaptionSetsOnlyYouVisibilityAndVerifiesBoth`). |
| AC-K5 *(stops on the post page with `Post` visible)* | Covered (unit) / Hardware GAP | `TikTokAndroidAutomationTests.NavigateToReviewAsync_PostPageWithCaptionFilled_ReturnsReadyAndTapsNothing` + `.NavigateToReviewAsync_CaptionStillEmpty_ReturnsNotReady`. |
| AC-K6 *(`Post`/`Your Story`/`Share` never tapped, `Drafts` only by `SaveDraftAsync`)* | Covered | `TikTok.Tests/ForbiddenSelectorTests.TapAsync_ForbiddenSelector_ThrowsBeforeAnyAdbCall` (`[Theory]` over `editor.yourStory`, `editor.share`, `post.postButton`, `close.sendToFriends`) + `.SelectorCatalog_DraftsAndPostButtons_ResolveToDifferentNodesOnThePostPageFixture` + `PublishSafetyReflectionTests.PublicSurface_NeverNamesAPublishAction` (both assemblies) + `.SelectorCatalog_EverySelectorLookingLikeAPublishControl_IsMarkedForbidden` + `TikTokAndroidAutomationTests.SaveDraftAsync_OnReviewScreen_TapsDraftsNotPostAndReportsSavedWhenScreenChanges` + `.SaveDraftAsync_NotOnReviewScreen_ReturnsUnverifiedAndTapsNothing`. |
| AC-K7 *(FR-13, mirrors AC-I7/AC-Y-draft)* | Covered (unit) / Hardware GAP | Same tests as AC-K6's `SaveDraftAsync_*` pair, plus `ServiceCollectionExtensionsTests.AddTikTokAndroid_ResolvesAFullyWiredTikTokAutomation` asserting `Capabilities.SupportsDrafts` is `true`. |
| AC-K8 *(superseded 2026-09-28, plan 11 D6 — was FR-14: "Only you" set and read back before `ReadyForReview`)* | Covered (unit) | User decision 2026-09-28 reverses the original criterion: "for tiktok, skip the 'only you can view this post' for 'who can view this post', keep the default to everyone". TikTok now ships with `TikTokCapabilities.RestrictsVisibility = false`; the automation never opens the "Who can view this post" sheet and only reads the post page's visibility row back for logging. Tests (renamed from the "Only you"-era names): `TikTokAndroidAutomationTests.EnterMetadataAsync_HappyPath_TypesCaptionAndNeverOpensWhoCanViewSheet` + `.EnterMetadataAsync_VisibilityRowUnresolvable_ReturnsEnteredWithNullVisibilityWithoutFailing` + `ServiceCollectionExtensionsTests.AddTikTokAndroid_ResolvesAFullyWiredTikTokAutomation` (now asserts `RestrictsVisibility.ShouldBeFalse()`). The old Hardware GAP (confirming the `WhoCanViewSheet`/`PostPageOnlyYou` fixtures by manual survey, `docs/hardware-test-log.md` 2026-09-22 evening) no longer applies since the shipped automation does not use that sheet. |

## Plan 11 — music failure continues, TikTok 47.1.3 (2026-09-28)

Criteria text from `docs/plan/11-music-failure-continues.md` (not yet folded into
`docs/plan/04-acceptance-criteria.md` as its own AC numbers). D6 (TikTok visibility) is AC-K8 above;
the rows below cover D1-D5 (a failed music step no longer stops the run) and M1-M4 (TikTok 47.1.3
sound-search fixes).

| Decision | Status | Test(s) |
|---|---|---|
| D1-D5 *(a failed `SelectMusicAsync`/`VerifyMusicSelectedAsync` no longer fails the run; the engine leaves the music picker and continues to caption entry)* | Covered (unit) | `Application.Tests/PrepareShortWorkflowTests.RunAsync_MusicSelectionFails_LeavesPickerAndSkipsToMetadataEntry` + `.RunAsync_MusicSelectionFails_BackInEditorWithSound_WarningNamesTheSound` + `.RunAsync_MusicSelectionFails_LeavePickerUnsupported_FailsWithOriginalErrorAndOnlyOneDiagnosticsCapture` + `.RunAsync_MusicSelectionFails_LeavePickerItselfFails_FailsWithTheOriginalMusicErrorNotThePickerError` + `.RunAsync_MusicSelectionFails_PhoneLocksDuringRecovery_PausesToUnlockInsteadOfSkipping` + `.RunAsync_MusicSelectionFails_DeviceLost_FailsWithoutCallingLeaveMusicPicker` + `.RunAsync_LeaveMusicPickerThrows_FailsWithOriginalErrorInsteadOfThrowing` + `.ResumeAsync_VerifyMusicFailsThenLeaveMusicPickerThrows_FailsWithOriginalErrorInsteadOfThrowing` + `.RunAsync_CancelledWhileLeaveMusicPickerRuns_EndsCancelledInsteadOfThrowing` + `.ResumeAsync_VerifyMusicFailsThenCancelledWhileLeaveMusicPickerRuns_EndsCancelledInsteadOfThrowing` + `.RunAsync_MusicStepThrows_SkipsToMetadataEntryInsteadOfFailingTheRun`. New domain contract: `MusicPickerExit` (`docs/plan/03`) — `IMobilePlatformAutomation.LeaveMusicPickerAsync`. |
| TikTok `LeaveMusicPickerAsync` (implements `MusicPickerExit` for the sound sheet, search results, and volume sheet) | Covered (unit) / Hardware GAP | `Platforms.Android.TikTok.Tests/TikTokAndroidAutomationTests.LeaveMusicPickerAsync_SoundSheetWithAutoSelectedDrive_DeselectsThenBackReachesEditor` + `.LeaveMusicPickerAsync_SoundSearchResultsThenSoundSheet_PressesBackTwiceThenReachesEditor` + `.LeaveMusicPickerAsync_AlreadyOnEditor_ReturnsImmediatelyWithNoActionTaken` + `.LeaveMusicPickerAsync_SoundStillAttachedAfterOneReopen_ReturnsBackInEditorWithSound` + `.LeaveMusicPickerAsync_DeselectTapDoesNotStick_PressesBackInsteadOfRetappingThenReportsSoundAfterOneReopen` + `.LeaveMusicPickerAsync_UnknownScreen_ReturnsFailureWithoutPressingAnything` + `.LeaveMusicPickerAsync_VolumeSheet_TapsDoneThenBackNeverPressingBackOnEditor` + `.LeaveMusicPickerAsync_NeverLeavesSoundSearchResults_FailsAfterMaxActionsWithoutExceedingBound`. |
| Instagram `LeaveMusicPickerAsync` (implements `MusicPickerExit` for the audio search/trimmer/timeline/volume screens) | Covered (unit) / Hardware GAP | `Platforms.Android.Instagram.Tests/InstagramAndroidAutomationTests.LeaveMusicPickerAsync_AlreadyOnEditorWithNoAudioAttached_ReturnsBackInEditorWithoutPressingBack` + `.LeaveMusicPickerAsync_FromAudioSearchResultsWithKeyboardUp_PressesBackTwiceThenReturnsBackInEditor` + `.LeaveMusicPickerAsync_FromAudioTrimmer_LeavesByBackNeverTappingDoneThenReturnsBackInEditor` + `.LeaveMusicPickerAsync_EditorWithAudioLeftOver_ReturnsBackInEditorWithSoundNamingTheTrack` + `.LeaveMusicPickerAsync_AudioTrackRowTextIsBlank_ReportsUnknownAudio` + `.LeaveMusicPickerAsync_UnrecognisedScreen_FailsImmediatelyWithoutPressingAnything` + `.LeaveMusicPickerAsync_NeverReachesTheEditor_FailsAfterTheBoundedNumberOfBackPresses` + `.LeaveMusicPickerAsync_FromTimelineWithAudioStillAttached_ClosesTheTimelineThenReturnsBackInEditorWithSound` + `.LeaveMusicPickerAsync_FromTimelineAudioOptions_TapsBackNeverDeleteOrVolumeThenReachesEditor` + `.LeaveMusicPickerAsync_FromAudioVolumeCard_TapsCancelNeverDoneThenReachesEditor`. |
| M1-M4 *(TikTok auto-updated 46.9.3 → 47.1.3 on the Pixel 11, 2026-09-25; sound-sheet Search icon and search `EditText`s lost their content descriptions)* | Covered (unit) / Hardware GAP | `TikTokAndroidAutomationTests.SelectMusicAsync_TikTok47_1_3_SearchIconLostContentDescription_FallsBackToTabRowPositionAndFindsOcrMatch` + `.TikTok46_9_3And47_1_3_SoundSheetFixtures_BothResolveTheSearchIconToTheSamePoint`, against real 47.1.3 fixtures (`tests/Fixtures/tiktok/47.1.3/`). See `docs/tiktok-automation.md` "TikTok 47.1.3" for the id-free fallback details; hardware GAP because these fixes are fixture-tested only, not yet run against the live 47.1.3 app. |

## Diagnostics (AC-X)

| AC | Status | Test(s) |
|---|---|---|
| AC-X1 | Covered | `Presentation.Tests/DiagnosticsViewModelTests` (all 8 tests: screenshot, hierarchy-flattening, current-activity, tap/swipe/text, launch YouTube, record fixture — each asserts the right `IAdbClient` member was called for the selected serial). |
| AC-X2 | Covered | `Infrastructure.Tests/Diagnostics/FixtureRecorderTests.RecordAsync_AllCapturesSucceed_WritesFilesUnderVersionAndScreenFolder` + `Presentation.Tests/DiagnosticsViewModelTests.RecordFixtureCommand_UsesSelectedSerialAndScreenName`. |

## Quality gates (AC-Q)

| AC | Status | Test(s) |
|---|---|---|
| AC-Q1 | Covered (manual, no CI configured) | `dotnet build AtomikSocialFlow.slnx -c Release -warnaserror` and `dotnet format AtomikSocialFlow.slnx --verify-no-changes --no-restore`, run locally before every release (`CONTRIBUTING.md` "Releasing"). A6 re-ran both locally this pass (`dotnet build` on every touched project: 0 warnings/errors; see "Verification" below for the `dotnet format` result on A6's own changes). |
| AC-Q2 | Covered (manual, this pass) | Coverage report: `dotnet test -- --coverage --coverage-output-format cobertura`. Threshold: `tools/check-coverage-thresholds.ps1` (added this pass), run locally against the merged reports, fails if Domain or Application drops below 85%. Current numbers (2026-09-21): Domain 93.23%, Application 90.44% — both above threshold. See `docs/testing.md` "Coverage" for the full per-assembly table and why 3 other assemblies are not yet gated. |
| AC-Q3 | **Not automated (doc-review only)** | `README.md` and `docs/adding-a-platform.md` both exist (A7-owned). This criterion (a new developer builds and runs in under 15 minutes; the Instagram walkthrough needs no code) is inherently a manual/doc-review gate, not something this pass ran a timed trial of. Recorded here as out of scope for automated testing rather than silently skipped. |

## Summary

Updated 2026-09-22 to add the Phase 14 rows (AC-W9..11, AC-Y-visibility, AC-Y-draft, AC-P1..4,
AC-I1..8, AC-K1..8 — 25 criteria, `docs/plan/09-tiktok-instagram.md` §7). The original 42 rows above
this addition are unchanged from the prior pass.

| | Count |
|---|---:|
| Covered (fully) | 37 (+7: AC-W9, AC-W10, AC-W11, AC-P1, AC-P2, AC-I6, AC-K6) |
| Covered + Hardware-verified | 6 (AC-D4, AC-Y2, AC-Y3, AC-Y4, AC-Y5, AC-Y7) — unchanged; none of the new Instagram/TikTok criteria have a hardware run yet |
| Partial (covered in part, with a named gap) | 20 (+17: AC-Y-visibility, AC-Y-draft, AC-P4, AC-I1-5/I7/I8, AC-K1-5/K7/K8 — all but AC-P4 are the "unit/fixture-tested, no hardware run" gap shared across Instagram and TikTok) |
| GAP (no automated coverage) | 3 (+1: AC-P3 — no multi-select platform picker exists to test) |
| Not automatable (doc-review gate) | 1 (AC-Q3) |
| **Total criteria** | **67** |

Every GAP and PARTIAL above is a description of missing coverage or missing implementation, not a
disagreement with how something currently works. See `docs/testing.md` "Bugs found" — none of these
rose to the level of a production bug during this pass. The dominant new theme is **hardware
verification, not test coverage**: Instagram's and TikTok's automations are as thoroughly
unit/fixture-tested as YouTube's was before its first hardware run — the gap is real device time, not
missing tests (see `docs/instagram-automation.md`/`docs/tiktok-automation.md` "Hardware status").
