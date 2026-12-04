using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Infrastructure.Adb.Abstractions;

/// <summary>
/// Reads text out of a region of a <see cref="RawScreenshot" /> that the accessibility tree exposes no
/// text for at all (TikTok's sound-search results, survey T5 — the rows are Lynx-rendered bounded
/// boxes with real bounds but empty <c>text</c>/<c>content-desc</c> attributes). Implemented with
/// Windows' built-in offline OCR (<c>Windows.Media.Ocr</c>) in <c>AtomikSocialFlow.Infrastructure</c>
/// (<c>WindowsOcrScreenTextRecognizer</c>), registered by that project's <c>AddInfrastructure</c>.
/// <para>
/// This interface lives here, in <c>Infrastructure.Adb.Abstractions</c>, rather than in
/// <c>AtomikSocialFlow.Application</c>, purely because of what its signature is built from:
/// <see cref="RawScreenshot" /> and <see cref="UiBounds" /> are declared in this project, and
/// <c>Application</c> has no project reference to <c>Infrastructure.Adb</c> (dependencies point the
/// other way — <c>Infrastructure.Adb</c> depends on <c>Application</c>, not vice versa), so an
/// interface in <c>Application</c> could not even mention those types. Both consumers can already see
/// this project: <c>AtomikSocialFlow.Platforms.Android</c> (and so every
/// <c>Platforms.Android.&lt;Platform&gt;</c>, including TikTok) references
/// <c>Infrastructure.Adb</c> directly, and the Windows-only <c>AtomikSocialFlow.Infrastructure</c>
/// project already references it too — without either of those two projects needing to reference the
/// other, which matches docs/architecture.md §1's rule that nothing outside a
/// <c>Platforms.Android.&lt;Platform&gt;</c> project may depend on the WinUI/Windows-only
/// <c>Infrastructure</c> project, and nothing in <c>Infrastructure</c> may depend on
/// <c>Platforms.Android</c>.
/// </para>
/// </summary>
public interface IScreenTextRecognizer
{
    /// <summary>
    /// Recognizes text lines inside <paramref name="region" /> of <paramref name="screenshot" />, with
    /// every rectangle in <paramref name="maskRegions" /> filled with the region's own background
    /// colour (sampled from the region's edge) before recognition — so a small icon sitting inside the
    /// text column (e.g. a note glyph before a truncated title) does not OCR as a stray character.
    /// Lines are returned in the engine's own reading order (top to bottom for a left-to-right script);
    /// <see cref="RecognizedTextLine.Bounds" /> are in <paramref name="screenshot" />'s own coordinate
    /// space (i.e. already offset by <paramref name="region" />'s origin), matching every other bounds
    /// type in this codebase. Returns <see cref="ScreenTextRecognitionErrorCodes.EngineUnavailable" />
    /// when no OCR engine is installed for the current user/locale (Windows.Media.Ocr's contract) —
    /// never an exception, and never a guess.
    /// </summary>
    Task<Result<IReadOnlyList<RecognizedTextLine>>> RecognizeAsync(
        RawScreenshot screenshot, UiBounds region, IReadOnlyList<UiBounds> maskRegions, CancellationToken cancellationToken);
}

/// <summary>One line of text an <see cref="IScreenTextRecognizer" /> found, and where it sits.</summary>
public sealed record RecognizedTextLine(string Text, UiBounds Bounds);

/// <summary>Error codes an <see cref="IScreenTextRecognizer" /> implementation returns in <c>Result.Error.Code</c>.</summary>
public static class ScreenTextRecognitionErrorCodes
{
    /// <summary>No OCR engine could be created for the machine's installed languages (e.g. no
    /// language pack with OCR support is installed).</summary>
    public const string EngineUnavailable = "Ocr.EngineUnavailable";

    /// <summary>The engine ran but the recognition call itself failed (e.g. an unreadable capture).</summary>
    public const string RecognitionFailed = "Ocr.RecognitionFailed";
}
