using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>YouTube Shorts' capabilities and video constraints (docs/plan/07-youtube-ui-survey.md,
/// docs/plan/04-acceptance-criteria.md). Drafts are supported since FR-13 (user decision 2026-09-22):
/// <c>details.saveDraftButton</c> is tapped only by <see cref="YouTubeAndroidAutomation.SaveDraftAsync" />,
/// after the review screen has been confirmed; the Upload button stays <c>forbidden</c>.
/// <c>RestrictsVisibility</c> (FR-14, Private) is switched on together with the visibility step.</summary>
public static class YouTubeCapabilities
{
    /// <summary>The full <see cref="PlatformCapabilities" /> for <see cref="Platform.YouTube" />.</summary>
    public static PlatformCapabilities Value { get; } = new(
        Platform: Platform.YouTube,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: true,
        SupportsDrafts: true,
        SupportsManualReview: true,
        RestrictsVisibility: true,
        SupportsScheduledRelease: true,
        TitleMaxLength: 100,
        DescriptionMaxLength: 5000,
        VideoConstraints: new VideoConstraints(
            AllowedContainers: ["mp4", "mov", "webm", "3gp"],
            MaxDuration: TimeSpan.FromSeconds(180),
            MaxFileSizeBytes: 2_000_000_000,
            MinShortSide: 720,
            PreferredAspectRatio: AspectRatio.FromDimensions(9, 16),
            RequireVertical: true));
}
