using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

/// <summary>The portrait lock: marker first, then the puts; restore puts the user's values back and only then
/// drops the marker. Run against a small in-memory phone that keeps the settings and the marker file.</summary>
public sealed class AdbScreenRotationLockTests
{
    private const string Marker = "/data/local/tmp/asf-rotation";

    private sealed class FakePhone
    {
        public FakePhone(string? autoRotate, string? userRotation, string? marker = null)
        {
            Settings["accelerometer_rotation"] = autoRotate;
            Settings["user_rotation"] = userRotation;
            MarkerContent = marker;
            Client.ShellResponder = Respond;
        }

        public FakeAdbClient Client { get; } = new();

        public FakeClock Clock { get; } = new();

        public Dictionary<string, string?> Settings { get; } = [];

        public string? MarkerContent { get; set; }

        /// <summary>Commands (as text) that exit with code 1 without having any effect.</summary>
        public HashSet<string> Failing { get; } = [];

        public List<string> Commands => [.. Client.CallLog.Where(c => c.Operation == nameof(IAdbClient.ExecuteShellAsync)).Select(c => c.Detail)];

        public List<string> Writes => [.. Commands.Where(c => !c.StartsWith("settings get", StringComparison.Ordinal) && !c.StartsWith("cat ", StringComparison.Ordinal))];

        public AdbScreenRotationLock CreateLock() => new(Client, Clock);

        private ShellResult Respond(ShellCommand command)
        {
            var text = command.ToString();
            if (Failing.Contains(text))
            {
                return new ShellResult(1, string.Empty, "failed", TimeSpan.Zero);
            }

            if (text.StartsWith("settings get system ", StringComparison.Ordinal))
            {
                return Ok((Settings[text["settings get system ".Length..]] ?? "null") + "\n");
            }

            if (text.StartsWith("settings put system ", StringComparison.Ordinal))
            {
                var parts = text["settings put system ".Length..].Split(' ');
                Settings[parts[0]] = parts[1];
                return Ok(string.Empty);
            }

            if (text.StartsWith("sh -c echo ", StringComparison.Ordinal) && text.EndsWith("> " + Marker, StringComparison.Ordinal))
            {
                MarkerContent = text["sh -c echo ".Length..^(" > " + Marker).Length] + "\n";
                return Ok(string.Empty);
            }

            if (text == "cat " + Marker)
            {
                return MarkerContent is null ? new ShellResult(1, string.Empty, "No such file", TimeSpan.Zero) : Ok(MarkerContent);
            }

            if (text == "rm -f " + Marker)
            {
                MarkerContent = null;
                return Ok(string.Empty);
            }

            return Ok(string.Empty);
        }

        private static ShellResult Ok(string stdout) => new(0, stdout, string.Empty, TimeSpan.Zero);
    }

    [Fact]
    public async Task Acquire_WritesTheMarkerBeforeAnyPut_ThenForcesPortraitAndWaitsForTheSettle()
    {
        var phone = new FakePhone("1", "1");

        await using var handle = await phone.CreateLock().AcquireAsync("SER");

        phone.Writes.ShouldBe(
        [
            $"sh -c echo 1 1 > {Marker}",
            "settings put system accelerometer_rotation 0",
            "settings put system user_rotation 0",
        ]);
        phone.Settings["accelerometer_rotation"].ShouldBe("0");
        phone.Settings["user_rotation"].ShouldBe("0");
        phone.Clock.Delays.ShouldBe([TimeSpan.FromSeconds(1)]);
    }

    [Fact]
    public async Task Dispose_PutsTheUsersValuesBackAndOnlyThenDeletesTheMarker()
    {
        var phone = new FakePhone("1", "3");
        var handle = await phone.CreateLock().AcquireAsync("SER");
        phone.Client.CallLog.Clear();

        await handle.DisposeAsync();

        phone.Commands.ShouldBe(
        [
            "settings put system user_rotation 3",
            "settings put system accelerometer_rotation 1",
            $"rm -f {Marker}",
        ]);
        phone.Settings["accelerometer_rotation"].ShouldBe("1");
        phone.Settings["user_rotation"].ShouldBe("3");
        phone.MarkerContent.ShouldBeNull();
    }

    [Fact]
    public async Task Acquire_WhenAlreadyPortraitAndLocked_WritesNothingAndRestoresNothing()
    {
        var phone = new FakePhone("0", "0");

        var handle = await phone.CreateLock().AcquireAsync("SER");
        await handle.DisposeAsync();

        phone.Writes.ShouldBeEmpty();
        phone.Clock.Delays.ShouldBeEmpty();
    }

    [Fact]
    public async Task Acquire_TreatsANullUserRotationAsPortrait()
    {
        var phone = new FakePhone("1", "null");

        var handle = await phone.CreateLock().AcquireAsync("SER");
        phone.MarkerContent.ShouldBe("1 0\n");
        await handle.DisposeAsync();

        phone.Settings["user_rotation"].ShouldBe("0");
        phone.Settings["accelerometer_rotation"].ShouldBe("1");
    }

