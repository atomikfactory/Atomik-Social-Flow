using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Instagram.PageObjects;

/// <summary>The share screen's "Audience" picker ("Who can see your reel": Everyone / Close Friends; Pixel 11 Pro,
/// 448.0.0.52.84). FR-14 picks Close Friends, the most restrictive option, and reads its radio back. Only the radio is
/// tapped, never the row's "Add people" link (which opens the Close Friends list editor).</summary>
internal sealed class AudiencePickerScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps the Close Friends row's radio button.</summary>
    public async Task<Result> TapCloseFriendsAsync(CancellationToken cancellationToken)
    {
        var radio = await ResolveCloseFriendsRadioAsync(cancellationToken).ConfigureAwait(false);
        return radio.IsFailure ? radio.ToResult() : await _ui.TapNodeAsync(radio.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>True when the Close Friends radio reads <c>checked</c>.</summary>
    public async Task<Result<bool>> IsCloseFriendsSelectedAsync(CancellationToken cancellationToken)
    {
        var radio = await ResolveCloseFriendsRadioAsync(cancellationToken).ConfigureAwait(false);
        return radio.IsFailure ? Result<bool>.Failure(radio.Error) : radio.Value.Checked;
    }

    /// <summary>Dismisses the one-time "Likes and comments will be visible" dialog with its OK.</summary>
    public Task<Result> ConfirmCloseFriendsNoticeAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.AudienceNuxOkButton, cancellationToken);

    /// <summary>Returns to the share screen.</summary>
    public Task<Result> TapBackAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.AudienceBackButton, cancellationToken);

    private async Task<Result<UiNode>> ResolveCloseFriendsRadioAsync(CancellationToken cancellationToken)
    {
        var row = await _ui.ResolveAsync(InstagramSelectors.AudienceCloseFriendsToggle, cancellationToken).ConfigureAwait(false);
        if (row.IsFailure)
        {
            return Result<UiNode>.Failure(row.Error);
        }

        var radio = row.Value.Node.DescendantsAndSelf().FirstOrDefault(n => n.ShortResourceId == "igds_textcell_radio");
        return radio is null
            ? new Error(AutomationErrorCodes.SelectorNotFound, "The Close Friends row has no radio button.")
            : radio;
    }
}
