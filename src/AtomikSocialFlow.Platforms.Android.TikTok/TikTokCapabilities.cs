using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>TikTok's capabilities and video constraints (docs/plan/09-tiktok-instagram.md §3, §4).
/// TikTok has a single "description" field for the post's caption, exposed here as the platform's
/// <see cref="PlatformCapabilities.SupportsTitle" /> (matching how the app copy calls it a caption);
/// <see cref="PlatformCapabilities.SupportsDescription" /> stays false rather than inventing a second
/// field TikTok does not have. <see cref="PlatformCapabilities.SupportsDrafts" /> is true (FR-13):
/// <c>post.draftsButton</c> is tapped only by <see cref="TikTokAndroidAutomation.SaveDraftAsync" />,
/// after the review screen has been confirmed. <see cref="PlatformCapabilities.RestrictsVisibility" />
/// is false (2026-09-28 user decision, reversing FR-14 for TikTok only — YouTube's Private and
/// Instagram's Close Friends are unaffected): the automation no longer opens "Who can view this post"
/// or taps "Only you", so the engine no longer requires a verified private visibility before TikTok
/// reaches <c>ReadyForReview</c>; the post stays at whatever audience TikTok already defaults to.</summary>
public static class TikTokCapabilities
{
    /// <summary>The full <see cref="PlatformCapabilities" /> for <see cref="Platform.TikTok" />.</summary>
    public static PlatformCapabilities Value { get; } = new(
        Platform: Platform.TikTok,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: false,
        SupportsDrafts: true,
        SupportsManualReview: true,
        TitleMaxLength: 4000,
        DescriptionMaxLength: 0,
        VideoConstraints: new VideoConstraints(
            AllowedContainers: ["mp4", "mov", "webm"],
            MaxDuration: TimeSpan.FromSeconds(600),
            MaxFileSizeBytes: 4_000_000_000,
            MinShortSide: 720,
            PreferredAspectRatio: AspectRatio.FromDimensions(9, 16),
            RequireVertical: true),
        RestrictsVisibility: false);
}
