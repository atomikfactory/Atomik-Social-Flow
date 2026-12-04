namespace AtomikSocialFlow.Platforms.Android.Instagram;

/// <summary>Selector names used by the Instagram page objects, mirroring the keys in
/// <c>Selectors/instagram.selectors.json</c>. Centralized here so a rename only touches one file
/// (and the publish-safety reflection test can allow-list the identifiers that must legitimately
/// resolve Instagram's own share/publish vocabulary for read-only recognition).</summary>
public static class InstagramSelectors
{
    public const string SharedBottomSheetContainer = "shared.bottomSheetContainer";

    public const string EditorRootContainer = "editor.rootContainer";
    public const string EditorCancelButton = "editor.cancelButton";
    public const string EditorRightActionButton = "editor.rightActionButton";
    public const string EditorLeftActionButton = "editor.leftActionButton";
    public const string EditorAddMusicButton = "editor.addMusicButton";
    public const string EditorPreviewContainer = "editor.previewContainer";

    public const string AudioRowSearchEditText = "audio.rowSearchEditText";
    public const string AudioSearchBackButton = "audio.searchBackButton";
    public const string AudioBrowseResultsContainer = "audio.browseResultsContainer";
    public const string AudioSearchResultsContainer = "audio.searchResultsContainer";
    public const string AudioPreviewBarSelectTapTarget = "audio.previewBarSelectTapTarget";
    public const string AudioTrimmerDoneButton = "audio.trimmerDoneButton";
    public const string AudioSongTitle = "audio.songTitle";
    public const string AudioTrackArtist = "audio.trackArtist";

    public const string TimelineContainer = "timeline.container";
    public const string TimelineCloseButton = "timeline.closeButton";
    public const string TimelineNextButton = "timeline.nextButton";
    public const string TimelinePlayButton = "timeline.playButton";
    public const string TimelinePauseButton = "timeline.pauseButton";
    public const string TimelineAudioTrackRow = "timeline.audioTrackRow";
    public const string TimelineVideoClipRow = "timeline.videoClipRow";
    public const string TimelineBackButton = "timeline.backButton";
    public const string TimelineVolumeOptionRow = "timeline.volumeOptionRow";

    /// <summary>The time ruler above the tracks; dragging it scrolls the timeline without touching any clip.</summary>
    public const string TimelineTimebar = "timeline.timebar";

    /// <summary>The video track's audio mute toggle, drawn left of the track only while the timeline sits at 0:00. Its
    /// content-desc reads "Mute track audio" in both states (Pixel 11 Pro, 448.0.0.52.84).</summary>
    public const string TimelineVideoTrackAudioToggle = "timeline.videoTrackAudioToggle";

    /// <summary>"Got it" on the timeline's first-open preview-size hint (docs/plan/09 X5). Not
    /// exercised by a recorded fixture (the survey did not capture this one-time sheet); resolved
    /// best-effort and dismissed only when present, never required.</summary>
    public const string TimelineNuxGotItButton = "timeline.nuxGotItButton";

    public const string AudioVolumeTitle = "audioVolume.title";
    public const string AudioVolumeSubtitle = "audioVolume.subtitle";
    public const string AudioVolumeSlider = "audioVolume.slider";
    public const string AudioVolumeSliderValue = "audioVolume.sliderValue";
    public const string AudioVolumeCancelButton = "audioVolume.cancelButton";
    public const string AudioVolumeDoneButton = "audioVolume.doneButton";

    public const string ShareCaptionInputTextView = "share.captionInputTextView";

    /// <summary>"Save draft" on the share screen (I10). NOT forbidden: tapped only by
    /// <see cref="InstagramAndroidAutomation.SaveDraftAsync" />, from the confirmed review screen.</summary>
    public const string ShareSaveDraftButton = "share.saveDraftButton";

    /// <summary>The review screen's own publish control, labelled "Next" (docs/plan/09 I-Q1: the
    /// survey did not confirm whether one more screen follows). Forbidden: never tapped.</summary>
    public const string ShareShareButton = "share.shareButton";

    public const string ShareActionBarTitle = "share.actionBarTitle";

    /// <summary>"Continue" on the one-time "Others can now download and share your reels" sheet
    /// (docs/plan/09 X5, I1). Dismissed best-effort before interacting with the caption field.</summary>
    public const string ShareNuxContinueButton = "share.nuxContinueButton";

    /// <summary>The action bar's "OK" while the caption is being edited in place (keyboard up); confirms the caption
    /// only. Publishing goes through <see cref="ShareShareButton" /> ("Next", then "Share"), which stays forbidden.</summary>
    public const string ShareCaptionDoneButton = "share.captionDoneButton";

    /// <summary>The "Audience" row's title on the share screen, below the fold; tapping it opens the audience picker.</summary>
    public const string ShareAudienceRow = "share.audienceRow";

    /// <summary>The "Audience" row's current value ("Everyone" or "Close Friends").</summary>
    public const string ShareAudienceValue = "share.audienceValue";

