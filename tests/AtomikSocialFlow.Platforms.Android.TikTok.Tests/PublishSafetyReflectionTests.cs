using System.Reflection;
using System.Text.RegularExpressions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

/// <summary>
/// R9/AC-K equivalent of AC-Y8/AC-W2 publish-safety: no public type or member declared in this
/// assembly may look like a publish action. Same rule and regex as
/// <c>AtomikSocialFlow.Platforms.Android.YouTube.Tests.PublishSafetyReflectionTests</c>
/// (docs/plan/03-domain-and-interfaces.md, AC-Q): <c>/publish|post|submit|upload(?!Details|Activity|Intent)/i</c>.
/// TikTok's own vocabulary is "Post" throughout (the post page, the Post button, FR-13's Drafts
/// control sitting beside it), so several names below legitimately match and are allow-listed with a
/// documented reason, exactly like YouTube's <c>DetailsUploadButton</c>.
/// </summary>
public sealed class PublishSafetyReflectionTests
{
    private static readonly Regex _forbiddenPattern = new(
        @"publish|post|submit|upload(?!Details|Activity|Intent)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Names explicitly allowed despite matching the pattern, with the reason each is safe.
    /// None of these are actions — they are data describing TikTok's own UI (a catalog key, a screen
    /// name), resolved read-only or used only to recognise a screen; the actual Post control stays
    /// <c>forbidden</c> in the catalog and <see cref="UiDriver" /> refuses to tap it regardless of what
    /// any caller's own member is named.</summary>
    private static readonly HashSet<string> _allowList = new(StringComparer.Ordinal)
    {
        // TikTokSelectors.PostButton: the const's *value* is the catalog key for TikTok's own "Post"
        // control, kept forbidden=true; the constant only ever flows into read-only resolution
        // (ScreenDetector recognition, NavigateToReviewAsync's visibility check).
        nameof(TikTokSelectors.PostButton),

        // TikTokSelectors.Screens.PostPage / PostPageTyped: TikTok's own screen names (the post page,
        // survey T9), used only for screen detection; neither name is a method that does anything.
        nameof(TikTokSelectors.Screens.PostPage),
        nameof(TikTokSelectors.Screens.PostPageTyped),

        // TikTokSelectors.CameraGalleryUploadArea: the catalog key for the camera screen's
        // "import from gallery" tap target (resourceId upload_hot_area, T2) — picking a video from
        // the gallery, not publishing anything; recognised for recovery only (entry is the share
        // intent, X1) and never tapped by this project.
        nameof(TikTokSelectors.CameraGalleryUploadArea),
    };

    public static IEnumerable<object[]> ScannedAssemblies()
    {
        yield return [typeof(Selectors.SelectorCatalog).Assembly];
        yield return [typeof(TikTokAndroidAutomation).Assembly];
    }

    [Theory]
    [MemberData(nameof(ScannedAssemblies))]
    public void PublicSurface_NeverNamesAPublishAction(Assembly assembly)
    {
        var offenders = new List<string>();

        foreach (var type in assembly.GetExportedTypes())
        {
            CheckName(type.FullName ?? type.Name, type.Name, offenders);

            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

            foreach (var member in type.GetMembers(flags))
            {
                // Compiler-generated names (e.g. record's "<Clone>$", property backing accessors) are
                // not part of the authored public surface a caller would read or invoke by name.
                if (member.Name.Contains('<', StringComparison.Ordinal) || member.Name.Contains('>', StringComparison.Ordinal))
                {
                    continue;
                }

                CheckName($"{type.FullName}.{member.Name}", member.Name, offenders);
            }
        }

        offenders.ShouldBeEmpty(
            $"the following public names in {assembly.GetName().Name} look like a publish action and are not allow-listed: "
                + string.Join(", ", offenders));
    }

    private static void CheckName(string fullyQualifiedName, string bareName, List<string> offenders)
    {
        if (_allowList.Contains(bareName))
        {
            return;
        }

        if (_forbiddenPattern.IsMatch(bareName))
        {
            offenders.Add(fullyQualifiedName);
        }
    }

    /// <summary>Selector names allow-listed despite one of their strategy fields matching
    /// <see cref="_selectorContentPattern" />: their text/content-desc textually contains "post" only
    /// because it is TikTok's own UI copy ("...can view this post", "Who can view this post"), not
    /// because the control publishes anything.</summary>
    private static readonly HashSet<string> _selectorAllowList = new(StringComparer.Ordinal)
    {
        TikTokSelectors.VisibilityRow,
        TikTokSelectors.WhoCanViewTitle,

        // camera.galleryUploadArea's resourceId is "upload_hot_area" (T2) -- the camera's own
        // "import from gallery" button, not a publish action; never tapped by this project (entry is
        // the share intent, X1), recognised only for recovery/diagnostics.
        TikTokSelectors.CameraGalleryUploadArea,
    };

    /// <summary>Unlike <see cref="_forbiddenPattern" /> (which allow-lists "upload" followed by
    /// YouTube's/TikTok's own screen/activity/intent vocabulary), a selector's strategy fields
    /// describe real UI text/ids verbatim, so "post" alone is enough to require the selector be
    /// forbidden.</summary>
    private static readonly Regex _selectorContentPattern = new(
        @"upload|publish|post|submit", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R9/AC-K: every selector in <c>tiktok.selectors.json</c> whose resource id, text, text regex,
    /// content description or content-desc regex looks like it targets an upload/publish/post/submit
    /// control must be marked <c>forbidden</c> in the catalog — e.g. <c>post.postButton</c> (text
    /// exact "Post") is forbidden precisely because it matches this pattern; that is the point of this
    /// test.
    /// </summary>
    [Fact]
    public void SelectorCatalog_EverySelectorLookingLikeAPublishControl_IsMarkedForbidden()
    {
        var catalog = TikTokSelectorCatalogLoader.Load().Value;
        var offenders = new List<string>();

        foreach (var (name, selector) in catalog.Selectors)
        {
            if (selector.Forbidden || _selectorAllowList.Contains(name))
            {
                continue;
            }

            foreach (var strategy in selector.Strategies)
            {
                string?[] fields =
                [
                    strategy.ResourceId, strategy.ContentDesc, strategy.ContentDescRegex, strategy.Text, strategy.TextRegex,
                ];

                if (fields.Any(field => field is not null && _selectorContentPattern.IsMatch(field)))
                {
                    offenders.Add(name);
                    break;
                }
            }
        }

        offenders.ShouldBeEmpty(
            "the following selectors in tiktok.selectors.json look like an upload/publish/post/submit control "
                + $"and must be marked forbidden: {string.Join(", ", offenders)}");
    }
}
