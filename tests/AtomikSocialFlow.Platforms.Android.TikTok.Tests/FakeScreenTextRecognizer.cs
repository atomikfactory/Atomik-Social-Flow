using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

/// <summary>
/// An in-memory <see cref="IScreenTextRecognizer" /> for the OCR search-fallback tests: each call to
/// <see cref="RecognizeAsync" /> returns whatever was queued with <see cref="Enqueue" />/
/// <see cref="EnqueueFailure" />, in order — one queued result per row, regardless of the actual pixel
/// content of the screenshot passed in (real pixels only matter to
/// <c>WindowsOcrScreenTextRecognizerTests</c> in <c>AtomikSocialFlow.Infrastructure.Tests</c>, the one
/// test that exercises the real engine). Every call's <c>(region, maskRegions)</c> is recorded in
/// <see cref="Calls" /> so a test can assert the automation asked for the right text column and masked
/// the right icon.
/// </summary>
internal sealed class FakeScreenTextRecognizer : IScreenTextRecognizer
{
    private readonly Queue<Result<IReadOnlyList<RecognizedTextLine>>> _queue = new();

    /// <summary>Every <c>(region, maskRegions)</c> pair this fake was asked to recognize, in call order.</summary>
    public List<(UiBounds Region, IReadOnlyList<UiBounds> MaskRegions)> Calls { get; } = [];

    /// <summary>Queues a successful result: one <see cref="RecognizedTextLine" /> per <paramref name="lines" />
    /// entry, in order, with default (unused by the parser) bounds.</summary>
    public void Enqueue(params string[] lines) =>
        _queue.Enqueue(Result<IReadOnlyList<RecognizedTextLine>>.Success(
            lines.Select(text => new RecognizedTextLine(text, default)).ToList()));

    /// <summary>Queues a failed result.</summary>
    public void EnqueueFailure(Error error) => _queue.Enqueue(Result<IReadOnlyList<RecognizedTextLine>>.Failure(error));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<RecognizedTextLine>>> RecognizeAsync(
        RawScreenshot screenshot, UiBounds region, IReadOnlyList<UiBounds> maskRegions, CancellationToken cancellationToken)
    {
        Calls.Add((region, maskRegions));

        var next = _queue.Count > 0
            ? _queue.Dequeue()
            : Result<IReadOnlyList<RecognizedTextLine>>.Success((IReadOnlyList<RecognizedTextLine>)Array.Empty<RecognizedTextLine>());
        return Task.FromResult(next);
    }
}
