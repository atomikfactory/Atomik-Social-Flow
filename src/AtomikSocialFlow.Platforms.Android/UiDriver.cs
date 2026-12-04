using System.Globalization;
using System.Text.RegularExpressions;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android;

/// <summary>
/// The single point of contact between YouTube's (or a future platform's) page objects and ADB.
/// Wraps <see cref="IAdbClient" /> with selector-catalog-aware waits, taps, text entry and
/// verification, all through <see cref="IClock" /> so tests run instantly. Every public operation
/// logs at Debug with the selector name and which strategy matched (or "no match").
/// </summary>
public sealed class UiDriver
{
    private const int MaxUiNotIdleRetries = 3;
    private static readonly TimeSpan _uiNotIdleBackoff = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(500);
    private const double ScreenMatchConfidenceThreshold = 0.8;

    /// <summary>Horizontal fraction of the screen width used to derive the fallback preview tap point
    /// (see <see cref="ResolveFallbackPreviewTapPointAsync" />).</summary>
    private const double FallbackPreviewTapWidthFraction = 0.5;

    /// <summary>Vertical fraction of the screen height used to derive the fallback preview tap point: the
    /// recorded video preview containers on the trim and editor screens sit slightly above the exact
    /// vertical middle of the screen (survey fixture bounds average ~46% down), not at 50%.</summary>
    private const double FallbackPreviewTapHeightFraction = 0.46;

    /// <summary>Screen size assumed when no dump has ever succeeded and <c>wm size</c> could not be read
    /// either: the Pixel 8 this catalog was recorded on (1080x2400 @ 420 dpi). A different resolution/DPI
    /// is picked up automatically once any dump succeeds or <c>wm size</c> answers (see
    /// <see cref="ResolveFallbackPreviewTapPointAsync" />; survey open question #5).</summary>
    private static readonly (int Width, int Height) _hardcodedFallbackScreenSize = (1080, 2400);

