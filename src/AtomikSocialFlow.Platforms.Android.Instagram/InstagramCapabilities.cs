using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.Instagram;

/// <summary>Instagram Reels' capabilities and video constraints (docs/plan/09-tiktok-instagram.md
/// §2, §4). Drafts are supported (FR-13): <c>share.saveDraftButton</c> is tapped only by
/// <see cref="InstagramAndroidAutomation.SaveDraftAsync" />, after the review screen has been
/// confirmed; <c>share.shareButton</c> stays <c>forbidden</c>. <see cref="PlatformCapabilities.RestrictsVisibility" />
/// is <c>true</c> (FR-14, "keep it private if in doubt"): the share screen's "Audience" row, below the fold, is set to
/// Close Friends, the most restrictive audience a reel offers, and read back (Pixel 11 Pro, 448.0.0.52.84).</summary>
public static class InstagramCapabilities
{
    /// <summary>The full <see cref="PlatformCapabilities" /> for <see cref="Platform.Instagram" />.</summary>
    public static PlatformCapabilities Value { get; } = new(
        Platform: Platform.Instagram,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: false,
        SupportsDrafts: true,
        SupportsManualReview: true,
        TitleMaxLength: 2200,
        DescriptionMaxLength: 0,
        VideoConstraints: new VideoConstraints(
            AllowedContainers: ["mp4", "mov"],
            MaxDuration: TimeSpan.FromSeconds(90),
            MaxFileSizeBytes: 4_000_000_000,
            MinShortSide: 720,
            PreferredAspectRatio: AspectRatio.FromDimensions(9, 16),
            RequireVertical: true),
        RestrictsVisibility: true);
}
