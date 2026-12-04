using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Instagram.Tests;

/// <summary>
/// AC-Y8 equivalent for Instagram: publish safety is a four-layer guarantee (docs/architecture.md
/// §7) — no interface member, no state-machine trigger, the <c>forbidden</c> selector flag plus the
/// <see cref="UiDriver" /> guard, and the reflection test. This file covers the third layer plus the
/// fixture-grounded proof that the draft control and the publish control are genuinely different
/// nodes (docs/plan/09-tiktok-instagram.md §6.1, "risks" table).
/// </summary>
public sealed class ForbiddenSelectorTests
{
    private const string Serial = "ABCDEF01234567";

    private static UiHierarchy ShareScreenFixture() =>
        FixtureLoader.LoadHierarchy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "instagram", "447.0.0.55.81", "ShareScreen", "hierarchy.xml"));

    private static UiDriver BuildDriver(FakeAdbClient adb) =>
        new(adb, new FakeClock(), InstagramSelectorCatalogLoader.Load().Value, Serial, NullLogger<UiDriver>.Instance);

    [Fact]
    public async Task TapAsync_ShareButton_ThrowsForbiddenActionExceptionBeforeAnyAdbCall()
    {
        var adb = new FakeAdbClient();
        adb.EnqueueHierarchy(ShareScreenFixture());
        var driver = BuildDriver(adb);

        await Should.ThrowAsync<ForbiddenActionException>(() => driver.TapAsync(InstagramSelectors.ShareShareButton, CancellationToken.None));

        adb.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task TapAsync_SaveDraftSheetSaveDraftRow_ThrowsForbiddenActionExceptionBeforeAnyAdbCall()
    {
        // I11: the *leave-editor* sheet's own "Save draft" row is a different control from the share
        // screen's share.saveDraftButton, and is forbidden precisely because SaveDraftAsync must never
        // reach it by accident.
        var adb = new FakeAdbClient();
        var driver = BuildDriver(adb);

        await Should.ThrowAsync<ForbiddenActionException>(
            () => driver.TapAsync(InstagramSelectors.SaveDraftSheetSaveDraftRow, CancellationToken.None));

        adb.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public void SelectorCatalog_ShareScreen_SaveDraftAndShareButtonResolveToDifferentNodes()
    {
        var catalog = InstagramSelectorCatalogLoader.Load().Value;
        var fixture = ShareScreenFixture();

        var saveDraft = SelectorResolver.Resolve(catalog.GetSelector(InstagramSelectors.ShareSaveDraftButton), fixture);
        var share = SelectorResolver.Resolve(catalog.GetSelector(InstagramSelectors.ShareShareButton), fixture);

        saveDraft.ShouldNotBeNull();
        share.ShouldNotBeNull();
        saveDraft.Node.ContentDescription.ShouldBe("Save draft");
        share.Node.ContentDescription.ShouldBe("Next");
        saveDraft.Node.Bounds.ShouldNotBe(share.Node.Bounds);

        // The two controls sit side by side on the same row; neither bounds rectangle may contain
        // the other's centre point (the AC-Y8 "zero taps landed on the wrong control" property).
        saveDraft.Node.Bounds.Contains(share.Node.Bounds.Center).ShouldBeFalse();
        share.Node.Bounds.Contains(saveDraft.Node.Bounds.Center).ShouldBeFalse();
    }
}
