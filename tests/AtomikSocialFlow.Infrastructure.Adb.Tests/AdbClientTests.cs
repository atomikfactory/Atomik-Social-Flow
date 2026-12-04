using System.Security.Cryptography;
using System.Text;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class AdbClientTests
{
    private const string Serial = "ABCDEF01234567";

    private sealed class StubLocator(string path) : IAdbLocator
    {
        public Result<string> Locate() => path;
    }

    private static (AdbClient Client, FakeProcessRunner Runner, FakeClock Clock) CreateClient()
    {
        var runner = new FakeProcessRunner();
        var clock = new FakeClock();
        var client = new AdbClient(new StubLocator(@"C:\fake\adb.exe"), runner, clock, NullLogger<AdbClient>.Instance);
        return (client, runner, clock);
    }

    [Fact]
    public async Task ListDevicesAsync_Success_ParsesDeviceList()
    {
        var (client, runner, _) = CreateClient();
        runner.When(["devices", "-l"], new FakeProcessRunner.ScriptedResponse
        {
            ExitCode = 0,
            StdOut = "List of devices attached\nABCDEF01234567 device usb:1-2 product:husky model:Pixel_8 device:husky transport_id:1\n",
        });

        var result = await client.ListDevicesAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(1);
        result.Value[0].Serial.ShouldBe(Serial);
        result.Value[0].State.ShouldBe(DeviceState.Device);
    }

    [Fact]
    public async Task ListDevicesAsync_UnauthorizedStdErr_MapsToUnauthorizedError()
    {
        var (client, runner, _) = CreateClient();
        runner.When(["devices", "-l"], new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "error: device unauthorized." });

        var result = await client.ListDevicesAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task ExecuteShellAsync_QuotesTokenWithDollarSignForDeviceShell()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        await client.ExecuteShellAsync(Serial, ShellCommand.FromArguments("am", "start", "-n", "com.example/.Shell$Main"), null, CancellationToken.None);

        var invocation = runner.Invocations.Single();
        invocation.Arguments.ShouldBe(["-s", Serial, "shell", "am", "start", "-n", "'com.example/.Shell$Main'"]);
    }

    [Fact]
    public async Task ExecuteShellAsync_DeviceNotFoundStdErr_MapsToDeviceLost()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "error: device 'ABCDEF01234567' not found" });

        var result = await client.ExecuteShellAsync(Serial, ShellCommand.FromArguments("echo", "hi"), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.DeviceLost);
    }

    [Fact]
    public async Task ExecuteShellAsync_ProcessTimesOut_MapsToTimeoutError()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { Hang = true });

        var result = await client.ExecuteShellAsync(
            Serial, ShellCommand.FromArguments("sleep", "10"), new AdbOptions(Timeout: TimeSpan.FromMilliseconds(50)), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.Timeout);
    }

    [Fact]
    public async Task ExecuteShellAsync_NonZeroDeviceExitCode_IsReturnedAsShellResultNotAnError()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "no such file" });

        var result = await client.ExecuteShellAsync(Serial, ShellCommand.FromArguments("cat", "/missing"), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Succeeded.ShouldBeFalse();
        result.Value.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task ExecuteShellAsync_SucceedsFirstTry_NeverDelaysBetweenAttempts()
    {
        var (client, runner, clock) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var result = await client.ExecuteShellAsync(
            Serial, ShellCommand.FromArguments("echo", "hi"), new AdbOptions(MaxRetries: 2), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        clock.Delays.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteShellAsync_TransientFailureThenSuccess_RetriesAndSucceeds()
    {
        var (client, runner, clock) = CreateClient();
        var callCount = 0;
        runner.When(_ =>
        {
            callCount++;
            return callCount <= 2;
        }, new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "device offline" });
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var result = await client.ExecuteShellAsync(
            Serial, ShellCommand.FromArguments("echo", "hi"), new AdbOptions(MaxRetries: 2), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        callCount.ShouldBe(3);
        clock.Delays.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ExecuteShellAsync_FailsOnEveryAttempt_ReturnsLastFailureAfterExhaustingRetries()
    {
        var (client, runner, clock) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "device offline" });

        var result = await client.ExecuteShellAsync(
            Serial, ShellCommand.FromArguments("echo", "hi"), new AdbOptions(MaxRetries: 2), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.Offline);
        clock.Delays.Count.ShouldBe(2);
    }

    [Fact]
    public async Task PushFileAsync_LocalFileMissing_ReturnsLocalFileNotFound()
    {
        var (client, _, _) = CreateClient();

        var result = await client.PushFileAsync(Serial, @"C:\does\not\exist.mp4", "/sdcard/Movies/AtomikSocialFlow/x.mp4", null, null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.LocalFileNotFound);
    }

    [Fact]
    public async Task PushFileAsync_Success_ReportsProgressFromPercentLinesAndReturnsSummaryBytes()
    {
        var (client, runner, _) = CreateClient();
        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(tempFile, new byte[1000]);
            runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse
            {
                ExitCode = 0,
                Chunks = ["[ 50%] /sdcard/Movies/AtomikSocialFlow/x.mp4\r", "1 file pushed, 0 skipped. 1.0 MB/s (1000 bytes in 0.01s)\n"],
            });

            // Progress<T> marshals via the ThreadPool when there is no captured SynchronizationContext,
            // so a synchronous IProgress<T> is used here to avoid a race with the assertion below.
            var reports = new List<AtomikSocialFlow.Application.TransferProgress>();
            var progress = new SynchronousProgress<AtomikSocialFlow.Application.TransferProgress>(reports.Add);

            var result = await client.PushFileAsync(Serial, tempFile, "/sdcard/Movies/AtomikSocialFlow/x.mp4", progress, null, CancellationToken.None);

            result.IsSuccess.ShouldBeTrue();
            result.Value.BytesTransferred.ShouldBe(1000L);
            reports.ShouldContain(p => p.BytesTransferred == 500 && p.TotalBytes == 1000);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task PushFileAsync_FailsAtFiftyPercent_ReturnsCommandFailedAndNoSuccess()
    {
        var (client, runner, _) = CreateClient();
        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(tempFile, new byte[1000]);
            runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse
            {
                ExitCode = 1,
                StdErr = "adb: error: failed to copy",
                Chunks = ["[ 50%] /sdcard/Movies/AtomikSocialFlow/x.mp4\r"],
            });

            var result = await client.PushFileAsync(Serial, tempFile, "/sdcard/Movies/AtomikSocialFlow/x.mp4", null, null, CancellationToken.None);

            result.IsFailure.ShouldBeTrue();
            result.Error.Code.ShouldBe(AdbErrorCodes.CommandFailed);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task DumpUiHierarchyAsync_UiNotIdle_FallsBackToTheHelperDumpThatSkipsTheIdleWait()
    {
        // Pixel 11 Pro, Instagram 448 (2026-09-23): the Reels timeline plays on open and never lets uiautomator idle,
        // while the tree itself is perfectly readable; asf.Dump reads it without waiting (docs/plan/10).
        var (client, runner, clock) = CreateClient();
        const string helperXml = "<?xml version='1.0' encoding='UTF-8' standalone='yes' ?><hierarchy rotation=\"0\">"
            + "<node index=\"0\" text=\"\" resource-id=\"\" class=\"android.widget.Button\" package=\"com.instagram.android\" content-desc=\"Pause\" "
            + "checkable=\"false\" checked=\"false\" clickable=\"true\" enabled=\"true\" focusable=\"true\" focused=\"false\" scrollable=\"false\" "
            + "long-clickable=\"false\" password=\"false\" selected=\"false\" bounds=\"[0,1414][147,1562]\" /></hierarchy>";
        runner.When(args => args.Contains("uiautomator"), new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "ERROR: could not get idle state." });
        runner.When(args => args.Contains("sha256sum"), new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "No such file or directory" });
        runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });
        runner.When(args => args.Contains("asf.Dump"), new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = helperXml + "\n" });

        var result = await client.DumpUiHierarchyAsync(Serial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.FindByContentDescription("Pause").ShouldNotBeNull();
        runner.Invocations.Count(i => i.Arguments.Contains("uiautomator")).ShouldBe(1);
        clock.Delays.ShouldBeEmpty();
    }

    [Fact]
    public async Task DumpUiHierarchyAsync_UiNotIdleAndHelperDumpFails_StillReturnsUiNotIdle()
    {
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("uiautomator"), new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "ERROR: could not get idle state." });
        runner.When(args => args.Contains("sha256sum"), new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "No such file or directory" });
        runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });
        runner.When(args => args.Contains("asf.Dump"), new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "ERROR: java.lang.IllegalStateException: no active window" });

        var result = await client.DumpUiHierarchyAsync(Serial, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.UiNotIdle);
    }

    [Fact]
    public async Task DumpUiHierarchyAsync_UiNotIdle_ReturnsUiNotIdleWithoutRetrying()
    {
        // A not-idle dump already costs ~10 s inside uiautomator, so retrying here only multiplies the wait.
        // The UI driver decides whether to retry or to pause a playing preview first.
        var (client, runner, clock) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "ERROR: could not get idle state." });

        var result = await client.DumpUiHierarchyAsync(Serial, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.UiNotIdle);
        clock.Delays.ShouldBeEmpty();
        runner.Invocations.Count(i => i.Arguments.Contains("uiautomator")).ShouldBe(1);
    }

    [Fact]
    public async Task TakeScreenshotAsync_ValidPng_ParsesWidthAndHeight()
    {
        var (client, runner, _) = CreateClient();
        var png = BuildMinimalPng(4, 8);
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0, BinaryStdOut = png });

        var result = await client.TakeScreenshotAsync(Serial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Width.ShouldBe(4);
        result.Value.Height.ShouldBe(8);
    }

    [Fact]
    public async Task TakeScreenshotAsync_InvalidMagicBytes_ReturnsParseError()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0, BinaryStdOut = [0, 1, 2, 3] });

        var result = await client.TakeScreenshotAsync(Serial, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.ParseError);
    }

    [Fact]
    public async Task GetCurrentActivityAsync_ActivitiesOutputUnparsable_FallsBackToWindowDump()
    {
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("activities"), new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "nothing useful" });
        runner.When(args => args.Contains("window"), new FakeProcessRunner.ScriptedResponse
        {
            ExitCode = 0,
            StdOut = "mCurrentFocus=Window{a1 u0 com.google.android.youtube/.app.honeycomb.Shell$HomeActivity}",
        });

        var result = await client.GetCurrentActivityAsync(Serial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe("com.google.android.youtube/.app.honeycomb.Shell$HomeActivity");
    }

    [Fact]
    public async Task SendTextAsync_MultilineText_PressesEnterBetweenLines()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var result = await client.SendTextAsync(Serial, "Title\nDescription", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.ShouldContain(i => i.Arguments.SequenceEqual(new[] { "-s", Serial, "shell", "input", "text", "Title" }));
        runner.Invocations.ShouldContain(i => i.Arguments.SequenceEqual(new[] { "-s", Serial, "shell", "input", "keyevent", "66" }));
        runner.Invocations.ShouldContain(i => i.Arguments.SequenceEqual(new[] { "-s", Serial, "shell", "input", "text", "Description" }));
    }

    [Fact]
    public async Task SendTextAsync_PlainAsciiText_NeverTouchesTheClipboardHelper()
    {
        // The "input text" path is proven on hardware (docs/hardware-test-log.md); it must not change
        // for text it already handles.
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var result = await client.SendTextAsync(Serial, "hello world", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.ShouldHaveSingleItem();
        runner.Invocations[0].Arguments.ShouldBe(["-s", Serial, "shell", "input", "text", "hello%sworld"]);
    }

    [Fact]
    public async Task SendTextAsync_TextWithLoneCarriageReturn_NormalizesToLineFeedAndStaysOnInputTextPath()
    {
        // The WinUI multi-line TextBox writes a lone '\r' for Enter, never "\r\n" (docs/plan/10, F2);
        // before this normalization, AdbTextEscaper.Escape rejected '\r' outright as unsupported.
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var result = await client.SendTextAsync(Serial, "Title\rDescription", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.ShouldContain(i => i.Arguments.SequenceEqual(new[] { "-s", Serial, "shell", "input", "text", "Title" }));
        runner.Invocations.ShouldContain(i => i.Arguments.SequenceEqual(new[] { "-s", Serial, "shell", "input", "keyevent", "66" }));
        runner.Invocations.ShouldContain(i => i.Arguments.SequenceEqual(new[] { "-s", Serial, "shell", "input", "text", "Description" }));
        runner.Invocations.ShouldNotContain(i => i.Arguments.Contains("app_process"));
    }

    [Fact]
    public async Task SendTextAsync_TextWithCrLf_NormalizesToLineFeedAndStaysOnInputTextPath()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var result = await client.SendTextAsync(Serial, "Title\r\nDescription", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.ShouldContain(i => i.Arguments.SequenceEqual(new[] { "-s", Serial, "shell", "input", "keyevent", "66" }));
        runner.Invocations.ShouldNotContain(i => i.Arguments.Contains("app_process"));
    }

    [Fact]
    public async Task SendTextAsync_NonAsciiText_DeploysDexRunsHelperAndPastes()
    {
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("sha256sum"), new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "No such file or directory" });
        runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });
        runner.When(args => args.Contains("app_process"), new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "OK 6" });
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var result = await client.SendTextAsync(Serial, "Atomík", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.ShouldContain(i => i.Arguments.Contains("sha256sum"));
        runner.Invocations.ShouldContain(i => i.Arguments.Contains("push"));
        runner.Invocations.ShouldContain(i => i.Arguments.Contains("app_process"));
        runner.Invocations.ShouldContain(i => i.Arguments.SequenceEqual(new[] { "-s", Serial, "shell", "input", "keyevent", "279" }));
        // Exactly stat, push, the helper run and the paste keyevent -- "input text" is never reached.
        runner.Invocations.Count.ShouldBe(4);
    }

    [Fact]
    public async Task SendTextAsync_NonAsciiText_RunsHelperWithBase64EncodedUtf8Argument()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "OK 6" });
        var expectedBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("Atomík"));

        var result = await client.SendTextAsync(Serial, "Atomík", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.ShouldContain(i => i.Arguments.SequenceEqual(new[]
        {
            "-s", Serial, "shell", "CLASSPATH=/data/local/tmp/asf-clip.dex", "app_process", "/system/bin", "asf.Clip", expectedBase64,
        }));
    }

    [Fact]
    public async Task SendTextAsync_NonAsciiTextWithLoneCarriageReturn_NormalizesBeforeBase64Encoding()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "OK 13" });
        var expectedBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("Café\nline two"));

        var result = await client.SendTextAsync(Serial, "Café\rline two", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.ShouldContain(i => i.Arguments.Contains(expectedBase64));
    }

    [Fact]
    public async Task SendTextAsync_NonAsciiTextCalledTwiceOnSameSerial_OnlyChecksAndDeploysTheDexOnce()
    {
        // "push once per serial per process" (docs/plan/10, F2): the first call checks the device and
        // pushes if needed; later calls on the same serial trust that without asking the device again.
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("sha256sum"), new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "No such file or directory" });
        runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });
        runner.When(args => args.Contains("app_process"), new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "OK 6" });
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var first = await client.SendTextAsync(Serial, "Atomík", CancellationToken.None);
        var second = await client.SendTextAsync(Serial, "Café", CancellationToken.None);

        first.IsSuccess.ShouldBeTrue();
        second.IsSuccess.ShouldBeTrue();
        runner.Invocations.Count(i => i.Arguments.Contains("sha256sum")).ShouldBe(1);
        runner.Invocations.Count(i => i.Arguments.Contains("push")).ShouldBe(1);
        runner.Invocations.Count(i => i.Arguments.Contains("app_process")).ShouldBe(2);
    }

    [Fact]
    public async Task SendTextAsync_NonAsciiText_RemoteDexSameSha256_SkipsPush()
    {
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("sha256sum"), new FakeProcessRunner.ScriptedResponse
        {
            ExitCode = 0,
            StdOut = AdbClient.HelperDexSha256ForTests + "  /data/local/tmp/asf-clip.dex\n",
        });
        runner.When(args => args.Contains("app_process"), new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "OK 6" });
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var result = await client.SendTextAsync(Serial, "Atomík", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.ShouldNotContain(i => i.Arguments.Contains("push"));
    }

    [Fact]
    public async Task SendTextAsync_NonAsciiText_RemoteDexSameSizeButDifferentContent_RePushes()
    {
        // A size check missed an older helper of identical size; the hash does not (a stale dex lacking asf.Dump
        // made app_process abort with ClassNotFoundException on the Pixel 11, 2026-09-23).
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("sha256sum"), new FakeProcessRunner.ScriptedResponse
        {
            ExitCode = 0,
            StdOut = new string('0', 64) + "  /data/local/tmp/asf-clip.dex\n",
        });
        runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });
        runner.When(args => args.Contains("app_process"), new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = "OK 6" });
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        var result = await client.SendTextAsync(Serial, "Atomík", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.ShouldContain(i => i.Arguments.Contains("push"));
    }

    [Fact]
    public async Task SendTextAsync_NonAsciiText_DexPushFails_ReturnsUnsupportedTextWithoutRunningHelper()
    {
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("sha256sum"), new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "No such file or directory" });
        runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "adb: error: failed to copy" });

        var result = await client.SendTextAsync(Serial, "Atomík", CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.UnsupportedText);
        runner.Invocations.ShouldNotContain(i => i.Arguments.Contains("app_process"));
    }

    [Fact]
    public async Task SendTextAsync_NonAsciiText_HelperRunFails_ReturnsUnsupportedTextWithoutPasting()
    {
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("sha256sum"), new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "No such file or directory" });
        runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });
        runner.When(args => args.Contains("app_process"), new FakeProcessRunner.ScriptedResponse
        {
            ExitCode = 1,
            StdErr = "ERROR: java.lang.NoSuchMethodError: IClipboard.setPrimaryClip was not found",
        });

        var result = await client.SendTextAsync(Serial, "Atomík", CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.UnsupportedText);
        result.Error.Message.ShouldContain("setPrimaryClip");
        runner.Invocations.ShouldNotContain(i => i.Arguments.Contains("keyevent"));
    }

    [Fact]
    public async Task SendTextAsync_NonAsciiText_HelperExitsZeroButStdOutIsNotOk_ReturnsUnsupportedTextWithoutPasting()
    {
        // Belt-and-braces: app_process can exit 0 even when Clip.main's own System.exit(1) races with
        // how app_process reports it on some builds, so success is gated on stdout, not just exit code.
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("sha256sum"), new FakeProcessRunner.ScriptedResponse { ExitCode = 1, StdErr = "No such file or directory" });
        runner.When(["-s", Serial, "push"], new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });
        runner.When(args => args.Contains("app_process"), new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = string.Empty });

        var result = await client.SendTextAsync(Serial, "Atomík", CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.UnsupportedText);
        runner.Invocations.ShouldNotContain(i => i.Arguments.Contains("keyevent"));
    }

    [Fact]
    public void HelperDex_EmbeddedResource_HasDexMagicAndMatchesTheCommittedSha256()
    {
        // Keep this hash in sync with src/AtomikSocialFlow.Infrastructure.Adb/Resources/asf-clip.dex.sha256:
        // run tools/build-android-helper.ps1 after changing tools/android-helper/src/asf/Clip.java, then
        // update both the sidecar file (the script does this) and this constant.
        const string ExpectedSha256 = "a0031ec78ef16eb210fead84a109e85775f68b20adc81b4c92a9f27f50acbd53";

        var assembly = typeof(AdbClient).Assembly;
        using var stream = assembly.GetManifestResourceStream("AtomikSocialFlow.Infrastructure.Adb.Resources.asf-clip.dex");
        stream.ShouldNotBeNull();
        using var buffer = new MemoryStream();
        stream!.CopyTo(buffer);
        var bytes = buffer.ToArray();

        bytes.Length.ShouldBeGreaterThan(0);
        Encoding.ASCII.GetString(bytes, 0, 4).ShouldBe("dex\n");
        Convert.ToHexStringLower(SHA256.HashData(bytes)).ShouldBe(ExpectedSha256);
        AdbClient.HelperDexSizeBytesForTests.ShouldBe(bytes.LongLength);
    }

    private const string YouTube = "com.google.android.youtube";
    private const string YouTubeResolveOutput = "priority=0 preferredOrder=0 match=0x108000 specificIndex=-1 isDefault=true\ncom.google.android.youtube/.app.honeycomb.Shell$HomeActivity\n";

    private static (AdbClient Client, FakeProcessRunner Runner) CreateLaunchClient(string resolveOutput, int resolveExitCode = 0, string resolveStdErr = "", string startOutput = "Starting: Intent { }\n")
    {
        var (client, runner, _) = CreateClient();
        runner.When(args => args.Contains("resolve-activity"), new FakeProcessRunner.ScriptedResponse { ExitCode = resolveExitCode, StdOut = resolveOutput, StdErr = resolveStdErr });
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0, StdOut = startOutput });
        return (client, runner);
    }

    [Fact]
    public async Task LaunchActivityAsync_PackageMarker_ResolvesTheLauncherActivityThenAmStartsItWithoutMonkey()
    {
        var (client, runner) = CreateLaunchClient(YouTubeResolveOutput);

        var result = await client.LaunchActivityAsync(Serial, AndroidIntent.LaunchPackage(YouTube), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        runner.Invocations.Count.ShouldBe(2);
        runner.Invocations[0].Arguments.ShouldBe(
            ["-s", Serial, "shell", "cmd", "package", "resolve-activity", "--brief", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER", YouTube]);
        // The '$' of the inner class must reach `am` literally, so the renderer single-quotes the component.
        runner.Invocations[1].Arguments.ShouldBe(
        [
            "-s", Serial, "shell", "am", "start", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER",
            "-f", "0x10200000", "-n", "'com.google.android.youtube/.app.honeycomb.Shell$HomeActivity'",
        ]);
        runner.Invocations.ShouldNotContain(i => i.Arguments.Contains("monkey"));
    }

    [Fact]
    public async Task LaunchActivityAsync_PackageMarker_AppAlreadyOpen_IsSuccess()
    {
        var (client, _) = CreateLaunchClient(YouTubeResolveOutput, startOutput: "Warning: Activity not started, its current task has been brought to the front\n");

        var result = await client.LaunchActivityAsync(Serial, AndroidIntent.LaunchPackage(YouTube), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("No activity found\n", 0)]
    [InlineData("", 0)]
    [InlineData("priority=0 isDefault=true\n", 0)]
    [InlineData("priority=0 isDefault=true\ncom.other.app/.Main\n", 0)]
    [InlineData("priority=0 isDefault=true\ncom.google.android.youtube/bad class;reboot\n", 0)]
    [InlineData("priority=0 isDefault=true\ncom.google.android.youtube/\n", 0)]
    [InlineData("priority=0 isDefault=true\ncom.google.android.youtube.evil/.Main\n", 0)]
    [InlineData(YouTubeResolveOutput, 1)]
    public async Task LaunchActivityAsync_PackageMarker_UnresolvableComponent_FailsWithCommandFailedAndNeverStarts(string output, int exitCode)
    {
        var (client, runner) = CreateLaunchClient(output, exitCode);

        var result = await client.LaunchActivityAsync(Serial, AndroidIntent.LaunchPackage(YouTube), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.CommandFailed);
        result.Error.Message.ShouldContain(YouTube);
        runner.Invocations.Count.ShouldBe(1);
    }

    [Fact]
    public async Task LaunchActivityAsync_PackageMarker_ResolveFailsWithDeviceLost_MapsTheKnownError()
    {
        var (client, runner) = CreateLaunchClient(string.Empty, 1, "error: device 'ABCDEF01234567' not found");

        var result = await client.LaunchActivityAsync(Serial, AndroidIntent.LaunchPackage(YouTube), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldNotBe(AdbErrorCodes.CommandFailed);
        runner.Invocations.Count.ShouldBe(1);
    }

    [Fact]
    public async Task LaunchActivityAsync_ComponentWithDollarSign_QuotesComponentForShell()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        await client.LaunchActivityAsync(
            Serial,
            new AndroidIntent(Component: "com.google.android.youtube/.app.honeycomb.Shell$HomeActivity"),
            CancellationToken.None);

        var invocation = runner.Invocations.Single();
        invocation.Arguments.ShouldContain("'com.google.android.youtube/.app.honeycomb.Shell$HomeActivity'");
    }

    [Fact]
    public async Task LaunchActivityAsync_ShareVideoIntent_RendersSendActionMimeStreamAndGrantFlag()
    {
        // docs/plan/09 §1 X1: how TikTok and Instagram open their editor on the transferred clip.
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        await client.LaunchActivityAsync(
            Serial,
            AndroidIntent.ShareVideo("com.instagram.android/com.instagram.share.handleractivity.ReelShareHandlerActivity", "content://media/external/video/media/1000028976"),
            CancellationToken.None);

        var arguments = runner.Invocations.Single().Arguments;
        var rendered = string.Join(" ", arguments);
        rendered.ShouldContain("-a android.intent.action.SEND");
        rendered.ShouldContain("-t video/mp4");
        rendered.ShouldContain("--eu android.intent.extra.STREAM content://media/external/video/media/1000028976");
        rendered.ShouldContain("--grant-read-uri-permission");
        rendered.ShouldContain("ReelShareHandlerActivity");
    }

    [Fact]
    public async Task CaptureRawScreenshotAsync_RgbaWith16ByteHeader_ExposesPixels()
    {
        var (client, runner, _) = CreateClient();
        var bytes = new byte[16 + (2 * 2 * 4)];
        BitConverter.GetBytes(2).CopyTo(bytes, 0);
        BitConverter.GetBytes(2).CopyTo(bytes, 4);
        BitConverter.GetBytes(1).CopyTo(bytes, 8);
        BitConverter.GetBytes(0).CopyTo(bytes, 12);
        // pixel (1,0) = (241,241,241), the rest black
        bytes[16 + 4] = 241;
        bytes[16 + 5] = 241;
        bytes[16 + 6] = 241;
        bytes[16 + 7] = 255;
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0, BinaryStdOut = bytes });

        var result = await client.CaptureRawScreenshotAsync(Serial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        result.Value.Width.ShouldBe(2);
        result.Value.Height.ShouldBe(2);
        result.Value.GetPixel(1, 0).ShouldBe(new RgbPixel(241, 241, 241));
        result.Value.GetPixel(0, 0).ShouldBe(new RgbPixel(0, 0, 0));
        result.Value.GetPixel(2, 0).ShouldBeNull();
        runner.Invocations.Single().Arguments.ShouldNotContain("-p");
    }

    [Fact]
    public void ParseRawScreencap_12ByteHeaderAccepted_WrongFormatOrSizeRejected()
    {
        var ok = new byte[12 + 4];
        BitConverter.GetBytes(1).CopyTo(ok, 0);
        BitConverter.GetBytes(1).CopyTo(ok, 4);
        BitConverter.GetBytes(1).CopyTo(ok, 8);
        AdbClient.ParseRawScreencap(ok).IsSuccess.ShouldBeTrue();

        var wrongFormat = (byte[])ok.Clone();
        BitConverter.GetBytes(5).CopyTo(wrongFormat, 8);
        AdbClient.ParseRawScreencap(wrongFormat).Error.Code.ShouldBe(AdbErrorCodes.ParseError);

        AdbClient.ParseRawScreencap(new byte[12 + 3]).Error.Code.ShouldBe(AdbErrorCodes.ParseError);
    }

    [Fact]
    public async Task PressKeyCombinationAsync_SendsAllKeyCodes()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse { ExitCode = 0 });

        await client.PressKeyCombinationAsync(Serial, [AndroidKey.CtrlLeft, AndroidKey.A], CancellationToken.None);

        var invocation = runner.Invocations.Single();
        invocation.Arguments.ShouldBe(["-s", Serial, "shell", "input", "keycombination", "113", "29"]);
    }

    [Fact]
    public async Task GetDeviceInfoAsync_Success_ParsesGetpropOutput()
    {
        var (client, runner, _) = CreateClient();
        runner.When(_ => true, new FakeProcessRunner.ScriptedResponse
        {
            ExitCode = 0,
            StdOut = "[ro.product.model]: [Pixel 8]\n[ro.product.manufacturer]: [Google]\n[ro.build.version.release]: [17]\n[ro.build.version.sdk]: [37]\n",
        });

        var result = await client.GetDeviceInfoAsync(Serial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Model.ShouldBe("Pixel 8");
        result.Value.SdkLevel.ShouldBe(37);
        result.Value.State.ShouldBe(DeviceState.Device);
    }

    [Fact]
    public async Task TrackDevicesAsync_TrackDevicesProcessFailsImmediately_FallsBackToPolling()
    {
        var (client, runner, clock) = CreateClient();
        runner.When(["track-devices"], new FakeProcessRunner.ScriptedResponse { ExitCode = 1 });
        runner.When(["devices", "-l"], new FakeProcessRunner.ScriptedResponse
        {
            ExitCode = 0,
            StdOut = "List of devices attached\nABCDEF01234567 device transport_id:1\n",
        });

        var results = new List<IReadOnlyList<AdbDevice>>();
        await foreach (var devices in client.TrackDevicesAsync(CancellationToken.None))
        {
            results.Add(devices);
            break;
        }

        results.Count.ShouldBeGreaterThanOrEqualTo(1);
        results[0][0].Serial.ShouldBe(Serial);
    }

    [Fact]
    public async Task TrackDevicesAsync_RealWindowsStreamWithTabsAndCrLf_ParsesEveryFrame()
    {
        // Captured from `adb track-devices` on Windows (platform-tools 36): a TAB between serial and
        // state, CRLF line endings, and a length header ("002c" = 44) that counts LF-only bytes, so
        // it is 2 short of the 46 characters actually received.
        var (client, runner, _) = CreateClient();
        runner.When(["track-devices"], new FakeProcessRunner.ScriptedResponse
        {
            ExitCode = 0,
            Chunks =
            [
                "002cABCDEF01234567\tdevice\r\nemulator-5562\toffline\r\n",
                "0016ABCDEF01234567\tdevice\r\n",
            ],
        });

        var results = new List<IReadOnlyList<AdbDevice>>();
        await foreach (var devices in client.TrackDevicesAsync(CancellationToken.None))
        {
            results.Add(devices);
        }

        results.Count.ShouldBe(2);
        results[0].Count.ShouldBe(2);
        results[0][0].Serial.ShouldBe(Serial);
        results[0][0].State.ShouldBe(DeviceState.Device);
        results[0][1].Serial.ShouldBe("emulator-5562");
        results[0][1].State.ShouldBe(DeviceState.Offline);
        results[1].Count.ShouldBe(1);
        results[1][0].Serial.ShouldBe(Serial);
        runner.Invocations.ShouldAllBe(i => i.Arguments[0] == "track-devices");
    }

    private static byte[] BuildMinimalPng(int width, int height)
    {
        var bytes = new byte[33];
        bytes[0] = 0x89;
        bytes[1] = 0x50;
        bytes[2] = 0x4E;
        bytes[3] = 0x47;
        bytes[4] = 0x0D;
        bytes[5] = 0x0A;
        bytes[6] = 0x1A;
        bytes[7] = 0x0A;
        bytes[12] = (byte)'I';
        bytes[13] = (byte)'H';
        bytes[14] = (byte)'D';
        bytes[15] = (byte)'R';
        bytes[16] = (byte)(width >> 24);
        bytes[17] = (byte)(width >> 16);
        bytes[18] = (byte)(width >> 8);
        bytes[19] = (byte)width;
        bytes[20] = (byte)(height >> 24);
        bytes[21] = (byte)(height >> 16);
        bytes[22] = (byte)(height >> 8);
        bytes[23] = (byte)height;
        return bytes;
    }

    /// <summary>An <see cref="Execution.IAdbProcessRunner" /> that returns a different scripted UI-dump
    /// stdout on each successive call (FakeProcessRunner's prefix scripts are static per registration,
    /// which cannot express "fail twice, then succeed").</summary>
    private sealed class SynchronousProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }

    private sealed class DynamicUiDumpRunner(Queue<string> responses) : Execution.IAdbProcessRunner
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];

        Task<Execution.ProcessResult> Execution.IAdbProcessRunner.RunAsync(
            string adbPath, IReadOnlyList<string> arguments, TimeSpan timeout, Stream? stdoutSink, Action<string>? onStdOutChunk, CancellationToken cancellationToken)
        {
            Calls.Add(arguments);
            var stdOut = responses.Count > 0 ? responses.Dequeue() : string.Empty;
            return Task.FromResult(new Execution.ProcessResult(0, stdOut, string.Empty, TimeSpan.Zero, false, false));
        }
    }
}
