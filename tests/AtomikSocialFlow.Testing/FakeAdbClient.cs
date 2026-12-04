using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Testing;

/// <summary>One call recorded by <see cref="FakeAdbClient" />, in call order. <see cref="Detail" /> is a
/// human-readable rendering of the call's argument (e.g. a tapped point, typed text, pressed key), used
/// by tests that assert ordering across different kinds of calls (AC-Y8, "zero taps" assertions).</summary>
public sealed record AdbCallRecord(string Operation, string Detail);

/// <summary>
/// An in-memory <see cref="IAdbClient" /> for fixture-driven Android automation tests. Every dump
/// returned by <see cref="DumpUiHierarchyAsync" /> comes from a queue the test fills with
/// <see cref="EnqueueHierarchy" /> (or <see cref="EnqueueUiNotIdle" /> to simulate the
/// "could not get idle state" retry path). All calls are recorded in <see cref="CallLog" /> in order,
/// and any operation can be made to fail via <see cref="FailNext" />.
/// </summary>
public sealed class FakeAdbClient : IAdbClient
{
    private readonly Queue<object> _hierarchyQueue = new();
    private readonly Queue<string> _activityQueue = new();
    private readonly Dictionary<string, Queue<Error>> _failures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<int, Error>> _failuresByOccurrence = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _callCounts = new(StringComparer.Ordinal);

    /// <summary>The serial every call reports back, regardless of the <c>serial</c> argument passed in.</summary>
    public string Serial { get; set; } = "ABCDEF01234567";

    /// <summary>Every call made so far, in order.</summary>
    public List<AdbCallRecord> CallLog { get; } = [];

    /// <summary>Points passed to <see cref="SendTapAsync" />, in order.</summary>
    public List<UiPoint> Taps { get; } = [];

    /// <summary>(start, end) pairs passed to <see cref="SendSwipeAsync" />, in order.</summary>
    public List<(UiPoint Start, UiPoint End)> Swipes { get; } = [];

    /// <summary>Text passed to <see cref="SendTextAsync" />, in order.</summary>
    public List<string> TypedText { get; } = [];

    /// <summary>Keys passed to <see cref="PressKeyAsync" />, in order.</summary>
    public List<AndroidKey> PressedKeys { get; } = [];

    /// <summary>Key combinations passed to <see cref="PressKeyCombinationAsync" />, in order.</summary>
    public List<IReadOnlyList<AndroidKey>> PressedKeyCombinations { get; } = [];

    /// <summary>Intents passed to <see cref="LaunchActivityAsync" />, in order.</summary>
    public List<AndroidIntent> LaunchedIntents { get; } = [];

    /// <summary>The value <see cref="GetCurrentActivityAsync" /> returns; update between steps to
    /// simulate the app navigating.</summary>
    public string CurrentActivity { get; set; } = string.Empty;

    /// <summary>When set, answers <see cref="ExecuteShellAsync" /> instead of the default empty success.</summary>
    public Func<ShellCommand, ShellResult>? ShellResponder { get; set; }

    /// <summary>Devices returned by <see cref="ListDevicesAsync" />.</summary>
    public IReadOnlyList<AdbDevice> Devices { get; set; } = [];

    /// <summary>Adds a hierarchy to the queue consumed by <see cref="DumpUiHierarchyAsync" />.</summary>
    public void EnqueueHierarchy(UiHierarchy hierarchy) => _hierarchyQueue.Enqueue(hierarchy);

    /// <summary>Makes the next <paramref name="times" /> calls to <see cref="DumpUiHierarchyAsync" />
    /// fail with <see cref="AdbErrorCodes.UiNotIdle" />, simulating a video preview still animating.</summary>
    public void EnqueueUiNotIdle(int times)
    {
        for (var i = 0; i < times; i++)
        {
            _hierarchyQueue.Enqueue(new Error(AdbErrorCodes.UiNotIdle, "could not get idle state."));
        }
    }

