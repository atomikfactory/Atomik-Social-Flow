using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Adb.Parsing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class UiHierarchyParserTests
{
    private const string MinimalHierarchy =
        "<?xml version='1.0' encoding='UTF-8' standalone='yes' ?><hierarchy rotation=\"0\">" +
        "<node index=\"0\" text=\"\" resource-id=\"root\" class=\"android.widget.FrameLayout\" package=\"com.example\" " +
        "content-desc=\"\" checkable=\"false\" checked=\"false\" clickable=\"false\" enabled=\"true\" focusable=\"false\" " +
        "focused=\"false\" scrollable=\"false\" long-clickable=\"false\" password=\"false\" selected=\"false\" bounds=\"[0,0][100,100]\" />" +
        "</hierarchy>";

    private static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public void Parse_HomeFixture_FindsClickableAncestorOfNonClickableImage()
    {
        var xml = File.ReadAllText(FixturePath("Home.hierarchy.xml"));

        var result = UiHierarchyParser.Parse(xml);

        result.IsSuccess.ShouldBeTrue();
        var hierarchy = result.Value;

        var createButton = hierarchy.FindByContentDescription("Create");
        createButton.ShouldNotBeNull();
        createButton!.Clickable.ShouldBeTrue();

        var image = hierarchy.FindByResourceId("image");
        image.ShouldNotBeNull();
        image!.Clickable.ShouldBeFalse();

        var clickableAncestor = image.ClickableSelfOrAncestor();
        clickableAncestor.ShouldNotBeNull();
        clickableAncestor!.ContentDescription.ShouldBe("Home");
    }

    [Fact]
    public void Parse_VolumeSheetFixture_ExposesTrackNameGainAndSlider()
    {
        var xml = File.ReadAllText(FixturePath("VolumeSheet.hierarchy.xml"));

        var result = UiHierarchyParser.Parse(xml);

        result.IsSuccess.ShouldBeTrue();
        var hierarchy = result.Value;

        hierarchy.FindByText("Volume").ShouldNotBeNull();
        hierarchy.FindByResourceId("track_name")!.Text.ShouldBe("Your audio");
        hierarchy.FindByResourceId("track_gain")!.Text.ShouldBe("100%");
        hierarchy.FindByResourceId("slider")!.ClassName.ShouldBe("android.widget.SeekBar");

        var doneButton = hierarchy.FindByContentDescription("Done");
        doneButton.ShouldNotBeNull();
        doneButton!.Clickable.ShouldBeTrue();
    }

    [Fact]
    public void Parse_UploadDetailsExpandedFixture_ExposesNafRowsAndDecodesXmlEntities()
    {
        var xml = File.ReadAllText(FixturePath("UploadDetailsExpanded.hierarchy.xml"));

        var result = UiHierarchyParser.Parse(xml);

        result.IsSuccess.ShouldBeTrue();
        var hierarchy = result.Value;

        hierarchy.AllNodes().Count(n => n.NotAccessibilityFriendly).ShouldBeGreaterThanOrEqualTo(7);

        var caption = hierarchy.AllNodes().FirstOrDefault(n => n.Text.StartsWith("ASF survey title", StringComparison.Ordinal));
        caption.ShouldNotBeNull();
        caption!.Text.ShouldBe("ASF survey title & test");
    }

    [Fact]
    public void Parse_UiNotIdleError_ReturnsUiNotIdleErrorCode()
    {
        var result = UiHierarchyParser.Parse("ERROR: could not get idle state.");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.UiNotIdle);
    }

    [Fact]
    public void Parse_EmptyOutput_ReturnsParseError()
    {
        var result = UiHierarchyParser.Parse("   ");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.ParseError);
    }

    [Fact]
    public void Parse_MalformedXml_ReturnsParseError()
    {
        var result = UiHierarchyParser.Parse("<hierarchy rotation=\"0\"><node></hierarchy>");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.ParseError);
    }

    [Fact]
    public void Parse_DumpConfirmationWrapperAroundXml_IsStrippedBeforeParsing()
    {
        var wrapped = "UI hierchary dumped to: /dev/tty\n" + MinimalHierarchy + "\nUI hierchary dumped to: /dev/tty\n";

        var result = UiHierarchyParser.Parse(wrapped);

        result.IsSuccess.ShouldBeTrue();
        result.Value.FindByResourceId("root").ShouldNotBeNull();
    }

    [Fact]
    public void Parse_RootHasNoParentAndIsExcludedFromAllNodes()
    {
        var result = UiHierarchyParser.Parse(MinimalHierarchy);

        result.IsSuccess.ShouldBeTrue();
        var hierarchy = result.Value;

        hierarchy.Root.Parent.ShouldBeNull();
        hierarchy.AllNodes().ShouldNotContain(hierarchy.Root);
        hierarchy.AllNodes().Single().ResourceId.ShouldBe("root");
        hierarchy.AllNodes().Single().Parent.ShouldBe(hierarchy.Root);
    }

    [Fact]
    public void Parse_TextAttributeWithNumericCharacterReferences_DecodesEmDashAndEmojiToLiteralCharacters()
    {
        // uiautomator dump XML-escapes non-ASCII attribute text as decimal numeric character references
        // (e.g. U+2014 em dash -> "&#8212;", U+1F3B8 guitar emoji, outside the BMP -> "&#127928;"); proves
        // XDocument.Parse decodes both back to the literal characters (docs/plan/10, F2).
        var xml =
            "<?xml version='1.0' encoding='UTF-8' standalone='yes' ?><hierarchy rotation=\"0\">" +
            "<node index=\"0\" text=\"Caf&#233; &#8212; &#231;a marche &#10003; &#8220;quoted&#8221; &#127928;\" resource-id=\"root\" " +
            "class=\"android.widget.EditText\" package=\"com.example\" content-desc=\"\" checkable=\"false\" checked=\"false\" " +
            "clickable=\"false\" enabled=\"true\" focusable=\"false\" focused=\"false\" scrollable=\"false\" long-clickable=\"false\" " +
            "password=\"false\" selected=\"false\" bounds=\"[0,0][100,100]\" />" +
            "</hierarchy>";

        var result = UiHierarchyParser.Parse(xml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.FindByResourceId("root")!.Text.ShouldBe("Café — ça marche ✓ “quoted” 🎸");
    }
}
