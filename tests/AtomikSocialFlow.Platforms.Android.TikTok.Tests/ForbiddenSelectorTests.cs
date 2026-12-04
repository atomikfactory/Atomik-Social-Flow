using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

/// <summary>
/// AC-K equivalent of AC-Y8: <see cref="UiDriver.TapAsync" /> refuses every control that could
/// publish, before any ADB call — TikTok's own "Post" button (25 px from "Drafts", the risk called
/// out in docs/plan/09-tiktok-instagram.md §8), the one-tap "Your Story" publish shortcut, the
/// editor's own "Share" rail icon, and the (never-observed-in-the-tree, T10) "Send to friends" popup
/// item.
/// </summary>
public sealed class ForbiddenSelectorTests
{
    private const string Serial = "ABCDEF01234567";

    [Theory]
    [InlineData("post.postButton")]
    [InlineData("editor.yourStory")]
    [InlineData("editor.share")]
    [InlineData("close.sendToFriends")]
    public async Task TapAsync_ForbiddenSelector_ThrowsBeforeAnyAdbCall(string selectorName)
    {
        var adb = new FakeAdbClient();
        var catalog = TikTokSelectorCatalogLoader.Load().Value;
        var driver = new UiDriver(adb, new FakeClock(), catalog, Serial, NullLogger<UiDriver>.Instance);

        await Should.ThrowAsync<ForbiddenActionException>(() => driver.TapAsync(selectorName, CancellationToken.None));

        adb.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public void SelectorCatalog_DraftsAndPostButtons_ResolveToDifferentNodesOnThePostPageFixture()
    {
        // T9: "Post" (tfm) sits ~20 px to the right of "Drafts" (ghd) on the PostPage fixture; the
        // draft selector must never be able to land on Post.
        var catalog = TikTokSelectorCatalogLoader.Load().Value;
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "tiktok", "46.9.3", "PostPage", "hierarchy.xml");
        var hierarchy = FixtureLoader.LoadHierarchy(fixturePath);

        var drafts = Selectors.SelectorResolver.Resolve(catalog.GetSelector(TikTokSelectors.DraftsButton), hierarchy);
        var post = Selectors.SelectorResolver.Resolve(catalog.GetSelector(TikTokSelectors.PostButton), hierarchy);

        drafts.ShouldNotBeNull();
        post.ShouldNotBeNull();
        drafts.Node.Text.ShouldBe("Drafts");
        post.Node.Text.ShouldBe("Post");
        drafts.Node.Bounds.ShouldNotBe(post.Node.Bounds);
        drafts.Node.Bounds.Contains(post.Node.Bounds.Center).ShouldBeFalse();
        post.Node.Bounds.Contains(drafts.Node.Bounds.Center).ShouldBeFalse();
    }
}
