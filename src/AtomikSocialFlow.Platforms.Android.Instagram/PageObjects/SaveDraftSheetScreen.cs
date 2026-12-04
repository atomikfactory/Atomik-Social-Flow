using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.Instagram.PageObjects;

/// <summary>The "Save draft?" action sheet (docs/plan/09-tiktok-instagram.md I11), shown when
/// leaving the editor (<c>cancel_button</c>) with unsaved edits. Its "Save draft" row is a
/// *different* control from the share screen's <c>share.saveDraftButton</c> and is <c>forbidden</c>
/// in the catalog — this automation only ever taps "Start over" here, and only when
/// <see cref="AndroidAutomationOptions.DiscardExistingDraftOnEntry" /> is set.</summary>
internal sealed class SaveDraftSheetScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps "Start over", discarding the interrupted session's draft.</summary>
    public Task<Result> TapStartOverAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.SaveDraftSheetStartOverRow, cancellationToken);
}
