using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Platforms.Android.Selectors;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>
/// The "Set visibility" picker (FR-14, survey S20, docs/plan/09-tiktok-instagram.md §5.3). Resolves the
/// Public/Unlisted/Private option rows from the current dump and delegates the actual "which one is
/// selected" question to <see cref="VisibilityPixelReader" /> (a screenshot pixel read-back: the picker
/// exposes no text or checked state anywhere in the tree).
/// </summary>
internal sealed class VisibilityPickerScreen(UiDriver ui)
{
    private static readonly (string Label, string Selector)[] _optionRows =
    [
        ("Public", YouTubeSelectors.VisibilityPublicRow),
        ("Unlisted", YouTubeSelectors.VisibilityUnlistedRow),
        ("Private", YouTubeSelectors.VisibilityPrivateRow),
    ];

    private readonly UiDriver _ui = ui;

    /// <summary>Taps the "Private" row.</summary>
    public Task<Result> SelectPrivateAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.VisibilityPrivateRow, cancellationToken);

    /// <summary>Taps "Back" to return to the upload details screen.</summary>
    public Task<Result> TapBackAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.VisibilityBack, cancellationToken);

    /// <summary>Reads which option is currently selected: resolves the three option rows' bounds from one
    /// fresh dump, then reads each row's radio-centre pixel from a single screenshot capture
    /// (<see cref="VisibilityPixelReader" />). Returns "Public", "Unlisted" or "Private" when exactly one
    /// row's radio reads as filled; null when a row could not be resolved, the screenshot could not be
    /// captured, or the read-back is ambiguous.</summary>
    public async Task<Result<string?>> ReadSelectedOptionAsync(CancellationToken cancellationToken)
    {
        var dump = await _ui.DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return Result<string?>.Failure(dump.Error);
        }

        var rowCentres = new List<(string Label, int CentreY)>();
        foreach (var (label, selectorName) in _optionRows)
        {
            var resolution = SelectorResolver.Resolve(_ui.Catalog.GetSelector(selectorName), dump.Value);
            if (resolution is null)
            {
                return Result<string?>.Success(null);
            }

            rowCentres.Add((label, resolution.Node.Bounds.Center.Y));
        }

        var capture = await _ui.CaptureRawScreenshotAsync(cancellationToken).ConfigureAwait(false);
        if (capture.IsFailure)
        {
            return Result<string?>.Failure(capture.Error);
        }

        return Result<string?>.Success(VisibilityPixelReader.DetermineSelectedOption(capture.Value, rowCentres));
    }
}
