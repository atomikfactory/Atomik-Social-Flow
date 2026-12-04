namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>Selector names used by the YouTube page objects, mirroring the keys in
/// <c>Selectors/youtube.selectors.json</c>. Centralized here so a rename only touches one file
/// (and the publish-safety reflection test can allow-list the identifiers that must legitimately
/// contain "upload"/"post"/etc. as YouTube's own UI vocabulary).</summary>
public static class YouTubeSelectors
{
    public const string HomeCreateButton = "home.createButton";
    public const string HomeLogo = "home.logo";

    public const string CameraCloseButton = "camera.closeButton";
    public const string CameraGalleryButton = "camera.galleryButton";
    public const string CameraModeButtonShort = "camera.modeButtonShort";

    public const string GalleryHeaderTitle = "gallery.headerTitle";
    public const string GalleryGrid = "gallery.grid";
    public const string GallerySelectedBadge = "gallery.selectedBadge";
    public const string GalleryNextButton = "gallery.nextButton";

    /// <summary>Title of the "Continue your draft video?" dialog shown when a previous creation was interrupted.</summary>
    public const string DraftTitle = "draft.title";

    /// <summary>"Start over" button of the draft dialog (discards the existing draft).</summary>
    public const string DraftStartOver = "draft.startOver";

    /// <summary>"Continue" button of the draft dialog (resumes the existing draft).</summary>
    public const string DraftContinue = "draft.continue";

    /// <summary>"Discard edits" on the sheet YouTube shows when Back is pressed inside the Shorts creator with unsaved edits.
    /// Resolved by content-desc only: on 2026-09-22 (YouTube 21.37.47) the sheet's resource ids were
    /// <c>close_bottom_sheet_reshoot</c> for the destructive option and <c>close_bottom_sheet_exit</c> for the saving
    /// one, the opposite of what the catalog assumed, so an id strategy could tap "Save as draft" by mistake.</summary>
    public const string DiscardEditsDiscard = "discardEdits.discard";

    /// <summary>"Save as draft" on that sheet. Never tapped by the automation.</summary>
    public const string DiscardEditsSaveDraft = "discardEdits.saveDraft";

    /// <summary>"Cancel" on that sheet.</summary>
    public const string DiscardEditsCancel = "discardEdits.cancel";

    /// <summary>"Delete" on the sheet YouTube shows when the camera is closed while a project still holds a clip
    /// (seen 2026-09-22 after "Discard edits" had returned to the camera). Deletes the unsaved project.</summary>
    public const string CameraCloseDelete = "cameraClose.delete";

    /// <summary>"Save and exit" on that sheet. Never tapped by the automation.</summary>
    public const string CameraCloseSaveAndExit = "cameraClose.saveAndExit";

    /// <summary>"Cancel" on that sheet.</summary>
    public const string CameraCloseCancel = "cameraClose.cancel";

    public const string TrimDoneButton = "trim.doneButton";
    public const string TrimBackButton = "trim.backButton";
    public const string TrimPlayhead = "trim.playhead";
    public const string TrimPreviewTapTarget = "trim.previewTapTarget";

    /// <summary>The "Play" overlay that is only visible while the trim preview is paused.</summary>
    public const string TrimPlayButton = "trim.playButton";

    public const string EditorAddSoundButton = "editor.addSoundButton";
    public const string EditorNextButton = "editor.nextButton";
    public const string EditorVolumeButton = "editor.volumeButton";
    public const string EditorSoundButtonTitle = "editor.soundButtonTitle";
    public const string EditorSoundNotAdded = "editor.soundNotAdded";
    public const string EditorSoundAdded = "editor.soundAdded";
    public const string EditorPreviewContainer = "editor.previewContainer";

    public const string SoundHeaderTitle = "sound.headerTitle";
    public const string SoundSearchField = "sound.searchField";
    public const string SoundSearchInput = "sound.searchInput";
    public const string SoundExitButton = "sound.exitButton";
    public const string SoundResultsList = "sound.resultsList";
    public const string SoundAddThisMusic = "sound.addThisMusic";

    public const string VolumeTitle = "volume.title";
    public const string VolumeDoneButton = "volume.doneButton";
    public const string VolumeOriginalTrackName = "volume.originalTrackName";
    public const string VolumeOriginalTrackGain = "volume.originalTrackGain";
    public const string VolumeOriginalSlider = "volume.originalSlider";
    public const string VolumeMusicTrackName = "volume.musicTrackName";
    public const string VolumeMusicTrackGain = "volume.musicTrackGain";
    public const string VolumeMusicSlider = "volume.musicSlider";

    public const string DetailsCaptionField = "details.captionField";
    public const string DetailsShowMore = "details.showMore";
    public const string DetailsUploadButton = "details.uploadButton";
    public const string DetailsSaveDraftButton = "details.saveDraftButton"; // FR-13: tapped only by SaveDraftAsync from the confirmed review screen

