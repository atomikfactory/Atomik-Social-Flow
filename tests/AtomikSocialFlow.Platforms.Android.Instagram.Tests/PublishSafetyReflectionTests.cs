using System.Reflection;
using System.Text.RegularExpressions;

namespace AtomikSocialFlow.Platforms.Android.Instagram.Tests;

/// <summary>
/// R9/AC-Y8/AC-W2 publish-safety, extended to Instagram (AC-Q): no public type or member declared in
/// this assembly may look like a publish action. Mirrors the rule from
/// docs/plan/03-domain-and-interfaces.md: <c>/publish|post|submit|upload(?!Details|Activity|Intent)/i</c>.
/// </summary>
public sealed class PublishSafetyReflectionTests
{
    private static readonly Regex _forbiddenPattern = new(
        @"publish|post|submit|upload(?!Details|Activity|Intent)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Names explicitly allowed despite matching the pattern, with the reason each is safe.
    /// A selector name string (the JSON key, e.g. "share.shareButton") is data describing Instagram's
    /// own UI, not an executable member — resolving/reading it is not the same as invoking a publish
    /// action, and <see cref="UiDriver.TapAsync" /> refuses to tap it (it is marked <c>forbidden</c>
    /// in the catalog) regardless of what any caller's own member is named.</summary>
    private static readonly HashSet<string> _allowList = new(StringComparer.Ordinal)
    {
        // InstagramSelectors.ShareShareButton: the const's *value* is the catalog key for Instagram's
        // own "Next"/share control on the "New reel" screen, kept forbidden=true; the constant only
        // ever flows into read-only resolution (ScreenDetector recognition, NavigateToReviewAsync's
        // visibility check).
        nameof(InstagramSelectors.ShareShareButton),
    };

    public static IEnumerable<object[]> ScannedAssemblies()
    {
        yield return [typeof(Selectors.SelectorCatalog).Assembly];
        yield return [typeof(InstagramAndroidAutomation).Assembly];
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
    /// <see cref="_selectorContentPattern" />, with the reason each is safe. Empty for Instagram: none
    /// of its selectors' real ids/text/descriptions happen to contain this vocabulary the way
    /// YouTube's own "shorts_post_bottom_button" (an unrelated "post" as in "post-capture") does.</summary>
    private static readonly HashSet<string> _selectorAllowList = new(StringComparer.Ordinal);

    private static readonly Regex _selectorContentPattern = new(
        @"upload|publish|post|submit", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R9/AC-Y8: every selector in <c>instagram.selectors.json</c> whose resource id, text, text
    /// regex, content description or content-desc regex looks like it targets an upload/publish/
    /// post/submit control must be marked <c>forbidden</c> — e.g. <c>share.shareButton</c> would be
    /// caught here if its own vocabulary matched (it is forbidden regardless, by the explicit design
    /// in docs/plan/09-tiktok-instagram.md §6.1); this test also guards Instagram's own leave-editor
    /// "Save draft" row (<c>saveDraftSheet.saveDraftRow</c>), a *different* control from the
    /// allowed <c>share.saveDraftButton</c>.
    /// </summary>
    [Fact]
    public void SelectorCatalog_EverySelectorLookingLikeAPublishControl_IsMarkedForbidden()
    {
        var catalog = InstagramSelectorCatalogLoader.Load().Value;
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
            "the following selectors in instagram.selectors.json look like an upload/publish/post/submit control "
                + $"and must be marked forbidden: {string.Join(", ", offenders)}");
    }
}