    /// <summary>Makes the next call to <paramref name="operation" /> (matched by method name, e.g.
    /// <c>nameof(SendTapAsync)</c>) fail with <paramref name="error" />. Queued per-operation, so
    /// several failures can be scheduled for the same operation across calls.</summary>
    public void FailNext(string operation, Error error)
    {
        if (!_failures.TryGetValue(operation, out var queue))
        {
            queue = new Queue<Error>();
            _failures[operation] = queue;
        }

        queue.Enqueue(error);
    }

    /// <summary>Makes only the <paramref name="occurrence" />-th (1-based) call to <paramref name="operation" />
    /// (counting calls to that operation only) fail with <paramref name="error" />; every other call to it
    /// succeeds normally. Unlike <see cref="FailNext" />, this lets a test make a later call fail while an
    /// earlier call to the same operation succeeds (e.g. the caption's <c>SendTextAsync</c> succeeding while
    /// the description's fails).</summary>
    public void FailAtOccurrence(string operation, int occurrence, Error error)
    {
        if (!_failuresByOccurrence.TryGetValue(operation, out var map))
        {
            map = [];
            _failuresByOccurrence[operation] = map;
        }

        map[occurrence] = error;
    }

    private bool TryTakeFailure(string operation, out Error error)
    {
        var occurrence = _callCounts.TryGetValue(operation, out var count) ? count + 1 : 1;
        _callCounts[operation] = occurrence;

        if (_failuresByOccurrence.TryGetValue(operation, out var occurrenceMap) && occurrenceMap.TryGetValue(occurrence, out var occurrenceError))
        {
            error = occurrenceError;
            return true;
        }

        if (_failures.TryGetValue(operation, out var queue) && queue.Count > 0)
        {
            error = queue.Dequeue();
            return true;
        }

        error = default;
        return false;
    }

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<AdbDevice>>> ListDevicesAsync(CancellationToken cancellationToken)
    {
        CallLog.Add(new AdbCallRecord(nameof(ListDevicesAsync), string.Empty));
        return Task.FromResult(TryTakeFailure(nameof(ListDevicesAsync), out var error)
            ? Result<IReadOnlyList<AdbDevice>>.Failure(error)
            : Result<IReadOnlyList<AdbDevice>>.Success(Devices));
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<IReadOnlyList<AdbDevice>> TrackDevicesAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        CallLog.Add(new AdbCallRecord(nameof(TrackDevicesAsync), string.Empty));
        yield return Devices;
        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<Result<DeviceInfo>> GetDeviceInfoAsync(string serial, CancellationToken cancellationToken)
    {
        CallLog.Add(new AdbCallRecord(nameof(GetDeviceInfoAsync), serial));
        return Task.FromResult(TryTakeFailure(nameof(GetDeviceInfoAsync), out var error)
            ? Result<DeviceInfo>.Failure(error)
            : Result<DeviceInfo>.Success(new DeviceInfo(serial, "Pixel 8", "Google", "17", 37, DeviceState.Device, "1")));
    }

    /// <inheritdoc />
    public Task<Result<ShellResult>> ExecuteShellAsync(string serial, ShellCommand command, AdbOptions? options, CancellationToken cancellationToken)
    {
        CallLog.Add(new AdbCallRecord(nameof(ExecuteShellAsync), command.ToString()));
        if (TryTakeFailure(nameof(ExecuteShellAsync), out var error))
        {
            return Task.FromResult(Result<ShellResult>.Failure(error));
        }

        var result = ShellResponder?.Invoke(command) ?? new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        return Task.FromResult(Result<ShellResult>.Success(result));
    }

    /// <inheritdoc />
    public Task<Result<PushResult>> PushFileAsync(
        string serial, string localPath, string remotePath, IProgress<TransferProgress>? progress, AdbOptions? options, CancellationToken cancellationToken)
    {
        CallLog.Add(new AdbCallRecord(nameof(PushFileAsync), remotePath));
        return Task.FromResult(TryTakeFailure(nameof(PushFileAsync), out var error)
            ? Result<PushResult>.Failure(error)
            : Result<PushResult>.Success(new PushResult(remotePath, 0, TimeSpan.Zero)));
    }

    /// <inheritdoc />
    public Task<Result> PullFileAsync(string serial, string remotePath, string localPath, AdbOptions? options, CancellationToken cancellationToken)
    {
        CallLog.Add(new AdbCallRecord(nameof(PullFileAsync), remotePath));
        return Task.FromResult(TryTakeFailure(nameof(PullFileAsync), out var error) ? Result.Failure(error) : Result.Success());
    }

    /// <inheritdoc />
    public Task<Result> LaunchActivityAsync(string serial, AndroidIntent intent, CancellationToken cancellationToken)
    {
        LaunchedIntents.Add(intent);
        CallLog.Add(new AdbCallRecord(nameof(LaunchActivityAsync), intent.Component ?? intent.Action ?? string.Empty));
        return Task.FromResult(TryTakeFailure(nameof(LaunchActivityAsync), out var error) ? Result.Failure(error) : Result.Success());
    }

    /// <summary>What <see cref="CaptureRawScreenshotAsync" /> returns; null makes it fail with <c>Adb.NoScreenshot</c>.
    /// Build one with <see cref="SolidRawScreenshot" /> or <see cref="RawScreenshotWithPixels" />.</summary>
    public RawScreenshot? RawScreenshot { get; set; }

    /// <summary>A uniform <paramref name="width" />x<paramref name="height" /> image of one colour.</summary>
    public static RawScreenshot SolidRawScreenshot(int width, int height, RgbPixel colour)
    {
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = colour.R;
            rgba[i + 1] = colour.G;
            rgba[i + 2] = colour.B;
            rgba[i + 3] = 255;
        }

        return new RawScreenshot(width, height, rgba);
    }