    private static readonly Regex _wmSizePattern = new(
        @"Physical size:\s*(\d+)x(\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly IAdbClient _adbClient;
    private readonly ILogger<UiDriver> _logger;

    /// <summary>The screen size (in pixels) observed on the most recent successful dump, used to derive
    /// <see cref="ResolveFallbackPreviewTapPointAsync" /> without a further device round-trip.</summary>
    private (int Width, int Height)? _lastKnownScreenSize;

    /// <summary>Creates a driver bound to one device for the lifetime of a platform session.</summary>
    public UiDriver(IAdbClient adbClient, IClock clock, SelectorCatalog catalog, string serial, ILogger<UiDriver> logger)
    {
        _adbClient = adbClient;
        Clock = clock;
        Catalog = catalog;
        Serial = serial;
        _logger = logger;
    }

    /// <summary>The device serial this driver operates on.</summary>
    public string Serial { get; }

    /// <summary>The selector catalog this driver resolves against.</summary>
    public SelectorCatalog Catalog { get; }

    /// <summary>The clock used for polling delays, shared with page objects so tests stay instant.</summary>
    public IClock Clock { get; }

    /// <summary>Dumps the current UI hierarchy, retrying up to 3 times with a 500 ms backoff when
    /// UIAutomator reports <see cref="AdbErrorCodes.UiNotIdle" /> (a video preview is animating).</summary>
    public async Task<Result<UiHierarchy>> DumpAsync(CancellationToken cancellationToken)
    {
        Result<UiHierarchy> result = default;
        for (var attempt = 1; attempt <= MaxUiNotIdleRetries; attempt++)
        {
            result = await _adbClient.DumpUiHierarchyAsync(Serial, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                RecordScreenSize(result.Value);
                return result;
            }

            if (!string.Equals(result.Error.Code, AdbErrorCodes.UiNotIdle, StringComparison.Ordinal))
            {
                return result;
            }

            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("uiautomator dump not idle (attempt {Attempt}/{MaxAttempts}); backing off.", attempt, MaxUiNotIdleRetries);
            }

            if (attempt < MaxUiNotIdleRetries)
            {
                await Clock.DelayAsync(_uiNotIdleBackoff, cancellationToken).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>Polls (every 500 ms) until <paramref name="screenName" /> is detected with confidence
    /// >= 0.8, or <paramref name="timeout" /> elapses.</summary>
    public async Task<Result<PlatformScreen>> WaitForScreenAsync(string screenName, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = Clock.UtcNow + timeout;
        while (true)
        {
            var detected = await DetectScreenAsync(cancellationToken).ConfigureAwait(false);
            if (detected.IsSuccess
                && string.Equals(detected.Value.Name, screenName, StringComparison.Ordinal)
                && detected.Value.Confidence >= ScreenMatchConfidenceThreshold)
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug("Reached screen '{Screen}' (confidence {Confidence}).", screenName, detected.Value.Confidence);
                }

                return detected;
            }

            if (Clock.UtcNow >= deadline)
            {
                return new Error(
                    AutomationErrorCodes.ScreenNotReached,
                    $"Screen '{screenName}' was not reached within {timeout}. Last detected: "
                        + (detected.IsSuccess ? $"'{detected.Value.Name}' ({detected.Value.Confidence:0.00})" : detected.Error.Message));
            }

            await Clock.DelayAsync(_pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Polls (every 500 ms) until any of <paramref name="screenNames" /> is detected with confidence
    /// >= 0.8, returning the one detected, or fails when <paramref name="timeout" /> elapses. Used where the app
    /// may show an interstitial (e.g. a draft prompt) instead of the expected screen.</summary>
    public async Task<Result<PlatformScreen>> WaitForAnyScreenAsync(IReadOnlyList<string> screenNames, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(screenNames);
        var deadline = Clock.UtcNow + timeout;
        while (true)
        {
            var detected = await DetectScreenAsync(cancellationToken).ConfigureAwait(false);
            if (detected.IsSuccess
                && detected.Value.Confidence >= ScreenMatchConfidenceThreshold
                && screenNames.Contains(detected.Value.Name, StringComparer.Ordinal))
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug("Reached screen '{Screen}' (confidence {Confidence}).", detected.Value.Name, detected.Value.Confidence);
                }

                return detected;
            }

            if (Clock.UtcNow >= deadline)
            {
                return new Error(
                    AutomationErrorCodes.ScreenNotReached,
                    $"None of the screens [{string.Join(", ", screenNames)}] was reached within {timeout}. Last detected: "
                        + (detected.IsSuccess ? $"'{detected.Value.Name}' ({detected.Value.Confidence:0.00})" : detected.Error.Message));
            }

            await Clock.DelayAsync(_pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Detects the current screen from a fresh dump and the current activity.</summary>
    public async Task<Result<PlatformScreen>> DetectScreenAsync(CancellationToken cancellationToken)
    {
        var dump = await DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return Result<PlatformScreen>.Failure(dump.Error);
        }

        var activity = await _adbClient.GetCurrentActivityAsync(Serial, cancellationToken).ConfigureAwait(false);
        if (activity.IsFailure)
        {
            return Result<PlatformScreen>.Failure(activity.Error);
        }

        return ScreenDetector.Detect(Catalog, dump.Value, activity.Value);
    }

    /// <summary>Polls (every 500 ms) until <paramref name="selectorName" /> resolves, or
    /// <paramref name="timeout" /> elapses.</summary>
    public async Task<Result<SelectorResolution>> WaitForSelectorAsync(
        string selectorName, TimeSpan timeout, CancellationToken cancellationToken, UiNode? within = null)
    {
        var selector = Catalog.GetSelector(selectorName);
        var deadline = Clock.UtcNow + timeout;
        while (true)
        {
            var dump = await DumpAsync(cancellationToken).ConfigureAwait(false);
            if (dump.IsSuccess)
            {
                var resolution = SelectorResolver.Resolve(selector, dump.Value, within);
                if (resolution is not null)
                {
                    return resolution;
                }
            }

            if (Clock.UtcNow >= deadline)
            {
                return new Error(AutomationErrorCodes.SelectorNotFound, $"Selector '{selectorName}' did not resolve within {timeout}.");
            }

            await Clock.DelayAsync(_pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Resolves <paramref name="selectorName" /> against a single fresh dump, with no
    /// polling/waiting — for callers that already know the element should be present now (e.g. reading
    /// a value on a screen that is already open).</summary>
    public async Task<Result<SelectorResolution>> ResolveAsync(string selectorName, CancellationToken cancellationToken, UiNode? within = null)
    {
        var selector = Catalog.GetSelector(selectorName);
        var dump = await DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return Result<SelectorResolution>.Failure(dump.Error);
        }

        var resolution = SelectorResolver.Resolve(selector, dump.Value, within);
        return resolution is null
            ? new Error(AutomationErrorCodes.SelectorNotFound, $"Selector '{selectorName}' did not resolve against the current screen.")
            : Result<SelectorResolution>.Success(resolution);
    }

    /// <summary>Taps the selector named <paramref name="selectorName" />, optionally scoped to
    /// <paramref name="within" />'s subtree. Throws <see cref="ForbiddenActionException" /> before any
    /// ADB call when the selector is marked <c>forbidden</c> (AC-Y8).</summary>
    public async Task<Result> TapAsync(string selectorName, CancellationToken cancellationToken, UiNode? within = null)
    {
        var selector = Catalog.GetSelector(selectorName);
        if (selector.Forbidden)
        {
            throw new ForbiddenActionException(selectorName);
        }

        var dump = await DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return dump.ToResult();
        }

        var resolution = SelectorResolver.Resolve(selector, dump.Value, within);
        if (resolution is null)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("TapAsync: selector '{Selector}' did not resolve.", selectorName);
            }

            return new Error(AutomationErrorCodes.SelectorNotFound, $"Selector '{selectorName}' did not resolve against the current screen.");
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("TapAsync: selector '{Selector}' matched via {Strategy}.", selectorName, resolution.MatchedStrategy.Kind);
        }

        return await TapNodeAsync(resolution.Node, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The only method able to tap a <c>forbidden</c> selector (docs/plan/12 §3). It taps <paramref name="selectorName" />
    /// only when the selector is both <c>forbidden</c> and <c>releaseControl</c>, and <paramref name="authorization" /> was issued
    /// less than <see cref="ReleaseAuthorization.MaximumAge" /> ago, has not been used, and its schedule is still at least
    /// <see cref="ReleaseSchedule.MinimumLeadTime" /> away. Every violation throws <see cref="ForbiddenActionException" /> before
    /// any ADB call. The selector is resolved from a fresh dump first; the authorization is consumed immediately before the tap is
    /// sent, so a failure of the tap itself (an error result or an exception) can never lead to a second tap: callers must treat
    /// it as "tapped, outcome unknown" once <see cref="ReleaseAuthorization.IsConsumed" /> is true. A dump failure or an
    /// unresolved selector returns a failure without consuming the authorization and without tapping.</summary>
    public async Task<Result> TapAuthorizedAsync(string selectorName, ReleaseAuthorization authorization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selectorName);
        ArgumentNullException.ThrowIfNull(authorization);

        var selector = Catalog.GetSelector(selectorName);
        if (!selector.Forbidden || !selector.ReleaseControl)
        {
            throw ReleaseAuthorization.Refusal(selectorName, "the selector is not a release control");
        }

        authorization.EnsureUsable(Clock.UtcNow, selectorName);

        var dump = await DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return dump.ToResult();
        }

        var resolution = SelectorResolver.Resolve(selector, dump.Value);
        if (resolution is null)
        {
            return new Error(AutomationErrorCodes.SelectorNotFound, $"Selector '{selectorName}' did not resolve against the current screen.");
        }

        // The dump may have taken a while: judge age and lead time again at the moment of committing, then consume first.
        authorization.EnsureUsable(Clock.UtcNow, selectorName);
        if (!authorization.TryConsume())
        {
            throw ReleaseAuthorization.Refusal(selectorName, "the release authorization was already used");
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("TapAuthorizedAsync: tapping release control '{Selector}' via {Strategy}.", selectorName, resolution.MatchedStrategy.Kind);
        }

        return await TapNodeAsync(resolution.Node, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads an Android system property (<c>getprop</c>), trimmed; a failure when the command fails or prints nothing.</summary>
    public async Task<Result<string>> ReadSystemPropertyAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var result = await _adbClient
            .ExecuteShellAsync(Serial, ShellCommand.FromArguments("getprop", name), options: null, cancellationToken)
            .ConfigureAwait(false);
        if (result.IsFailure)
        {
            return Result<string>.Failure(result.Error);
        }

        var value = result.Value.StdOut.Trim();
        return value.Length == 0
            ? new Error(AutomationErrorCodes.VerificationFailed, $"System property '{name}' is empty.")
            : Result<string>.Success(value);
    }

    /// <summary>Taps the centre of the clickable self-or-ancestor of <paramref name="node" />.</summary>
    public Task<Result> TapNodeAsync(UiNode node, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(node);
        var target = node.ClickableSelfOrAncestor() ?? node;
        return _adbClient.SendTapAsync(Serial, target.Bounds.Center, cancellationToken);
    }

    /// <summary>Reads the text of the selector named <paramref name="selectorName" />.</summary>
    public async Task<Result<string>> ReadTextAsync(string selectorName, CancellationToken cancellationToken, UiNode? within = null)
    {
        var selector = Catalog.GetSelector(selectorName);
        var dump = await DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return Result<string>.Failure(dump.Error);
        }

        var resolution = SelectorResolver.Resolve(selector, dump.Value, within);
        if (resolution is null)
        {
            return new Error(AutomationErrorCodes.SelectorNotFound, $"Selector '{selectorName}' did not resolve against the current screen.");
        }

        return resolution.Node.Text;
    }

    /// <summary>Starts an activity or sends a broadcast described by <paramref name="intent" />.</summary>
    public Task<Result> LaunchActivityAsync(AndroidIntent intent, CancellationToken cancellationToken) =>
        _adbClient.LaunchActivityAsync(Serial, intent, cancellationToken);

    /// <summary>Sends <paramref name="text" /> to whatever field has focus, with no tap and no read-back (e.g. a
    /// space that ends a hashtag so an app closes its suggestion list).</summary>
    public Task<Result> SendTextAsync(string text, CancellationToken cancellationToken) =>
        _adbClient.SendTextAsync(Serial, text, cancellationToken);

    /// <summary>When <paramref name="typedText" /> ends in a hashtag or mention, types one space into the focused field so
    /// the app closes the tag suggestion list it opens over the screen. Otherwise the next tap either picks a suggestion
    /// and rewrites the tag (TikTok's post page) or only dismisses the list (Instagram's caption "OK"; Pixel 11 Pro,
    /// 2026-09-23). Read-backs after this must ignore trailing whitespace.</summary>
    public Task<Result> CloseTagSuggestionsAsync(string typedText, CancellationToken cancellationToken) =>
        EndsWithTag(typedText) ? SendTextAsync(" ", cancellationToken) : Task.FromResult(Result.Success());

    /// <summary>True when the last whitespace-separated token of <paramref name="text" /> is a hashtag or mention.</summary>
    public static bool EndsWithTag(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0 || char.IsWhiteSpace(text[^1]))
        {
            return false;
        }

        var start = text.LastIndexOfAny([' ', '\n', '\t']) + 1;
        return text.Length - start > 1 && text[start] is '#' or '@';
    }

    /// <summary>Selects all text of the focused field (Ctrl+A), so the next <see cref="SendTextAsync" /> replaces it.</summary>
    public Task<Result> SelectAllAsync(CancellationToken cancellationToken) =>
        _adbClient.PressKeyCombinationAsync(Serial, [AndroidKey.CtrlLeft, AndroidKey.A], cancellationToken);

    /// <summary>Presses a single key, with no selector involved (e.g. Back to navigate up).</summary>
    public Task<Result> PressKeyAsync(AndroidKey key, CancellationToken cancellationToken) =>
        _adbClient.PressKeyAsync(Serial, key, cancellationToken);

    /// <summary>Taps the field named <paramref name="selectorName" />, optionally selects all
    /// (Ctrl+A) first, sends <paramref name="text" />, then reads the field back and verifies it
    /// matches (normalizing CRLF to LF). Surfaces <see cref="AdbErrorCodes.UnsupportedText" /> as a
    /// <see cref="Result" /> failure so the caller can fall back to a manual action.</summary>
    public async Task<Result> TypeIntoAsync(string selectorName, string text, bool replaceExisting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);

        var selector = Catalog.GetSelector(selectorName);
        if (selector.Forbidden)
        {
            throw new ForbiddenActionException(selectorName);
        }

        var tapResult = await TapAsync(selectorName, cancellationToken).ConfigureAwait(false);
        if (tapResult.IsFailure)
        {
            return tapResult;
        }

        if (replaceExisting)
        {
            var selectAll = await _adbClient
                .PressKeyCombinationAsync(Serial, [AndroidKey.CtrlLeft, AndroidKey.A], cancellationToken)
                .ConfigureAwait(false);
            if (selectAll.IsFailure)
            {
                return selectAll;
            }
        }

        var sendResult = await _adbClient.SendTextAsync(Serial, text, cancellationToken).ConfigureAwait(false);
        if (sendResult.IsFailure)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("TypeIntoAsync: selector '{Selector}' failed to send text ({Error}).", selectorName, sendResult.Error.Code);
            }

            return sendResult;
        }