    [Fact]
    public async Task Acquire_WithAnExistingMarker_KeepsItAndRestoresItsValues_NotTheCurrentOnes()
    {
        // A previous run died after forcing portrait: the phone now reads 0 0, the marker has the user's 1 2.
        var phone = new FakePhone("0", "0", marker: "1 2\n");

        var handle = await phone.CreateLock().AcquireAsync("SER");

        phone.Commands.ShouldNotContain(c => c.StartsWith("sh -c echo", StringComparison.Ordinal));
        phone.MarkerContent.ShouldBe("1 2\n");

        await handle.DisposeAsync();

        phone.Settings["accelerometer_rotation"].ShouldBe("1");
        phone.Settings["user_rotation"].ShouldBe("2");
        phone.MarkerContent.ShouldBeNull();
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("1")]
    [InlineData("1 2 3")]
    [InlineData("2 0")]
    [InlineData("1 4")]
    [InlineData("1; reboot 0")]
    [InlineData("")]
    public async Task Acquire_IgnoresAnInvalidMarkerAndOverwritesItWithTheCurrentValues(string garbage)
    {
        var phone = new FakePhone("1", "0", marker: garbage);

        var handle = await phone.CreateLock().AcquireAsync("SER");

        phone.Writes.First().ShouldBe($"sh -c echo 1 0 > {Marker}");
        await handle.DisposeAsync();
        phone.Settings["accelerometer_rotation"].ShouldBe("1");
        phone.Settings["user_rotation"].ShouldBe("0");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("2")]
    [InlineData("rm -rf /")]
    [InlineData(null)]
    public async Task Acquire_WhenAutoRotateIsUnknown_ChangesNothingAndRestoresNothing(string? autoRotate)
    {
        var phone = new FakePhone(autoRotate, "1");

        var handle = await phone.CreateLock().AcquireAsync("SER");
        await handle.DisposeAsync();

        phone.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Acquire_WhenTheMarkerCannotBeWritten_ChangesNothing()
    {
        var phone = new FakePhone("1", "0");
        phone.Failing.Add($"sh -c echo 1 0 > {Marker}");

        var handle = await phone.CreateLock().AcquireAsync("SER");
        await handle.DisposeAsync();

        phone.Commands.ShouldNotContain(c => c.StartsWith("settings put", StringComparison.Ordinal));
        phone.Settings["accelerometer_rotation"].ShouldBe("1");
    }

    [Fact]
    public async Task Acquire_WhenAPutFailsAfterTheMarker_TheHandleStillRestores()
    {
        var phone = new FakePhone("1", "2");
        phone.Failing.Add("settings put system user_rotation 0");

        var handle = await phone.CreateLock().AcquireAsync("SER");
        phone.Failing.Clear();
        await handle.DisposeAsync();

        phone.Settings["accelerometer_rotation"].ShouldBe("1");
        phone.Settings["user_rotation"].ShouldBe("2");
        phone.MarkerContent.ShouldBeNull();
    }

    [Fact]
    public async Task Dispose_WhenARestoreFails_KeepsTheMarkerAndDoesNotThrow()
    {
        var phone = new FakePhone("1", "2");
        var handle = await phone.CreateLock().AcquireAsync("SER");
        phone.Failing.Add("settings put system accelerometer_rotation 1");

        await handle.DisposeAsync();

        phone.MarkerContent.ShouldBe("1 2\n");
        phone.Commands.ShouldNotContain($"rm -f {Marker}");
    }

    [Fact]
    public async Task Dispose_Twice_RestoresOnce()
    {
        var phone = new FakePhone("1", "0");
        var handle = await phone.CreateLock().AcquireAsync("SER");
        phone.Client.CallLog.Clear();

        await handle.DisposeAsync();
        var afterFirst = phone.Commands.Count;
        await handle.DisposeAsync();

        phone.Commands.Count.ShouldBe(afterFirst);
    }

    [Fact]
    public async Task AdbFailures_NeverThrow_OnAcquireOrDispose()
    {
        var phone = new FakePhone("1", "0");
        for (var i = 0; i < 20; i++)
        {
            phone.Client.FailNext(nameof(IAdbClient.ExecuteShellAsync), new Error("Adb.Gone", "device offline"));
        }

        var handle = await phone.CreateLock().AcquireAsync("SER");
        await Should.NotThrowAsync(async () => await handle.DisposeAsync());
    }

    [Fact]
    public async Task AdbThrowing_NeverEscapesFromAcquire()
    {
        var phone = new FakePhone("1", "0");
        phone.Client.ShellResponder = _ => throw new IOException("pipe broken");

        var handle = await phone.CreateLock().AcquireAsync("SER");

        await Should.NotThrowAsync(async () => await handle.DisposeAsync());
    }
}
