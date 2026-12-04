using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

/// <summary>Plan 12 S42: earlier copies of the same video (<c>&lt;base&gt;_&lt;8 hex&gt;.&lt;ext&gt;</c>) are removed
/// from the device, and their MediaStore rows with them, before the new copy is pushed.</summary>
public sealed class AdbVideoTransferStaleCopyCleanupTests
{
    private const string NewName = "short-04-handbrake_aaaaaaaa.mp4";
    private const string Dir = "/sdcard/Movies/AtomikSocialFlow/";
    private static readonly DeviceInfo _device = new("SERIAL1", "Pixel 8", "Google", "17", 37, DeviceState.Device, "1");

    private static VideoAsset CreateVideo() => new(
        filePath: @"C:\videos\clip.mp4", fileName: "clip.mp4", sizeBytes: 100, duration: TimeSpan.FromSeconds(12), width: 1080, height: 1920, container: "mp4");

    private const long DeviceNow = 1_800_000_000;
    private const long Old = DeviceNow - (48 * 3600);
    private const long Young = DeviceNow - 3600;

    // mtimeOutput maps a remote path to the stdout of `stat -c %Y` (default: 48 h old); deviceNow is the
    // stdout of the device's `date +%s` (default: DeviceNow).
    private static FakeAdbClient CreateClient(string lsOutput, string newName = NewName, Func<string, string>? mtimeOutput = null, string? deviceNow = null)
    {
        var client = new FakeAdbClient();
        client.ShellResponder = command =>
        {
            var text = command.ToString();
            if (text.StartsWith("ls -1 ", StringComparison.Ordinal))
            {
                return new ShellResult(0, lsOutput, string.Empty, TimeSpan.Zero);
            }

            if (text == "date +%s")
            {
                return new ShellResult(0, deviceNow ?? $"{DeviceNow}\n", string.Empty, TimeSpan.Zero);
            }

            if (text.StartsWith("stat -c %Y ", StringComparison.Ordinal))
            {
                return new ShellResult(0, mtimeOutput?.Invoke(text["stat -c %Y ".Length..]) ?? $"{Old}\n", string.Empty, TimeSpan.Zero);
            }

            if (text.StartsWith("stat", StringComparison.Ordinal))
            {
                return new ShellResult(0, "100\n", string.Empty, TimeSpan.Zero);
            }

            if (text.StartsWith("content query", StringComparison.Ordinal))
            {
                return new ShellResult(0, $"Row: 0 _id=42, _display_name={newName}, _size=100\n", string.Empty, TimeSpan.Zero);
            }

            return new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        };
        return client;
    }

    private static List<string> ShellLog(FakeAdbClient client) =>
        [.. client.CallLog.Where(c => c.Operation == nameof(IAdbClient.ExecuteShellAsync)).Select(c => c.Detail)];

    private static bool IsRemoval(string detail) =>
        detail.StartsWith("rm ", StringComparison.Ordinal) || detail.StartsWith("content delete", StringComparison.Ordinal);

    private static Task<Result<DeviceVideoReference>> Run(FakeAdbClient client, string name = NewName) =>
        new AdbVideoTransferService(client, new FakeClock()).TransferAsync(_device, CreateVideo(), name, null, CancellationToken.None);

