using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Adb.Locating;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class AdbLocatorTests
{
    private sealed class FakeEnvironmentProbe : IAdbEnvironmentProbe
    {
        public HashSet<string> ExistingFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> EnvironmentVariables { get; } = new(StringComparer.Ordinal);

        public bool FileExists(string path) => ExistingFiles.Contains(path);

        public string? GetEnvironmentVariable(string name) => EnvironmentVariables.GetValueOrDefault(name);
    }

    [Fact]
    public void Locate_OverridePathExistsAndIsAdbExe_ReturnsOverridePath()
    {
        var probe = new FakeEnvironmentProbe();
        probe.ExistingFiles.Add(@"C:\custom\adb.exe");
        var locator = new AdbLocator(@"C:\custom\adb.exe", probe);

        var result = locator.Locate();

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(@"C:\custom\adb.exe");
    }

    [Fact]
    public void Locate_OverridePathNotNamedAdbExe_FailsWithoutFallingBack()
    {
        var probe = new FakeEnvironmentProbe();
        probe.EnvironmentVariables["PATH"] = @"C:\platform-tools";
        probe.ExistingFiles.Add(@"C:\platform-tools\adb.exe");
        var locator = new AdbLocator(@"C:\custom\not-adb.exe", probe);

        var result = locator.Locate();

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.AdbNotFound);
    }

    [Fact]
    public void Locate_OverridePathDoesNotExist_ReturnsAdbNotFound()
    {
        var probe = new FakeEnvironmentProbe();
        var locator = new AdbLocator(@"C:\missing\adb.exe", probe);

        var result = locator.Locate();

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.AdbNotFound);
    }

    [Fact]
    public void Locate_NoOverride_FindsAdbOnPath()
    {
        var probe = new FakeEnvironmentProbe();
        probe.EnvironmentVariables["PATH"] = @"C:\tools\nothing-here;C:\platform-tools";
        probe.ExistingFiles.Add(@"C:\platform-tools\adb.exe");
        var locator = new AdbLocator(null, probe);

        var result = locator.Locate();

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(@"C:\platform-tools\adb.exe");
    }

    [Fact]
    public void Locate_NotOnPath_FallsBackToLocalAppData()
    {
        var probe = new FakeEnvironmentProbe();
        probe.EnvironmentVariables["PATH"] = @"C:\tools\nothing-here";
        probe.EnvironmentVariables["LOCALAPPDATA"] = @"C:\Users\someone\AppData\Local";
        probe.ExistingFiles.Add(@"C:\Users\someone\AppData\Local\Android\Sdk\platform-tools\adb.exe");
        var locator = new AdbLocator(null, probe);

        var result = locator.Locate();

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(@"C:\Users\someone\AppData\Local\Android\Sdk\platform-tools\adb.exe");
    }

    [Fact]
    public void Locate_NotOnPathOrLocalAppData_FallsBackToAndroidHome()
    {
        var probe = new FakeEnvironmentProbe();
        probe.EnvironmentVariables["ANDROID_HOME"] = @"C:\android-sdk";
        probe.ExistingFiles.Add(@"C:\android-sdk\platform-tools\adb.exe");
        var locator = new AdbLocator(null, probe);

        var result = locator.Locate();

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(@"C:\android-sdk\platform-tools\adb.exe");
    }

    [Fact]
    public void Locate_NothingFound_ReturnsAdbNotFound()
    {
        var probe = new FakeEnvironmentProbe();
        var locator = new AdbLocator(null, probe);

        var result = locator.Locate();

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.AdbNotFound);
    }
}
