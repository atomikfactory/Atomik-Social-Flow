using AtomikSocialFlow.Platforms.Android.Selectors;

namespace AtomikSocialFlow.Platforms.Android.Tests.Selectors;

public sealed class AppVersionRangeTests
{
    [Theory]
    [InlineData(">=19.0", "21.37.42", true)]
    [InlineData(">=19.0", "19.0", true)]
    [InlineData(">=19.0", "18.99", false)]
    [InlineData("<22.0", "21.37.42", true)]
    [InlineData("<22.0", "22.0", false)]
    [InlineData(">=19.0,<22.0", "21.37.42", true)]
    [InlineData(">=19.0,<22.0", "22.1", false)]
    [InlineData(null, "1.0", true)]
    public void IsSatisfiedBy_EvaluatesClauses(string? range, string version, bool expected) =>
        AppVersionRange.IsSatisfiedBy(range, version).ShouldBe(expected);
}
