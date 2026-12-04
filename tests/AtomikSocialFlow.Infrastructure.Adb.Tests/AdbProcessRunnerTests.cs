using System.Diagnostics;
using System.Text;
using AtomikSocialFlow.Infrastructure.Adb.Execution;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

/// <summary>Exercises the real <see cref="AdbProcessRunner" /> against <c>cmd.exe</c> (always present on
/// the Windows CI runner and on developer machines) instead of <c>adb.exe</c>, since these tests probe
/// generic process-execution behaviour (capture, timeout-kill, cancellation-kill), not device commands.</summary>
public sealed class AdbProcessRunnerTests
{
    private static readonly string _cmdExe = Environment.ExpandEnvironmentVariables(@"%WINDIR%\system32\cmd.exe");

    private static AdbProcessRunner CreateRunner() => new(NullLogger<AdbProcessRunner>.Instance);

    [Fact]
    public async Task RunAsync_SuccessfulCommand_CapturesStdOutAndExitCode()
    {
        var runner = CreateRunner();

        var result = await runner.RunAsync(_cmdExe, ["/c", "echo hello"], TimeSpan.FromSeconds(10), null, null, CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        result.ExitCode.ShouldBe(0);
        result.StdOut.ShouldContain("hello");
        result.TimedOut.ShouldBeFalse();
        result.Cancelled.ShouldBeFalse();
    }

    [Fact]
    public async Task RunAsync_NonZeroExit_ReturnsThatExitCode()
    {
        var runner = CreateRunner();

        var result = await runner.RunAsync(_cmdExe, ["/c", "exit 3"], TimeSpan.FromSeconds(10), null, null, CancellationToken.None);

        result.ExitCode.ShouldBe(3);
        result.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task RunAsync_StdErrOutput_IsCaptured()
    {
        var runner = CreateRunner();

        var result = await runner.RunAsync(_cmdExe, ["/c", "echo oops 1>&2"], TimeSpan.FromSeconds(10), null, null, CancellationToken.None);

        result.StdErr.ShouldContain("oops");
    }

    [Fact]
    public async Task RunAsync_OnStdOutChunk_ReceivesLiveOutput()
    {
        var runner = CreateRunner();
        var chunks = new List<string>();

        await runner.RunAsync(_cmdExe, ["/c", "echo one&&echo two"], TimeSpan.FromSeconds(10), null, chunks.Add, CancellationToken.None);

        var combined = string.Concat(chunks);
        combined.ShouldContain("one");
        combined.ShouldContain("two");
    }

    [Fact]
    public async Task RunAsync_BinarySink_ReceivesRawStdOutBytes()
    {
        var runner = CreateRunner();
        using var sink = new MemoryStream();

        await runner.RunAsync(_cmdExe, ["/c", "echo hello"], TimeSpan.FromSeconds(10), sink, null, CancellationToken.None);

        Encoding.UTF8.GetString(sink.ToArray()).ShouldContain("hello");
    }

    [Fact]
    public async Task RunAsync_Timeout_KillsProcessTreeAndReturnsTimedOut()
    {
        var runner = CreateRunner();
        var stopwatch = Stopwatch.StartNew();

        var result = await runner.RunAsync(
            _cmdExe, ["/c", "ping -n 30 127.0.0.1 >nul"], TimeSpan.FromMilliseconds(300), null, null, CancellationToken.None);

        stopwatch.Stop();
        result.TimedOut.ShouldBeTrue();
        result.Cancelled.ShouldBeFalse();
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task RunAsync_Cancellation_KillsProcessTreeAndReturnsCancelled()
    {
        var runner = CreateRunner();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var stopwatch = Stopwatch.StartNew();

        var result = await runner.RunAsync(
            _cmdExe, ["/c", "ping -n 30 127.0.0.1 >nul"], TimeSpan.FromSeconds(60), null, null, cts.Token);

        stopwatch.Stop();
        result.Cancelled.ShouldBeTrue();
        result.TimedOut.ShouldBeFalse();
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task RunAsync_ExecutableDoesNotExist_ReturnsFailureWithoutThrowing()
    {
        var runner = CreateRunner();

        var result = await runner.RunAsync(
            "definitely-not-a-real-executable-xyz.exe", ["--version"], TimeSpan.FromSeconds(5), null, null, CancellationToken.None);

        result.ExitCode.ShouldNotBe(0);
        result.TimedOut.ShouldBeFalse();
        result.Cancelled.ShouldBeFalse();
        result.StdErr.ShouldNotBeEmpty();
    }

    // Now that the file log runs at Debug by default (docs/diagnostics.md), this line ("Running adb
    // {Arguments}") reaches disk on every run. "adb shell input text <chunk>" carries whatever the
    // user typed verbatim (a Short's title/description, a search query, ...) as its last argument;
    // it must never be persisted, redacted regardless of what SensitiveDataRedactionEnricher does
    // since the whole argument list is logged as one joined string, not separate properties.
    [Fact]
    public void FormatArgumentsForLogging_InputTextCommand_RedactsTypedChunk()
    {
        string[] arguments = ["-s", "emulator-5554", "shell", "input", "text", "My%sSecret%sTitle"];

        var formatted = AdbProcessRunner.FormatArgumentsForLogging(arguments);

        formatted.ShouldBe("-s emulator-5554 shell input text <redacted>");
    }

    [Fact]
    public void FormatArgumentsForLogging_NonTextCommand_IsLoggedUnchanged()
    {
        string[] arguments = ["-s", "emulator-5554", "shell", "am", "start", "-n", "com.google.android.youtube/.HomeActivity"];

        var formatted = AdbProcessRunner.FormatArgumentsForLogging(arguments);

        formatted.ShouldBe(string.Join(' ', arguments));
    }

    [Fact]
    public void FormatArgumentsForLogging_ClipboardHelperRun_RedactsTheBase64Text()
    {
        // The clipboard helper's argument is the typed text, base64-encoded: as private as an "input text" chunk.
        string[] arguments = ["-s", "0123456789ABCD", "shell", "CLASSPATH=/data/local/tmp/asf-clip.dex", "app_process", "/system/bin", "asf.Clip", "RGFWaW5jaQ=="];

        var formatted = AdbProcessRunner.FormatArgumentsForLogging(arguments);

        formatted.ShouldBe("-s 0123456789ABCD shell CLASSPATH=/data/local/tmp/asf-clip.dex app_process /system/bin asf.Clip <redacted>");
    }

    [Fact]
    public void KillOnCloseJob_Disposed_KillsTheProcessesAssignedToIt()
    {
        // The app's `adb track-devices` outlived every window close (found 2026-09-23: an orphan from the UI test's app
        // kept a shell pipeline open). Processes in this job die when its handle closes, which the OS also does when
        // the app exits or crashes.
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Job objects are Windows-only.");
            return;
        }

        using var child = Process.Start(new ProcessStartInfo("ping", ["-n", "30", "127.0.0.1"]) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        var job = new KillOnCloseJob();
        job.TryAssign(child).ShouldBeTrue();

        job.Dispose();

        child.WaitForExit(5000).ShouldBeTrue("the child should be killed when the job's handle closes");
    }

    [Fact]
    public void FormatArgumentsForLogging_InputTextWithNoChunkFollowing_IsLoggedUnchanged()
    {
        string[] arguments = ["-s", "emulator-5554", "shell", "input", "text"];

        var formatted = AdbProcessRunner.FormatArgumentsForLogging(arguments);

        formatted.ShouldBe(string.Join(' ', arguments));
    }
}