    /// <summary>A uniform image with the given pixels overridden.</summary>
    public static RawScreenshot RawScreenshotWithPixels(int width, int height, RgbPixel background, params IReadOnlyList<(UiPoint Point, RgbPixel Colour)> pixels)
    {
        var image = SolidRawScreenshot(width, height, background);
        var rgba = image.Rgba.ToArray();
        foreach (var (point, colour) in pixels)
        {
            var offset = ((point.Y * width) + point.X) * 4;
            rgba[offset] = colour.R;
            rgba[offset + 1] = colour.G;
            rgba[offset + 2] = colour.B;
        }

        return new RawScreenshot(width, height, rgba);
    }

    /// <inheritdoc />
    public Task<Result<RawScreenshot>> CaptureRawScreenshotAsync(string serial, CancellationToken cancellationToken)
    {
        CallLog.Add(new AdbCallRecord(nameof(CaptureRawScreenshotAsync), string.Empty));
        if (TryTakeFailure(nameof(CaptureRawScreenshotAsync), out var error))
        {
            return Task.FromResult(Result<RawScreenshot>.Failure(error));
        }

        return Task.FromResult(RawScreenshot is { } shot
            ? Result<RawScreenshot>.Success(shot)
            : Result<RawScreenshot>.Failure(new Error("Adb.NoScreenshot", "FakeAdbClient.RawScreenshot is not set.")));
    }

    /// <inheritdoc />
    public Task<Result<Screenshot>> TakeScreenshotAsync(string serial, CancellationToken cancellationToken)
    {
        CallLog.Add(new AdbCallRecord(nameof(TakeScreenshotAsync), string.Empty));
        return Task.FromResult(TryTakeFailure(nameof(TakeScreenshotAsync), out var error)
            ? Result<Screenshot>.Failure(error)
            : Result<Screenshot>.Success(new Screenshot(ReadOnlyMemory<byte>.Empty, null, null)));
    }