    /// <summary>The share screen's scroll view (the Audience row sits below the fold on a 1080x2410 screen).</summary>
    public const string ShareScrollContainer = "share.scrollContainer";

    public const string AudienceEveryoneToggle = "audience.everyoneToggle";

    /// <summary>FR-14's target: "Close Friends" is the most restrictive audience the picker offers for a reel.</summary>
    public const string AudienceCloseFriendsToggle = "audience.closeFriendsToggle";

    /// <summary>A picker row's radio button; its <c>checked</c> state is the read-back.</summary>
    public const string AudienceRadio = "audience.radio";

    public const string AudienceBackButton = "audience.backButton";

    public const string AudienceNuxHeadline = "audienceNux.headline";

    /// <summary>"OK" on the one-time "Likes and comments will be visible" dialog shown after choosing Close Friends.</summary>
    public const string AudienceNuxOkButton = "audienceNux.okButton";

    /// <summary>"Manage settings" on that same sheet. Forbidden: changes a setting, never tapped
    /// (the task only ever dismisses with "Continue").</summary>
    public const string ShareNuxManageSettingsLink = "share.nuxManageSettingsLink";

    public const string SaveDraftSheetHeader = "saveDraftSheet.header";
    public const string SaveDraftSheetStartOverRow = "saveDraftSheet.startOverRow";

    /// <summary>The leave-editor sheet's own "Save draft" row (I11) — a *different* control from
    /// <see cref="ShareSaveDraftButton" /> on the share screen. Forbidden: this row is never tapped by
    /// this automation (only "Start over", under <see cref="AndroidAutomationOptions.DiscardExistingDraftOnEntry" />,
    /// or nothing, by default).</summary>
    public const string SaveDraftSheetSaveDraftRow = "saveDraftSheet.saveDraftRow";

    public const string SaveDraftSheetKeepEditingRow = "saveDraftSheet.keepEditingRow";

    public const string GalleryCancelButton = "gallery.cancelButton";
    public const string GalleryTitleText = "gallery.titleText";

    /// <summary>Screen names, mirroring the keys in <c>screens</c>. "EditorWithAudio" is
    /// deliberately absent: Instagram's editor shows no readable difference once music is added
    /// (docs/plan/09 I5), so both states detect as <see cref="Editor" />.</summary>
    public static class Screens
    {
        /// <summary>Instagram's main feed/profile activity (<c>InstagramMainActivity</c>), the
        /// screen <see cref="InstagramAndroidAutomation.OpenAppAsync" /> recovers to. No fixture was
        /// ever recorded for it (the survey never left the creation flow, docs/plan/09 §2.2's last
        /// recorded step is the share screen) — the recorded <see cref="GalleryPicker" /> fixture's
        /// "Back to Home" control names this destination, but its own screen was never dumped. The
        /// catalog therefore recognises it defensively rather than positively: activity
        /// <c>.*InstagramMainActivity$</c> (unconfirmed on hardware, see docs/instagram-automation.md
        /// "Recovery from a dirty phone") plus the catalog's <c>forbiddenSelectors</c> listing every
        /// creation-flow screen's own required marker, so it can never be mistaken for one of those
        /// while still resolving confidently once the activity matches.</summary>
        public const string Home = "Home";

        public const string Editor = "Editor";
        public const string AudioBrowser = "AudioBrowser";
        public const string AudioSearchResults = "AudioSearchResults";
        public const string AudioPreviewBar = "AudioPreviewBar";
        public const string AudioTrimmer = "AudioTrimmer";
        public const string Timeline = "Timeline";

        /// <summary>The first-use "Swipe up or down to adjust preview size. / Got it" hint (X5), which covers the
        /// whole timeline window: its dump holds nothing else (Pixel 11 Pro, 448.0.0.52.84).</summary>
        public const string TimelinePreviewSizeNux = "TimelinePreviewSizeNux";
        public const string TimelineAudioOptions = "TimelineAudioOptions";
        public const string AudioVolumeCard = "AudioVolumeCard";

        /// <summary>Serves both the "still typing" and "ready for review" moments: Instagram shows
        /// <c>share_button</c> as soon as the share screen loads, unlike YouTube's Upload Details,
        /// which needs a row expanded first. <see cref="InstagramAndroidAutomation.NavigateToReviewAsync" />
        /// distinguishes "ready" by additionally resolving <see cref="ShareShareButton" />.</summary>
        public const string ShareScreen = "ShareScreen";

        /// <summary>"Who can see your reel": Everyone / Close Friends (Pixel 11 Pro, 448.0.0.52.84).</summary>
        public const string AudiencePicker = "AudiencePicker";

        /// <summary>The one-time dialog after choosing Close Friends ("Likes and comments will be visible", OK).</summary>
        public const string AudienceCloseFriendsNux = "AudienceCloseFriendsNux";

        public const string SaveDraftSheet = "SaveDraftSheet";
        public const string GalleryPicker = "GalleryPicker";
    }
}