        var readBack = await ReadTextAsync(selectorName, cancellationToken).ConfigureAwait(false);
        if (readBack.IsFailure)
        {
            return readBack.ToResult();
        }

        var expected = Normalize(text);
        var actual = Normalize(readBack.Value);
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            return new Error(
                AutomationErrorCodes.VerificationFailed,
                $"Selector '{selectorName}' read back '{actual}' after typing '{expected}'.");
        }

        return Result.Success();
    }

    /// <summary>Taps <paramref name="node" /> (a slider <c>SeekBar</c>) at the point corresponding to
    /// <paramref name="fraction" /> of its width (0 = left/0%, 1 = right/100%).</summary>
    public Task<Result> SetSliderFractionAsync(UiNode node, double fraction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(node);
        var point = node.Bounds.PointAtHorizontalFraction(fraction);
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("SetSliderFractionAsync: tapping ({X},{Y}) for fraction {Fraction}.", point.X, point.Y, fraction);
        }

        return _adbClient.SendTapAsync(Serial, point, cancellationToken);
    }

    /// <summary>Taps an explicit screen point, bypassing <see cref="UiBounds.PointAtHorizontalFraction" />.
    /// For platforms whose tap target has to be computed from something other than a selector's raw bounds
    /// -- e.g. TikTok's volume slider, whose drawn track sits inset from its <c>SeekBar</c> node's bounds
    /// (<c>TikTokSliderPixelScanner</c> in <c>AtomikSocialFlow.Platforms.Android.TikTok</c> derives the
    /// real tap point from a screenshot before calling this), or TikTok's sound-search "use this sound" checkmark,
    /// which is <c>clickable="false"</c> at every level of the tree (survey T5's OCR fallback).</summary>
    public Task<Result> TapPointAsync(UiPoint point, CancellationToken cancellationToken)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("TapPointAsync: tapping ({X},{Y}).", point.X, point.Y);
        }

        return _adbClient.SendTapAsync(Serial, point, cancellationToken);
    }

    /// <summary>Drags from <paramref name="from" /> to <paramref name="to" /> over <paramref name="duration" /> (an
    /// <c>input swipe</c>). Needed by sliders that ignore taps, such as Instagram's volume card (docs/plan/09 I8).</summary>
    public Task<Result> DragAsync(UiPoint from, UiPoint to, TimeSpan duration, CancellationToken cancellationToken)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("DragAsync: ({X1},{Y1}) -> ({X2},{Y2}) over {Duration}.", from.X, from.Y, to.X, to.Y, duration);
        }

        return _adbClient.SendSwipeAsync(Serial, from, to, duration, cancellationToken);
    }

    /// <summary>Captures the raw screen pixels (see <see cref="IAdbClient.CaptureRawScreenshotAsync" />).</summary>
    public Task<Result<RawScreenshot>> CaptureRawScreenshotAsync(CancellationToken cancellationToken) =>
        _adbClient.CaptureRawScreenshotAsync(Serial, cancellationToken);

    /// <summary>Reads one screen pixel. For UI state the accessibility tree does not expose (FR-14: the filled radio
    /// of YouTube's "Set visibility" picker is ~(241,241,241) at the row's radio centre, an empty one ~(15,15,15)).
    /// Takes a fresh capture per call; use <see cref="CaptureRawScreenshotAsync" /> to read several pixels at once.</summary>
    public async Task<Result<RgbPixel>> ReadPixelAsync(UiPoint point, CancellationToken cancellationToken)
    {
        var capture = await _adbClient.CaptureRawScreenshotAsync(Serial, cancellationToken).ConfigureAwait(false);
        if (capture.IsFailure)
        {
            return Result<RgbPixel>.Failure(capture.Error);
        }

        return capture.Value.GetPixel(point.X, point.Y) is { } pixel
            ? Result<RgbPixel>.Success(pixel)
            : Result<RgbPixel>.Failure(new Error(
                AutomationErrorCodes.VerificationFailed, $"Pixel ({point.X},{point.Y}) is outside the {capture.Value.Width}x{capture.Value.Height} capture."));
    }

    /// <summary>Hides the on-screen keyboard (via Back) if <c>dumpsys input_method</c> reports it shown.</summary>
    public async Task<Result> HideKeyboardIfShownAsync(CancellationToken cancellationToken)
    {
        var shellResult = await _adbClient
            .ExecuteShellAsync(Serial, ShellCommand.FromArguments("dumpsys", "input_method"), options: null, cancellationToken)
            .ConfigureAwait(false);
        if (shellResult.IsFailure)
        {
            return shellResult.ToResult();
        }

        if (shellResult.Value.StdOut.Contains("mInputShown=true", StringComparison.Ordinal))
        {
            return await _adbClient.PressKeyAsync(Serial, AndroidKey.Back, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>Pauses a playing video preview so UIAutomator can reach an idle state (survey S3).
    /// Performs a single dump: when it is not idle, taps a derived fallback point blindly (see
    /// <see cref="ResolveFallbackPreviewTapPointAsync" />); otherwise taps the preview container unless
    /// <paramref name="pausedIndicatorSelectorName" /> (e.g. the "Play" overlay) is visible, which means the
    /// preview is already paused and a tap would resume it.</summary>
    public async Task<Result> PausePreviewIfPresentAsync(string previewSelectorName, string? pausedIndicatorSelectorName, CancellationToken cancellationToken)
    {
        var selector = Catalog.GetSelector(previewSelectorName);
        var dump = await _adbClient.DumpUiHierarchyAsync(Serial, cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            if (string.Equals(dump.Error.Code, AdbErrorCodes.UiNotIdle, StringComparison.Ordinal))
            {
                var fallbackPoint = await ResolveFallbackPreviewTapPointAsync(cancellationToken).ConfigureAwait(false);
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug(
                        "PausePreviewIfPresentAsync: hierarchy not idle; tapping derived fallback point ({X},{Y}) to pause the preview.",
                        fallbackPoint.X, fallbackPoint.Y);
                }

                return await _adbClient.SendTapAsync(Serial, fallbackPoint, cancellationToken).ConfigureAwait(false);
            }

            return dump.ToResult();
        }

        RecordScreenSize(dump.Value);

        if (pausedIndicatorSelectorName is not null
            && SelectorResolver.Resolve(Catalog.GetSelector(pausedIndicatorSelectorName), dump.Value) is not null)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("PausePreviewIfPresentAsync: preview already paused ('{Indicator}' visible).", pausedIndicatorSelectorName);
            }

            return Result.Success();
        }

        var resolution = SelectorResolver.Resolve(selector, dump.Value);
        if (resolution is null)
        {
            return Result.Success();
        }

        return await TapNodeAsync(resolution.Node, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Pauses a playing preview without a paused-state indicator; see the three-argument overload.</summary>
    public Task<Result> PausePreviewIfPresentAsync(string previewSelectorName, CancellationToken cancellationToken) =>
        PausePreviewIfPresentAsync(previewSelectorName, null, cancellationToken);

    /// <summary>Swipes up to <paramref name="maxScrolls" /> times, re-dumping between each swipe, until
    /// <paramref name="find" /> returns a node.</summary>
    public async Task<Result<UiNode>> ScrollUntilAsync(
        Func<UiHierarchy, UiNode?> find,
        int maxScrolls,
        UiPoint scrollStart,
        UiPoint scrollEnd,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(find);

        for (var attempt = 0; ; attempt++)
        {
            var dump = await DumpAsync(cancellationToken).ConfigureAwait(false);
            if (dump.IsFailure)
            {
                return Result<UiNode>.Failure(dump.Error);
            }

            var node = find(dump.Value);
            if (node is not null)
            {
                return node;
            }

            if (attempt >= maxScrolls)
            {
                return new Error(AutomationErrorCodes.SelectorNotFound, $"Node not found after {maxScrolls} scroll attempts.");
            }

            var swipe = await _adbClient.SendSwipeAsync(Serial, scrollStart, scrollEnd, TimeSpan.FromMilliseconds(300), cancellationToken)
                .ConfigureAwait(false);
            if (swipe.IsFailure)
            {
                return Result<UiNode>.Failure(swipe.Error);
            }

            await Clock.DelayAsync(TimeSpan.FromMilliseconds(300), cancellationToken).ConfigureAwait(false);
        }
    }

    // The WinUI multi-line TextBox writes a lone '\r' for Enter (never "\r\n"), so a plain "\r\n" -> "\n"
    // replacement alone would leave the read-back comparison mismatched on every real description
    // (docs/plan/10-pixel-11-field-fixes.md, F2); the second replace mops up whatever lone '\r' remains.
    private static string Normalize(string value) => value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>Records the screen size implied by <paramref name="hierarchy" /> (the furthest-right and
    /// furthest-down node bounds) for later use by <see cref="ResolveFallbackPreviewTapPointAsync" />,
    /// so the fallback tap point adapts to the device's real resolution instead of staying hard-coded.</summary>
    private void RecordScreenSize(UiHierarchy hierarchy)
    {
        var width = 0;
        var height = 0;
        foreach (var node in hierarchy.AllNodes())
        {
            if (node.Bounds.Right > width)
            {
                width = node.Bounds.Right;
            }

            if (node.Bounds.Bottom > height)
            {
                height = node.Bounds.Bottom;
            }
        }

        if (width > 0 && height > 0)
        {
            _lastKnownScreenSize = (width, height);
        }
    }

    /// <summary>Derives the point tapped by <see cref="PausePreviewIfPresentAsync(string, string?, CancellationToken)" />
    /// when a video preview keeps <c>uiautomator dump</c> from idling: the centre of the screen at 50% of
    /// its width and 46% of its height (survey S3/S13; the recorded preview containers sit slightly above
    /// the exact vertical middle). The screen size comes from, in order: the most recent successful dump
    /// (<see cref="_lastKnownScreenSize" />); failing that, <c>wm size</c> read fresh over ADB; failing
    /// that, the hard-coded Pixel 8 size this catalog was recorded on
    /// (<see cref="_hardcodedFallbackScreenSize" />; see docs/plan/07-youtube-ui-survey.md open question #5).</summary>
    private async Task<UiPoint> ResolveFallbackPreviewTapPointAsync(CancellationToken cancellationToken)
    {
        var size = _lastKnownScreenSize ?? await ReadScreenSizeFromWmSizeAsync(cancellationToken).ConfigureAwait(false) ?? _hardcodedFallbackScreenSize;
        return new UiPoint(
            (int)Math.Round(size.Width * FallbackPreviewTapWidthFraction),
            (int)Math.Round(size.Height * FallbackPreviewTapHeightFraction));
    }

    /// <summary>Reads the device's screen size via <c>adb shell wm size</c> (reports e.g. "Physical size:
    /// 1080x2400"), or null when the command fails or its output cannot be parsed.</summary>
    private async Task<(int Width, int Height)?> ReadScreenSizeFromWmSizeAsync(CancellationToken cancellationToken)
    {
        var shellResult = await _adbClient
            .ExecuteShellAsync(Serial, ShellCommand.FromArguments("wm", "size"), options: null, cancellationToken)
            .ConfigureAwait(false);
        if (shellResult.IsFailure)
        {
            return null;
        }

        var match = _wmSizePattern.Match(shellResult.Value.StdOut);
        if (!match.Success)
        {
            return null;
        }

        return (
            int.Parse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture));
    }

    /// <summary>Force-stops <paramref name="packageName" /> (<c>am force-stop</c>) so its next launch is a cold start on its
    /// home screen. Used as the last resort of home-screen recovery, and only when the caller may discard the app's
    /// unsaved state (it is the moral equivalent of swiping the app away).</summary>
    public async Task<Result> ForceStopAppAsync(string packageName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageName);
        var result = await _adbClient
            .ExecuteShellAsync(Serial, ShellCommand.FromArguments("am", "force-stop", packageName), options: null, cancellationToken)
            .ConfigureAwait(false);
        return result.ToResult();
    }

    /// <summary>True when the phone shows its lock screen (asleep or locked), per <see cref="KeyguardState" />. A
    /// locked phone makes every dump come back as System UI and every screen detect as Unknown, so callers check
    /// this first and tell the user instead of pressing buttons into the lock screen.</summary>
    public async Task<Result<bool>> IsDeviceLockedAsync(CancellationToken cancellationToken)
    {
        var result = await _adbClient
            .ExecuteShellAsync(Serial, KeyguardState.Command, options: null, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? KeyguardState.IsShowing(result.Value.StdOut)
            : Result<bool>.Failure(result.Error);
    }
}