    [Fact]
    public async Task StaleCopiesOfSameVideo_RemovesExactlyThoseFilesAndRowsBeforePush()
    {
        var client = CreateClient(
            "short-04-handbrake_b8cc5e21.mp4\nshort-04-handbrake_22d368b2.mp4\nshort-04-handbrake_c5766df6.mp4\n"
            + "short-03-greenshot_5e93c3d1.mp4\nnotes.txt\nshort-04-handbrake_aaaaaaaa.mp4\nshort-04-handbrake_ZZZZZZZZ.mp4\n"
            + "short-04-handbrake_b8cc5e21.mp4.bak\nxshort-04-handbrake_b8cc5e21.mp4\nshort-04-handbrake_b8cc5e21.mov\n");

        (await Run(client)).IsSuccess.ShouldBeTrue();

        var shell = ShellLog(client);
        var removals = shell.Where(IsRemoval).ToList();
        removals.Count.ShouldBe(6);
        foreach (var id in new[] { "b8cc5e21", "22d368b2", "c5766df6" })
        {
            var name = $"short-04-handbrake_{id}.mp4";
            shell.ShouldContain($"rm {Dir}{name}");
            removals.Count(c => c.StartsWith("content delete", StringComparison.Ordinal) && c.Contains(name, StringComparison.Ordinal)).ShouldBe(1);
        }

        removals.ShouldAllBe(c => !c.Contains("greenshot", StringComparison.Ordinal)
            && !c.Contains("notes", StringComparison.Ordinal)
            && !c.Contains("aaaaaaaa", StringComparison.Ordinal)
            && !c.Contains("ZZZZZZZZ", StringComparison.Ordinal)
            && !c.Contains(".bak", StringComparison.Ordinal)
            && !c.Contains(".mov", StringComparison.Ordinal)
            && !c.Contains("xshort", StringComparison.Ordinal));

        var push = client.CallLog.FindIndex(c => c.Operation == nameof(IAdbClient.PushFileAsync));
        client.CallLog.FindIndex(c => c.Detail == $"ls -1 {Dir}").ShouldBeLessThan(push);
        client.CallLog.FindLastIndex(c => IsRemoval(c.Detail)).ShouldBeLessThan(push);
    }

    [Fact]
    public async Task StaleCopy_RemovesMediaStoreRowByRelativePathAndDisplayName()
    {
        var client = CreateClient("short-04-handbrake_b8cc5e21.mp4\n");

        (await Run(client)).IsSuccess.ShouldBeTrue();

        var delete = ShellLog(client).Single(c => c.StartsWith("content delete", StringComparison.Ordinal));
        delete.ShouldContain("content://media/external/video/media");
        delete.ShouldContain("relative_path='Movies/AtomikSocialFlow/' AND _display_name='short-04-handbrake_b8cc5e21.mp4'");
    }

    [Fact]
    public async Task NoStaleCopies_RunsNoRemoval()
    {
        var client = CreateClient("short-03-greenshot_5e93c3d1.mp4\nshort-04-handbrake_aaaaaaaa.mp4\n");

        (await Run(client)).IsSuccess.ShouldBeTrue();

        ShellLog(client).ShouldNotContain(c => IsRemoval(c));
    }

    [Fact]
    public async Task ListFailsAtTransport_TransferStillSucceeds()
    {
        var client = CreateClient(string.Empty);
        // Shell calls in order: 1 mkdir, 2 ls.
        client.FailAtOccurrence(nameof(IAdbClient.ExecuteShellAsync), 2, new Error(AdbErrorCodes.DeviceLost, "gone"));

        (await Run(client)).IsSuccess.ShouldBeTrue();

        client.CallLog.ShouldContain(c => c.Operation == nameof(IAdbClient.PushFileAsync));
    }

    [Fact]
    public async Task ListExitsNonZero_NoRemovalAndTransferSucceeds()
    {
        var client = new FakeAdbClient();
        client.ShellResponder = command =>
        {
            var text = command.ToString();
            return text.StartsWith("ls -1 ", StringComparison.Ordinal) ? new ShellResult(1, "short-04-handbrake_b8cc5e21.mp4\n", "denied", TimeSpan.Zero)
                : text.StartsWith("stat", StringComparison.Ordinal) ? new ShellResult(0, "100\n", string.Empty, TimeSpan.Zero)
                : text.StartsWith("content query", StringComparison.Ordinal) ? new ShellResult(0, $"Row: 0 _id=42, _display_name={NewName}, _size=100\n", string.Empty, TimeSpan.Zero)
                : new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        };

        (await Run(client)).IsSuccess.ShouldBeTrue();

        ShellLog(client).ShouldNotContain(c => IsRemoval(c));
    }