    /// <summary>The first NAF row under <c>scroll_container</c> (survey S10/S20). Opens the "Set visibility"
    /// picker (FR-14, docs/plan/09 §5.3).</summary>
    public const string DetailsVisibilityRow = "details.visibilityRow";

    public const string DetailsAddDescriptionRow = "details.addDescriptionRow";
    public const string DetailsAddDescriptionRowFilled = "details.addDescriptionRowFilled";

    public const string DescriptionEditText = "description.editText";
    public const string DescriptionBack = "description.back";

    /// <summary>"Back" on the "Set visibility" picker (FR-14); returns to the upload details screen.</summary>
    public const string VisibilityBack = "visibility.back";

    /// <summary>The picker's row container (resourceId <c>elements_view_container</c>), from which
    /// <see cref="VisibilityPublicRow" />/<see cref="VisibilityUnlistedRow" />/<see cref="VisibilityPrivateRow" />/
    /// <see cref="VisibilityScheduleRow" /> are resolved as NAF rows.</summary>
    public const string VisibilityContainer = "visibility.container";

    /// <summary>The "Public" option row (nafRowIndex 1 within <see cref="VisibilityContainer" />; index 0 is the
    /// non-selectable "Publish now" header).</summary>
    public const string VisibilityPublicRow = "visibility.publicRow";

    /// <summary>The "Unlisted" option row (nafRowIndex 2).</summary>
    public const string VisibilityUnlistedRow = "visibility.unlistedRow";

    /// <summary>The "Private" option row (nafRowIndex 3) — FR-14's target: the only option the automation
    /// ever selects.</summary>
    public const string VisibilityPrivateRow = "visibility.privateRow";

    /// <summary>The "Schedule" expander (nafRowIndex 4). Never tapped.</summary>
    public const string VisibilityScheduleRow = "visibility.scheduleRow";

    /// <summary>The schedule date field of the expanded visibility picker; its content-desc is the current value (S35).</summary>
    public const string ScheduleDateField = "schedule.dateField";

    public const string ScheduleDatePicker = "schedule.datePicker";
    public const string ScheduleDateNextMonth = "schedule.dateNextMonth";
    public const string ScheduleDatePreviousMonth = "schedule.datePreviousMonth";

    /// <summary>OK of the stock date and time dialogs.</summary>
    public const string ScheduleDialogOk = "schedule.dialogOk";

    /// <summary>CANCEL of the stock date and time dialogs.</summary>
    public const string ScheduleDialogCancel = "schedule.dialogCancel";

    public const string ScheduleTimePicker = "schedule.timePicker";
    public const string ScheduleTimeSwitchToText = "schedule.timeSwitchToText";
    public const string ScheduleTimeInputHour = "schedule.timeInputHour";
    public const string ScheduleTimeInputMinute = "schedule.timeInputMinute";
    public const string ScheduleTimeAmPmSpinner = "schedule.timeAmPmSpinner";
    public const string ScheduleTimeAmPmOption = "schedule.timeAmPmOption";

    /// <summary>Screen names, mirroring the keys in <c>screens</c>.</summary>
    public static class Screens
    {
        public const string Home = "Home";
        public const string ShortsCamera = "ShortsCamera";
        public const string GalleryPicker = "GalleryPicker";
        public const string GalleryPickerSelected = "GalleryPickerSelected";
        public const string DraftPrompt = "DraftPrompt";
        public const string DiscardEditsPrompt = "DiscardEditsPrompt";
        public const string CameraCloseSheet = "CameraCloseSheet";
        public const string TrimScreen = "TrimScreen";
        public const string ShortsEditor = "ShortsEditor";
        public const string ShortsEditorWithSound = "ShortsEditorWithSound";
        public const string SoundPicker = "SoundPicker";
        public const string SoundSearch = "SoundSearch";
        public const string SoundSearchResults = "SoundSearchResults";
        public const string VolumeSheet = "VolumeSheet";
        public const string UploadDetails = "UploadDetails";
        public const string UploadDetailsExpanded = "UploadDetailsExpanded";
        public const string DescriptionEditor = "DescriptionEditor";
        public const string VisibilityPicker = "VisibilityPicker";
        public const string UploadDetailsReadyForReview = "UploadDetailsReadyForReview";

        /// <summary>The visibility picker with "Schedule" expanded: the date field's content-desc is the current value (docs/plan/12 S35).</summary>
        public const string VisibilityPickerSchedule = "VisibilityPickerSchedule";

        /// <summary>The stock Android date-picker dialog opened from the schedule date field (S36).</summary>
        public const string ScheduleDatePicker = "ScheduleDatePicker";

        /// <summary>The stock time-picker dialog in clock mode (S37).</summary>
        public const string ScheduleTimePickerClock = "ScheduleTimePickerClock";

        /// <summary>The stock time-picker dialog in text-input mode (S38).</summary>
        public const string ScheduleTimePickerText = "ScheduleTimePickerText";

        /// <summary>The a.m./p.m. dropdown of the text-input time picker (S38).</summary>
        public const string ScheduleAmPmDropdown = "ScheduleAmPmDropdown";
    }
}
