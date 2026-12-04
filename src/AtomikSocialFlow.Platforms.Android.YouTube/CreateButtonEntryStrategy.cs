using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>The v1 (and only) entry strategy: tap Home's "Create" button, then, when YouTube opened the Shorts camera, the
/// camera screen's gallery-import button (survey steps 1-3). YouTube 21.47.483 skips the camera and opens the "Create from
/// gallery" sheet straight from Create (docs/plan/12 S30), which needs no further tap.</summary>
public sealed class CreateButtonEntryStrategy : IYouTubeEntryStrategy
{
    private static readonly TimeSpan _screenTimeout = TimeSpan.FromSeconds(15);
    private readonly AndroidAutomationOptions _options;

    /// <summary>Creates the strategy with default options (never discards an existing draft).</summary>
    public CreateButtonEntryStrategy()
        : this(new AndroidAutomationOptions())
    {
    }

    /// <summary>Creates the strategy; <see cref="AndroidAutomationOptions.DiscardExistingDraftOnEntry" /> controls the draft prompt.</summary>
    public CreateButtonEntryStrategy(AndroidAutomationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <inheritdoc />
    public async Task<Result> OpenCreatorAsync(UiDriver ui, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ui);

        var tapCreate = await new HomeScreen(ui).TapCreateAsync(cancellationToken).ConfigureAwait(false);
        if (tapCreate.IsFailure)
        {
            return tapCreate;
        }

        // An interrupted earlier creation makes YouTube ask "Continue your draft video?" instead of opening the camera, and
        // 21.47 opens the gallery sheet directly instead of the camera.
        var reached = await ui.WaitForAnyScreenAsync(
            [YouTubeSelectors.Screens.ShortsCamera, YouTubeSelectors.Screens.GalleryPicker, YouTubeSelectors.Screens.DraftPrompt],
            _screenTimeout,
            cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure)
        {
            return reached.ToResult();
        }

        if (string.Equals(reached.Value.Name, YouTubeSelectors.Screens.DraftPrompt, StringComparison.Ordinal))
        {
            if (!_options.DiscardExistingDraftOnEntry)
            {
                return new Error(
                    AutomationErrorCodes.DraftPromptShown,
                    "YouTube is asking whether to continue an existing draft. On the phone choose 'Start over' to discard it "
                    + "(or 'Continue' and finish that draft), then run Prepare Short again. Enable 'discard existing drafts' in "
                    + "settings to let the automation choose 'Start over' automatically.");
            }

            var startOver = await ui.TapAsync(YouTubeSelectors.DraftStartOver, cancellationToken).ConfigureAwait(false);
            if (startOver.IsFailure)
            {
                return startOver;
            }

            reached = await ui.WaitForAnyScreenAsync(
                [YouTubeSelectors.Screens.ShortsCamera, YouTubeSelectors.Screens.GalleryPicker], _screenTimeout, cancellationToken).ConfigureAwait(false);
            if (reached.IsFailure)
            {
                return reached.ToResult();
            }
        }

        if (string.Equals(reached.Value.Name, YouTubeSelectors.Screens.GalleryPicker, StringComparison.Ordinal))
        {
            return Result.Success();
        }

        var tapGallery = await new ShortsCameraScreen(ui).TapGalleryButtonAsync(cancellationToken).ConfigureAwait(false);
        if (tapGallery.IsFailure)
        {
            return tapGallery;
        }

        var waitGallery = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.GalleryPicker, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return waitGallery.ToResult();
    }
}
