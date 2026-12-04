using System.Reflection;
using System.Text.RegularExpressions;

namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

/// <summary>
/// R9/AC-Y8/AC-W2 publish-safety: no public type or member declared in the Android automation
/// assemblies may look like a publish action. Mirrors the rule from
/// docs/plan/03-domain-and-interfaces.md: <c>/publish|post|submit|upload(?!Details|Activity|Intent)/i</c>
/// — "upload" is allowed only when followed by "Details", "Activity" or "Intent" (matching real
/// YouTube UI/Android vocabulary: the <c>UploadActivity</c>/<c>UploadDetails</c> screens, launching
/// via an intent), everything else is an actionable-sounding name and must not exist.
/// </summary>
public sealed class PublishSafetyReflectionTests
{
    private static readonly Regex _forbiddenPattern = new(
        @"publish|post|submit|upload(?!Details|Activity|Intent)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Names explicitly allowed despite matching the pattern, with the reason each is safe.
    /// A selector name string (the JSON key, e.g. "details.uploadButton") is data describing YouTube's
    /// own UI, not an executable member — resolving/reading it is not the same as invoking a publish
    /// action, and <see cref="UiDriver.TapAsync" /> refuses to tap it (it is marked <c>forbidden</c> in
    /// the catalog) regardless of what any caller's own member is named.</summary>
    private static readonly HashSet<string> _allowList = new(StringComparer.Ordinal)
    {
        // YouTubeSelectors.DetailsUploadButton: the const's *value* is the catalog key for YouTube's own
        // "Upload Short" button, kept forbidden=true; the constant only ever flows into read-only
        // resolution (ScreenDetector recognition, NavigateToReviewAsync's visibility check).
        nameof(YouTubeSelectors.DetailsUploadButton),
    };

    public static IEnumerable<object[]> ScannedAssemblies()
    {
        yield return [typeof(Selectors.SelectorCatalog).Assembly];
        yield return [typeof(YouTubeAndroidAutomation).Assembly];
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
    /// <see cref="_selectorContentPattern" />: YouTube's own resource id for the editor's "Next" button
    /// happens to contain "post" ("shorts_post_bottom_button", nothing to do with publishing) and is
    /// tapped freely as part of the normal Select Video / Configure Audio Mix flow.</summary>
    private static readonly HashSet<string> _selectorAllowList = new(StringComparer.Ordinal)
    {
        YouTubeSelectors.EditorNextButton,
    };

    /// <summary>Unlike <see cref="_forbiddenPattern" /> (which allow-lists "upload" followed by YouTube's
    /// own screen/activity/intent vocabulary), a selector's strategy fields describe real UI text/ids
    /// verbatim, so "upload" alone is enough to require the selector be forbidden.</summary>
    private static readonly Regex _selectorContentPattern = new(
        @"upload|publish|post|submit", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R9/AC-Y8: every selector in <c>youtube.selectors.json</c> whose resource id, text, text regex,
    /// content description or content-desc regex looks like it targets an upload/publish/post/submit
    /// control must be marked <c>forbidden</c> in the catalog — e.g. <c>details.uploadButton</c>
    /// (resourceId <c>upload_bottom_button</c>, textRegex matching "Upload Short"/"Publish"/"Post") is
    /// forbidden precisely because it matches this pattern; that is the point of this test.
    /// </summary>
    [Fact]
    public void SelectorCatalog_EverySelectorLookingLikeAPublishControl_IsMarkedForbidden()
    {
        var catalog = YouTubeSelectorCatalogLoader.Load().Value;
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
            "the following selectors in youtube.selectors.json look like an upload/publish/post/submit control "
                + $"and must be marked forbidden: {string.Join(", ", offenders)}");
    }
}