    [Fact]
    public async Task RmFailsForOneCopy_ContinuesWithTheNextAndTransferSucceeds()
    {
        var client = CreateClient("short-04-handbrake_b8cc5e21.mp4\nshort-04-handbrake_22d368b2.mp4\n");
        // Shell calls in order: 1 mkdir, 2 ls, 3 date, 4 stat mtime (first copy), 5 rm (first copy).
        client.FailAtOccurrence(nameof(IAdbClient.ExecuteShellAsync), 5, new Error(AdbErrorCodes.DeviceLost, "gone"));

        (await Run(client)).IsSuccess.ShouldBeTrue();

        ShellLog(client).ShouldContain($"rm {Dir}short-04-handbrake_22d368b2.mp4");
    }

    [Theory]
    [InlineData("clip.mp4")]
    [InlineData("clip_1234.mp4")]
    [InlineData("clip_ABCDEF12.mp4")]
    [InlineData("clip_aaaaaaaa")]
    [InlineData("_aaaaaaaa.mp4")]
    public async Task RemoteNameNotInExpectedShape_SkipsCleanup(string name)
    {
        var client = CreateClient("clip_b8cc5e21.mp4\n_b8cc5e21.mp4\nclip_b8cc5e21\n", name);

        (await Run(client, name)).IsSuccess.ShouldBeTrue();

        ShellLog(client).ShouldNotContain(c => c.StartsWith("ls -1 ", StringComparison.Ordinal) || IsRemoval(c));
    }

    [Fact]
    public async Task BaseNameWithDot_IsEscaped_SoOnlyLiteralMatchesAreRemoved()
    {
        var client = CreateClient(
            "a.b_b8cc5e21.mp4\naxb_b8cc5e21.mp4\na.b_b8cc5e21Xmp4\n", "a.b_aaaaaaaa.mp4");

        (await Run(client, "a.b_aaaaaaaa.mp4")).IsSuccess.ShouldBeTrue();

        ShellLog(client).Where(c => c.StartsWith("rm ", StringComparison.Ordinal)).ShouldBe([$"rm {Dir}a.b_b8cc5e21.mp4"]);
    }

    [Theory]
    [InlineData("a b_aaaaaaaa.mp4")]
    [InlineData("a'b_aaaaaaaa.mp4")]
    [InlineData("a+b(1)_aaaaaaaa.mp4")]
    [InlineData("a$b_aaaaaaaa.mp4")]
    [InlineData("../x_aaaaaaaa.mp4")]
    public async Task RemoteNameWithCharactersTheSanitizerNeverEmits_SkipsCleanup(string name)
    {
        var client = CreateClient("a_b8cc5e21.mp4\n", name);

        (await Run(client, name)).IsSuccess.ShouldBeTrue();

        ShellLog(client).ShouldNotContain(c => c.StartsWith("ls -1 ", StringComparison.Ordinal) || IsRemoval(c));
    }

    [Fact]
    public async Task DifferentVideoWhoseNameExtendsThisOne_IsNeverRemoved()
    {
        var client = CreateClient(
            "short-04_b8cc5e21.mp4\nshort-04-handbrake_b8cc5e21.mp4\nshort-04_x_b8cc5e21.mp4\nshort-04_b8cc5e21_22d368b2.mp4\n",
            "short-04_aaaaaaaa.mp4");

        (await Run(client, "short-04_aaaaaaaa.mp4")).IsSuccess.ShouldBeTrue();

        ShellLog(client).Where(c => c.StartsWith("rm ", StringComparison.Ordinal)).ShouldBe([$"rm {Dir}short-04_b8cc5e21.mp4"]);
    }

    [Fact]
    public async Task CancellationDuringCleanup_Propagates()
    {
        var client = CreateClient("short-04-handbrake_b8cc5e21.mp4\n");
        var inner = client.ShellResponder!;
        client.ShellResponder = command => command.ToString().StartsWith("ls -1 ", StringComparison.Ordinal)
            ? throw new OperationCanceledException()
            : inner(command);

        await Should.ThrowAsync<OperationCanceledException>(() => Run(client));

        client.CallLog.ShouldNotContain(c => c.Operation == nameof(IAdbClient.PushFileAsync));
    }

