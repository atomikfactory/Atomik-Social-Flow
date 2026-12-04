using AtomikSocialFlow.Infrastructure.Adb.Locating;

namespace AtomikSocialFlow.Integration.Tests;

/// <summary>Exercises <see cref="AdbLocator" /> against the real file system/environment (no fake).
/// Skips rather than fails when no adb.exe is installed on the machine running the test.</summary>
public sealed class AdbLocatorIntegrationTests
{
    [Fact]
    public void Locate_RealEnvironment_FindsAnInstalledAdbNamedAdbExe()
    {
        var locator = new AdbLocator();

        var result = locator.Locate();

        if (result.IsFailure)
        {
            Assert.Skip("No adb.exe is installed/discoverable on this machine.");
            return;
        }

        File.Exists(result.Value).ShouldBeTrue();
        string.Equals(Path.GetFileName(result.Value), "adb.exe", StringComparison.OrdinalIgnoreCase).ShouldBeTrue();
    }
}
