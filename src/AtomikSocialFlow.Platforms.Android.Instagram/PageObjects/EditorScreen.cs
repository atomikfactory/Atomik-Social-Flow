using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.Instagram.PageObjects;

/// <summary>The Reels editor (docs/plan/09-tiktok-instagram.md I1), reached directly by the share
/// intent with the transferred clip already loaded. Shows no readable difference once music is
/// added (I5), so this same page object (and the <c>Editor</c> catalog screen) serves both moments.</summary>
internal sealed class EditorScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps "Add audio" to open the audio browser.</summary>
    public Task<Result> TapAddMusicButtonAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.EditorAddMusicButton, cancellationToken);

    /// <summary>Taps "Cancel" to leave the editor. Instagram shows the "Save draft?" action sheet
    /// (I11) when the editor holds unsaved edits, which <see cref="InstagramAndroidAutomation" />'s
    /// dirty-phone recovery (<c>OpenAppAsync</c>) handles; this method only performs the tap.</summary>
    public Task<Result> TapCancelAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.EditorCancelButton, cancellationToken);

    /// <summary>Taps "Edit video" to open the timeline.</summary>
    public Task<Result> TapEditVideoButtonAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.EditorLeftActionButton, cancellationToken);

    /// <summary>Taps "Next" to move on to the share screen.</summary>
    public Task<Result> TapNextAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.EditorRightActionButton, cancellationToken);

    /// <summary>Resolves the video preview container, confirming the transferred clip is loaded
    /// (the share intent already selected it; there is no separate gallery step, X1).</summary>
    public Task<Result<Selectors.SelectorResolution>> ResolvePreviewContainerAsync(CancellationToken cancellationToken) =>
        _ui.ResolveAsync(InstagramSelectors.EditorPreviewContainer, cancellationToken);
}