    /// <inheritdoc />
    public Task<Result<UiHierarchy>> DumpUiHierarchyAsync(string serial, CancellationToken cancellationToken)
    {
        CallLog.Add(new AdbCallRecord(nameof(DumpUiHierarchyAsync), string.Empty));

        if (TryTakeFailure(nameof(DumpUiHierarchyAsync), out var explicitError))
        {
            return Task.FromResult(Result<UiHierarchy>.Failure(explicitError));
        }

        if (_hierarchyQueue.Count == 0)
        {
            return Task.FromResult(Result<UiHierarchy>.Failure(
                new Error("Fake.NoHierarchyQueued", "No UiHierarchy was queued for this call.")));
        }

        var next = _hierarchyQueue.Dequeue();
        return Task.FromResult(next switch
        {
            UiHierarchy hierarchy => Result<UiHierarchy>.Success(hierarchy),
            Error error => Result<UiHierarchy>.Failure(error),
            _ => Result<UiHierarchy>.Failure(new Error("Fake.BadQueueItem", "Unexpected queued item type.")),
        });
    }

    /// <summary>Answers the next <see cref="GetCurrentActivityAsync" /> calls with these activities, in
    /// order, before falling back to <see cref="CurrentActivity" />. Lets a scenario cross an activity
    /// boundary (e.g. a creator-mode sheet, then Home) — each screen detection reads the activity once,
    /// right after its hierarchy dump.</summary>
    public void EnqueueActivity(params IReadOnlyList<string> activities)
    {
        foreach (var activity in activities)
        {
            _activityQueue.Enqueue(activity);
        }
    }

    /// <inheritdoc />
    public Task<Result<string>> GetCurrentActivityAsync(string serial, CancellationToken cancellationToken)
    {
        var activity = _activityQueue.Count > 0 ? _activityQueue.Dequeue() : CurrentActivity;
        CallLog.Add(new AdbCallRecord(nameof(GetCurrentActivityAsync), activity));
        return Task.FromResult(TryTakeFailure(nameof(GetCurrentActivityAsync), out var error)
            ? Result<string>.Failure(error)
            : Result<string>.Success(activity));
    }

    /// <inheritdoc />
    public Task<Result> SendTapAsync(string serial, UiPoint point, CancellationToken cancellationToken)
    {
        Taps.Add(point);
        CallLog.Add(new AdbCallRecord(nameof(SendTapAsync), $"{point.X},{point.Y}"));
        return Task.FromResult(TryTakeFailure(nameof(SendTapAsync), out var error) ? Result.Failure(error) : Result.Success());
    }

    /// <inheritdoc />
    public Task<Result> SendSwipeAsync(string serial, UiPoint startPoint, UiPoint endPoint, TimeSpan duration, CancellationToken cancellationToken)
    {
        Swipes.Add((startPoint, endPoint));
        CallLog.Add(new AdbCallRecord(nameof(SendSwipeAsync), $"{startPoint.X},{startPoint.Y}->{endPoint.X},{endPoint.Y}"));
        return Task.FromResult(TryTakeFailure(nameof(SendSwipeAsync), out var error) ? Result.Failure(error) : Result.Success());
    }

    /// <inheritdoc />
    public Task<Result> SendTextAsync(string serial, string text, CancellationToken cancellationToken)
    {
        TypedText.Add(text);
        CallLog.Add(new AdbCallRecord(nameof(SendTextAsync), text));
        return Task.FromResult(TryTakeFailure(nameof(SendTextAsync), out var error) ? Result.Failure(error) : Result.Success());
    }

    /// <inheritdoc />
    public Task<Result> PressKeyAsync(string serial, AndroidKey key, CancellationToken cancellationToken)
    {
        PressedKeys.Add(key);
        CallLog.Add(new AdbCallRecord(nameof(PressKeyAsync), key.ToString()));
        return Task.FromResult(TryTakeFailure(nameof(PressKeyAsync), out var error) ? Result.Failure(error) : Result.Success());
    }

    /// <inheritdoc />
    public Task<Result> PressKeyCombinationAsync(string serial, IReadOnlyList<AndroidKey> keys, CancellationToken cancellationToken)
    {
        PressedKeyCombinations.Add(keys);
        CallLog.Add(new AdbCallRecord(nameof(PressKeyCombinationAsync), string.Join('+', keys)));
        return Task.FromResult(TryTakeFailure(nameof(PressKeyCombinationAsync), out var error) ? Result.Failure(error) : Result.Success());
    }
}