    [Fact]
    public async Task CopiesYoungerThan24Hours_AreKeptAndOlderOnesRemoved()
    {
        var client = CreateClient(
            "short-04-handbrake_b8cc5e21.mp4\nshort-04-handbrake_22d368b2.mp4\nshort-04-handbrake_c5766df6.mp4\n",
            mtimeOutput: path => path.Contains("b8cc5e21", StringComparison.Ordinal) ? $"{DeviceNow - (24 * 3600)}\n"
                : path.Contains("22d368b2", StringComparison.Ordinal) ? $"{DeviceNow - (24 * 3600) + 1}\n" : $"{Young}\n");

        (await Run(client)).IsSuccess.ShouldBeTrue();

        ShellLog(client).Where(c => c.StartsWith("rm ", StringComparison.Ordinal)).ShouldBe([$"rm {Dir}short-04-handbrake_b8cc5e21.mp4"]);
    }

    [Fact]
    public async Task TwoTransfersOfTheSameVideoInARow_KeepBothCopies()
    {
        var first = CreateClient("short-04-handbrake_aaaaaaaa.mp4\n", "short-04-handbrake_aaaaaaaa.mp4", _ => $"{Young}\n");
        (await Run(first, "short-04-handbrake_aaaaaaaa.mp4")).IsSuccess.ShouldBeTrue();

        // The second transfer (a new suffix) sees the first copy, touched at transfer time, an hour ago.
        var second = CreateClient("short-04-handbrake_aaaaaaaa.mp4\n", "short-04-handbrake_bbbbbbbb.mp4", _ => $"{Young}\n");
        (await Run(second, "short-04-handbrake_bbbbbbbb.mp4")).IsSuccess.ShouldBeTrue();

        ShellLog(first).ShouldNotContain(c => IsRemoval(c));
        ShellLog(second).ShouldNotContain(c => IsRemoval(c));
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage\n")]
    [InlineData("-5\n")]
    [InlineData("1800000001\n")]
    [InlineData("99999999999999999999\n")]
    public async Task UnreadableOrFutureMtime_KeepsTheCopy(string mtime)
    {
        var client = CreateClient("short-04-handbrake_b8cc5e21.mp4\n", mtimeOutput: _ => mtime);

        (await Run(client)).IsSuccess.ShouldBeTrue();

        ShellLog(client).ShouldNotContain(c => IsRemoval(c));
    }

    [Fact]
    public async Task MtimeCommandFails_KeepsTheCopy()
    {
        var client = CreateClient("short-04-handbrake_b8cc5e21.mp4\n");
        var inner = client.ShellResponder!;
        client.ShellResponder = command => command.ToString().StartsWith("stat -c %Y ", StringComparison.Ordinal)
            ? new ShellResult(1, string.Empty, "No such file", TimeSpan.Zero)
            : inner(command);

        (await Run(client)).IsSuccess.ShouldBeTrue();

        ShellLog(client).ShouldNotContain(c => IsRemoval(c));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a number\n")]
    [InlineData("0\n")]
    public async Task UnreadableDeviceTime_KeepsEverythingWithoutReadingMtimes(string deviceNow)
    {
        var client = CreateClient("short-04-handbrake_b8cc5e21.mp4\n", deviceNow: deviceNow);

        (await Run(client)).IsSuccess.ShouldBeTrue();

        ShellLog(client).ShouldNotContain(c => IsRemoval(c) || c.StartsWith("stat -c %Y ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NewNameAlreadyListed_IsNeverDeleted()
    {
        var client = CreateClient(NewName + "\n");

        (await Run(client)).IsSuccess.ShouldBeTrue();

        ShellLog(client).ShouldNotContain(c => IsRemoval(c));
    }
}
