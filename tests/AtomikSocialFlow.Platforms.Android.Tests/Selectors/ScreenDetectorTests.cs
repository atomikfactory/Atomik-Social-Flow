using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Selectors;

namespace AtomikSocialFlow.Platforms.Android.Tests.Selectors;

public sealed class ScreenDetectorTests
{
    private static UiHierarchy Hierarchy(params UiNode[] topLevelChildren)
    {
        var root = new UiNode(0, "hierarchy", "", "", "", "", default, false, true, false, false, false, false, false, topLevelChildren);
        return new UiHierarchy(root, 0, rawXml: "<hierarchy/>");
    }

    private static UiNode Node(string resourceId = "", string text = "", string contentDesc = "", IReadOnlyList<UiNode>? children = null) =>
        new(0, "android.view.View", "pkg", resourceId, text, contentDesc, new UiBounds(0, 0, 10, 10), true, true, false, false, false, false, false, children ?? []);

    private static SelectorCatalog BuildCatalog(string json) => SelectorCatalog.Parse(json).Value;

    [Fact]
    public void Detect_RequiredSelectorMissing_ScoresZero()
    {
        var catalog = BuildCatalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": { "a": { "strategies": [{ "resourceId": "a" }] } },
              "screens": { "Screen": { "requiredSelectors": ["a"] } }
            }
            """);
        var hierarchy = Hierarchy(Node(resourceId: "b"));

        var result = ScreenDetector.Detect(catalog, hierarchy, activity: "AnyActivity");

        result.Name.ShouldBe("Unknown");
        result.Confidence.ShouldBe(0);
    }

    [Fact]
    public void Detect_RequiredPresentAndActivityMatches_ScoresFull()
    {
        var catalog = BuildCatalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": { "a": { "strategies": [{ "resourceId": "a" }] } },
              "screens": { "Screen": { "activityRegex": "^Foo$", "requiredSelectors": ["a"] } }
            }
            """);
        var hierarchy = Hierarchy(Node(resourceId: "a"));

        var result = ScreenDetector.Detect(catalog, hierarchy, activity: "Foo");

        result.Name.ShouldBe("Screen");
        result.Confidence.ShouldBe(1.0);
    }

    [Fact]
    public void Detect_ActivityMismatch_LosesActivityWeightButStillScoresRequiredAndAny()
    {
        var catalog = BuildCatalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": { "a": { "strategies": [{ "resourceId": "a" }] } },
              "screens": { "Screen": { "activityRegex": "^Foo$", "requiredSelectors": ["a"] } }
            }
            """);
        var hierarchy = Hierarchy(Node(resourceId: "a"));

        var result = ScreenDetector.Detect(catalog, hierarchy, activity: "Bar");

        result.Name.ShouldBe("Screen");
        result.Confidence.ShouldBe(0.6, 0.001);
    }

    [Fact]
    public void Detect_ForbiddenSelectorPresent_ScoresZero()
    {
        var catalog = BuildCatalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": {
                "a": { "strategies": [{ "resourceId": "a" }] },
                "b": { "strategies": [{ "resourceId": "b" }] }
              },
              "screens": { "Screen": { "requiredSelectors": ["a"], "forbiddenSelectors": ["b"] } }
            }
            """);
        var hierarchy = Hierarchy(Node(resourceId: "a"), Node(resourceId: "b"));

        var result = ScreenDetector.Detect(catalog, hierarchy, activity: "Any");

        result.Name.ShouldBe("Unknown");
    }

    [Fact]
    public void Detect_LayeredScreen_OnlyMatchesWhenItsOwnLayerRootIsTopmost()
    {
        var catalog = BuildCatalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": {
                "base.marker": { "strategies": [{ "resourceId": "baseMarker" }] },
                "overlay.marker": { "strategies": [{ "resourceId": "overlayMarker" }] }
              },
              "screens": {
                "Base": { "requiredSelectors": ["base.marker"] },
                "Overlay": { "requiredSelectors": ["overlay.marker"], "layerRootResourceId": "overlayRoot" }
              }
            }
            """);

        // Both the base screen's marker and an overlay layer are present in the same dump, as in survey S4.
        var hierarchy = Hierarchy(
            Node(resourceId: "baseMarker"),
            Node(resourceId: "overlayRoot", children: [Node(resourceId: "overlayMarker")]));

        var result = ScreenDetector.Detect(catalog, hierarchy, activity: "Any");

        // The overlay is on top, so "Base" must not win even though its own required selector still resolves.
        result.Name.ShouldBe("Overlay");
    }

    [Fact]
    public void Detect_NoOverlayLayerPresent_BaseScreenStillMatches()
    {
        var catalog = BuildCatalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": {
                "base.marker": { "strategies": [{ "resourceId": "baseMarker" }] },
                "overlay.marker": { "strategies": [{ "resourceId": "overlayMarker" }] }
              },
              "screens": {
                "Base": { "requiredSelectors": ["base.marker"] },
                "Overlay": { "requiredSelectors": ["overlay.marker"], "layerRootResourceId": "overlayRoot" }
              }
            }
            """);
        var hierarchy = Hierarchy(Node(resourceId: "baseMarker"));

        var result = ScreenDetector.Detect(catalog, hierarchy, activity: "Any");

        result.Name.ShouldBe("Base");
    }

    [Fact]
    public void Detect_AnySelectorsPartiallyPresent_AddsProportionalWeight()
    {
        var catalog = BuildCatalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": {
                "a": { "strategies": [{ "resourceId": "a" }] },
                "x": { "strategies": [{ "resourceId": "x" }] },
                "y": { "strategies": [{ "resourceId": "y" }] }
              },
              "screens": { "Screen": { "requiredSelectors": ["a"], "anySelectors": ["x", "y"] } }
            }
            """);
        var hierarchy = Hierarchy(Node(resourceId: "a"), Node(resourceId: "x"));

        var result = ScreenDetector.Detect(catalog, hierarchy, activity: "Any");

        // 0.5 (required) + 0.4 (no activityRegex constraint, so it's treated as satisfied)
        // + 0.05 (1 of 2 any-selectors, half of the 0.1 weight)
        result.Confidence.ShouldBe(0.95, 0.001);
    }
}
