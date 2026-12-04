using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Adb.Parsing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class CurrentActivityParserTests
{
    [Fact]
    public void ParseActivities_TopResumedActivityLine_ExtractsComponentWithDollarSign()
    {
        const string output =
            "    topResumedActivity=ActivityRecord{268083133 u0 com.google.android.youtube/.app.honeycomb.Shell$HomeActivity t25}\n" +
            "  ResumedActivity: ActivityRecord{268083133 u0 com.google.android.youtube/.app.honeycomb.Shell$HomeActivity t25}\n";

        var result = CurrentActivityParser.ParseActivities(output);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe("com.google.android.youtube/.app.honeycomb.Shell$HomeActivity");
    }

    [Fact]
    public void ParseActivities_OnlyResumedActivityLine_FallsBackToIt()
    {
        const string output = "  ResumedActivity: ActivityRecord{abc123 u0 com.example.app/.MainActivity t1}\n";

        var result = CurrentActivityParser.ParseActivities(output);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe("com.example.app/.MainActivity");
    }

    [Fact]
    public void ParseActivities_NoResumedActivity_ReturnsParseError()
    {
        var result = CurrentActivityParser.ParseActivities("nothing relevant here");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.ParseError);
    }

    [Fact]
    public void ParseWindowFocus_MCurrentFocusLine_ExtractsComponent()
    {
        const string output = "  mCurrentFocus=Window{a1b2c3d u0 com.google.android.youtube/com.google.android.apps.youtube.app.watchwhile.WatchWhileActivity}\n";

        var result = CurrentActivityParser.ParseWindowFocus(output);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe("com.google.android.youtube/com.google.android.apps.youtube.app.watchwhile.WatchWhileActivity");
    }

    [Fact]
    public void ParseWindowFocus_NoFocusLine_ReturnsParseError()
    {
        var result = CurrentActivityParser.ParseWindowFocus("nothing relevant");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.ParseError);
    }
}
