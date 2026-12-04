using AtomikSocialFlow.Infrastructure.Adb.Parsing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class GetPropParserTests
{
    [Fact]
    public void Parse_TypicalGetpropOutput_ExtractsKnownKeys()
    {
        const string output =
            "[ro.product.model]: [Pixel 8]\n" +
            "[ro.product.manufacturer]: [Google]\n" +
            "[ro.build.version.release]: [17]\n" +
            "[ro.build.version.sdk]: [37]\n";

        var props = GetPropParser.Parse(output);

        props["ro.product.model"].ShouldBe("Pixel 8");
        props["ro.product.manufacturer"].ShouldBe("Google");
        props["ro.build.version.release"].ShouldBe("17");
        props["ro.build.version.sdk"].ShouldBe("37");
    }

    [Fact]
    public void Parse_EmptyValue_ParsesAsEmptyString()
    {
        var props = GetPropParser.Parse("[ro.some.prop]: []\n");

        props["ro.some.prop"].ShouldBe(string.Empty);
    }

    [Fact]
    public void Parse_UnparsableLines_AreIgnored()
    {
        var props = GetPropParser.Parse("not a prop line\n[ro.product.model]: [Pixel 8]\n");

        props.Count.ShouldBe(1);
        props["ro.product.model"].ShouldBe("Pixel 8");
    }

    [Fact]
    public void Parse_EmptyOutput_ReturnsEmptyDictionary()
    {
        GetPropParser.Parse(string.Empty).ShouldBeEmpty();
    }
}
