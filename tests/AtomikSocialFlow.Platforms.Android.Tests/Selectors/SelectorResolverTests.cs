using AtomikSocialFlow.Platforms.Android.Selectors;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Platforms.Android.Tests.Selectors;

public sealed class SelectorResolverTests
{
    private static string FixturePath(string screen, string file) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "youtube", "21.37.42", screen, file);

    [Fact]
    public void Resolve_ResourceIdStrategy_FindsNodeByFullOrShortId()
    {
        var hierarchy = FixtureLoader.LoadHierarchy(FixturePath("Home", "hierarchy.xml"));
        var selector = new SelectorDefinition("home.logo", Forbidden: false, [new SelectorStrategy(ResourceId: "youtube_logo")]);

        var result = SelectorResolver.Resolve(selector, hierarchy);

        result.ShouldNotBeNull();
        result.Node.ShortResourceId.ShouldBe("youtube_logo");
    }

    [Fact]
    public void Resolve_ContentDescStrategy_FindsExactMatch()
    {
        var hierarchy = FixtureLoader.LoadHierarchy(FixturePath("Home", "hierarchy.xml"));
        var selector = new SelectorDefinition("home.createButton", Forbidden: false, [new SelectorStrategy(ContentDesc: "Create")]);

        var result = SelectorResolver.Resolve(selector, hierarchy);

        result.ShouldNotBeNull();
        result.Node.ContentDescription.ShouldBe("Create");
    }

    [Fact]
    public void Resolve_FirstStrategyMisses_FallsBackToSecondStrategy()
    {
        var hierarchy = FixtureLoader.LoadHierarchy(FixturePath("Home", "hierarchy.xml"));
        var selector = new SelectorDefinition(
            "home.createButton",
            Forbidden: false,
            [new SelectorStrategy(ContentDesc: "Nonexistent"), new SelectorStrategy(ContentDesc: "Create")]);

        var result = SelectorResolver.Resolve(selector, hierarchy);

        result.ShouldNotBeNull();
        result.MatchedStrategy.ContentDesc.ShouldBe("Create");
    }

    [Fact]
    public void Resolve_NoStrategyMatches_ReturnsNull()
    {
        var hierarchy = FixtureLoader.LoadHierarchy(FixturePath("Home", "hierarchy.xml"));
        var selector = new SelectorDefinition("missing", Forbidden: false, [new SelectorStrategy(ContentDesc: "Nope")]);

        var result = SelectorResolver.Resolve(selector, hierarchy);

        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_ResourceIdWithIndex_FindsSecondMatchingNode()
    {
        var hierarchy = FixtureLoader.LoadHierarchy(FixturePath("VolumeSheet", "hierarchy.xml"));
        var selector = new SelectorDefinition("volume.musicTrackGain", Forbidden: false, [new SelectorStrategy(ResourceId: "track_gain", Index: 1)]);

        var result = SelectorResolver.Resolve(selector, hierarchy);

        result.ShouldNotBeNull();
        result.Node.Text.ShouldBe("100%");
        result.Node.Bounds.Top.ShouldBe(2042);
    }

    [Fact]
    public void Resolve_ResourceIdWithTextClause_RequiresBothToMatch()
    {
        var hierarchy = FixtureLoader.LoadHierarchy(FixturePath("ShortsEditorWithSound", "hierarchy.xml"));
        var wrongText = new SelectorDefinition(
            "editor.soundNotAdded", Forbidden: false, [new SelectorStrategy(ResourceId: "sound_button_title", Text: "Add sound")]);
        var rightText = new SelectorDefinition(
            "editor.soundAdded", Forbidden: false, [new SelectorStrategy(ResourceId: "sound_button_title", TextRegex: "^(?!Add sound$).+$")]);

        SelectorResolver.Resolve(wrongText, hierarchy).ShouldBeNull();
        SelectorResolver.Resolve(rightText, hierarchy)!.Node.Text.ShouldBe("Atomik Circus (2004) Trailer");
    }

    [Fact]
    public void Resolve_NafRowIndex_FindsThirdNotAccessibilityFriendlyRowUnderContainer()
    {
        var hierarchy = FixtureLoader.LoadHierarchy(FixturePath("UploadDetailsExpanded", "hierarchy.xml"));
        var selector = new SelectorDefinition(
            "details.addDescriptionRow",
            Forbidden: false,
            [new SelectorStrategy(NafRowIndex: 2, ContainerResourceId: "scroll_container")]);

        var result = SelectorResolver.Resolve(selector, hierarchy);

        result.ShouldNotBeNull();
        result.Node.Bounds.Top.ShouldBe(1377);
        result.Node.Bounds.Bottom.ShouldBe(1524);
    }

    [Fact]
    public void Resolve_NafRowIndexWithMinHeight_OnlyMatchesAfterRowGrows()
    {
        var expanded = FixtureLoader.LoadHierarchy(FixturePath("UploadDetailsExpanded", "hierarchy.xml"));
        var readyForReview = FixtureLoader.LoadHierarchy(FixturePath("UploadDetailsReadyForReview", "hierarchy.xml"));
        var selector = new SelectorDefinition(
            "details.addDescriptionRowFilled",
            Forbidden: false,
            [new SelectorStrategy(NafRowIndex: 2, ContainerResourceId: "scroll_container", MinHeight: 160)]);

        SelectorResolver.Resolve(selector, expanded).ShouldBeNull();
        SelectorResolver.Resolve(selector, readyForReview).ShouldNotBeNull();
    }

    [Fact]
    public void Resolve_Within_ScopesSearchToGivenNodeSubtree()
    {
        var hierarchy = FixtureLoader.LoadHierarchy(FixturePath("SoundResultTapped", "hierarchy.xml"));
        var rowSelector = new SelectorDefinition(
            "sound.row", Forbidden: false, [new SelectorStrategy(ContentDescRegex: "^Crowd Noise,.*Play a preview$")]);
        var row = SelectorResolver.Resolve(rowSelector, hierarchy);
        row.ShouldNotBeNull();

        var addSelector = new SelectorDefinition(
            "sound.addThisMusic", Forbidden: false, [new SelectorStrategy(ContentDesc: "Add this music to your video")]);

        // The "Add this music to your video" control exists globally (once per tapped row), but scoping
        // to an unrelated row's subtree must not find it.
        SelectorResolver.Resolve(addSelector, hierarchy, within: row.Node).ShouldBeNull();
        SelectorResolver.Resolve(addSelector, hierarchy).ShouldNotBeNull();
    }
}
