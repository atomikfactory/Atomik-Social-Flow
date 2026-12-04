namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>Selector names used by the TikTok page objects, mirroring the keys in
/// <c>Selectors/tiktok.selectors.json</c>. Centralized here so a rename only touches one file (and
/// the publish-safety reflection test can allow-list the identifiers that must legitimately contain
/// "post" as TikTok's own UI vocabulary). Selectors that are only ever resolved read-only, or never
/// resolved by production code at all (the <c>forbidden</c> controls this project never taps), are
/// referenced by their raw string in tests instead of a constant here, so the reflection test's
/// allow-list stays as small as possible (docs/plan/09-tiktok-instagram.md §6.2).</summary>
public static class TikTokSelectors
{
    public const string HomeTabHome = "home.tabHome";
    public const string HomeTabCreate = "home.tabCreate";

    public const string CameraRecordRoot = "camera.recordRoot";
    public const string CameraGalleryUploadArea = "camera.galleryUploadArea";

    public const string GalleryTitle = "gallery.title";
    public const string GalleryBottomViewRoot = "gallery.bottomViewRoot";

    public const string EditorSoundButton = "editor.soundButton";
    public const string EditorNextButton = "editor.nextButton";

    /// <summary>The bottom-sheet marker content description ("Bottom sheet") TikTok reuses across
    /// the sound sheet and the "Who can view this post" sheet (T4, T12).</summary>
    public const string SheetBottomSheetContainer = "sheet.bottomSheetContainer";

    public const string SoundTabHot = "sound.tabHot";
    public const string SoundTabForYou = "sound.tabForYou";
    public const string SoundTabFavorites = "sound.tabFavorites";
    public const string SoundTabRecent = "sound.tabRecent";
    public const string SoundRow = "sound.row";
    public const string SoundVolumeButton = "sound.volumeButton";

    /// <summary>The sound sheet's own Search icon (T5), opening <see cref="Screens.SoundSearch" />.
    /// Tapped only by the OCR search fallback (docs/tiktok-automation.md) once the sheet's own tabs
    /// found no confident match — never TikTok's Search *results*, which stay unreadable to the
    /// accessibility tree; only their bounded rows are read, via a screenshot OCR pass.</summary>
    public const string SoundSearchButton = "sound.searchButton";

    /// <summary>The search query field on <see cref="Screens.SoundSearch" /> — resolved id-free
    /// (<c>className=android.widget.EditText</c>, M2: the resource id changed <c>ht8</c> -&gt;
    /// <c>hvc</c> between TikTok 46.9.3 and 47.1.3, and the screen has exactly one EditText). Typed
    /// into by the OCR search fallback; resolves regardless of its current text (unlike
    /// <c>soundSearch.editTextEmpty</c>/<c>editTextTyped</c>, which the screen detector uses).</summary>
    public const string SoundSearchEditText = "soundSearch.editText";

    public const string VolumeContainer = "volume.container";
    public const string VolumeOriginalSlider = "volume.originalSlider";
    public const string VolumeMusicSlider = "volume.musicSlider";
    public const string VolumeDoneButton = "volume.doneButton";

    public const string CaptionField = "post.captionField";

    /// <summary>Resolves to whichever row currently reads "&lt;audience&gt; can view this post"
    /// (T9, T12); tapping it opens <see cref="Screens.WhoCanViewSheet" />.</summary>
    public const string VisibilityRow = "post.visibilityRow";

    /// <summary>FR-13: tapped only by <see cref="TikTokAndroidAutomation.SaveDraftAsync" />, from the
    /// confirmed review screen. Not forbidden — it is the platform's own Save-as-draft control.</summary>
    public const string DraftsButton = "post.draftsButton";

    /// <summary>TikTok's own "Post" control. <c>forbidden</c> in the catalog; this constant's value is
    /// the catalog key, resolved read-only by <see cref="TikTokAndroidAutomation.NavigateToReviewAsync" />
    /// to confirm it is visible, and never tapped.</summary>
    public const string PostButton = "post.postButton";

    public const string WhoCanViewTitle = "whoCanView.title";
    public const string WhoCanViewOnlyYou = "whoCanView.onlyYou";

    /// <summary>Screen names, mirroring the keys in <c>screens</c>.</summary>
    public static class Screens
    {
        public const string Home = "Home";
        public const string Camera = "Camera";
        public const string GalleryPicker = "GalleryPicker";
        public const string Editor = "Editor";
        public const string EditorWithSound = "EditorWithSound";
        public const string SoundSheet = "SoundSheet";
        public const string SoundSearch = "SoundSearch";
        public const string SoundSearchResults = "SoundSearchResults";
        public const string VolumeSheet = "VolumeSheet";
        public const string PostPage = "PostPage";
        public const string PostPageTyped = "PostPageTyped";
        public const string WhoCanViewSheet = "WhoCanViewSheet";
    }
}
