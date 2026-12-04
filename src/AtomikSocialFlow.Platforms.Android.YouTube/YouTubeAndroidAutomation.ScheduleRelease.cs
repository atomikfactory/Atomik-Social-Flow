using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>FR-20 (user decision 2026-12-03, docs/plan/12): scheduled release. YouTube 21.47.483 has no distinct "Schedule" button:
/// the final control stays "Upload Short", so the whole safety design of docs/plan/12 §3 applies to the one tap in this file.</summary>
public sealed partial class YouTubeAndroidAutomation
{
    private const string PhoneTimeZoneProperty = "persist.sys.timezone";

    /// <summary>How long to wait for Home or the camera after the final tap (YouTube hands the file to its uploader first).</summary>
    private static readonly TimeSpan _afterReleaseTimeout = TimeSpan.FromSeconds(20);

    /// <inheritdoc />
    public async Task<Result<ReleaseOutcome>> ScheduleReleaseAsync(PlatformSession session, ReleaseSchedule schedule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(schedule);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        // Everything up to the final tap fails closed: any doubt, or any unexpected exception, is a Held outcome and nothing
        // that publishes has been touched.
        Result<VerifiedSchedule> verified;
        try
        {
            verified = await VerifyScheduleOnPhoneAsync(ui, schedule, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "ScheduleReleaseAsync: unexpected failure before the final tap; holding.");
            verified = new Error(AutomationErrorCodes.VerificationFailed, $"Unexpected failure while setting the schedule: {ex.Message}");
        }

        if (verified.IsFailure)
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("ScheduleReleaseAsync: held, final control not tapped: {Reason}", verified.Error.Message);
            }

            return Result<ReleaseOutcome>.Success(new ReleaseOutcome.Held(verified.Error.Message));
        }

        return Result<ReleaseOutcome>.Success(
            await TapFinalControlAsync(ui, verified.Value, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The one tap. The authorization is consumed before the tap is sent, and the tap is never repeated: once it may have been
    /// sent, every failure (an error result, an exception, a screen that does not change) is <see cref="ReleaseOutcome.TappedUnconfirmed" />.</summary>
    private async Task<ReleaseOutcome> TapFinalControlAsync(UiDriver ui, VerifiedSchedule verified, CancellationToken cancellationToken)
    {
        var authorization = verified.Authorization;
        try
        {
            var tap = await ui.TapAuthorizedAsync(YouTubeSelectors.DetailsUploadButton, authorization, cancellationToken).ConfigureAwait(false);
            if (tap.IsFailure)
            {
                return authorization.IsConsumed
                    ? new ReleaseOutcome.TappedUnconfirmed($"The final control was tapped but the tap reported a failure ({tap.Error.Message}).")
                    : new ReleaseOutcome.Held($"The final control could not be tapped: {tap.Error.Message}");
            }
        }
        catch (Exception ex) when (authorization.IsConsumed)
        {
            _logger.LogWarning(ex, "ScheduleReleaseAsync: the final tap threw after the authorization was consumed.");
            return new ReleaseOutcome.TappedUnconfirmed($"The final control was tapped but the tap call failed ({ex.Message}).");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Refused before anything was sent (authorization expired, schedule too close, ...).
            return new ReleaseOutcome.Held($"The final control was not tapped: {ex.Message}");
        }

        try
        {
            var after = await ui.WaitForAnyScreenAsync(
                [YouTubeSelectors.Screens.Home, YouTubeSelectors.Screens.ShortsCamera], _afterReleaseTimeout, cancellationToken).ConfigureAwait(false);
            return after.IsSuccess
                ? new ReleaseOutcome.Scheduled(verified.ConfirmedText, after.Value.Name)
                : new ReleaseOutcome.TappedUnconfirmed(
                    $"The final control was tapped but YouTube did not leave the upload screen within {_afterReleaseTimeout.TotalSeconds:0} s.");
        }
        catch (Exception ex)
        {
            return new ReleaseOutcome.TappedUnconfirmed($"The final control was tapped but leaving the upload screen could not be confirmed ({ex.Message}).");
        }
    }

    /// <summary>Sets the schedule, reads it back, leaves and re-opens the picker, reads it back again and only then issues the
    /// authorization, returning to the review screen. A failure means nothing was tapped that publishes.</summary>
    private static async Task<Result<VerifiedSchedule>> VerifyScheduleOnPhoneAsync(UiDriver ui, ReleaseSchedule schedule, CancellationToken cancellationToken)
    {
        if (!schedule.IsStillValidAt(ui.Clock.UtcNow))
        {
            return Fail("The release time is less than 15 minutes away.");
        }

        var zoneResult = await ReadPhoneTimeZoneAsync(ui, cancellationToken).ConfigureAwait(false);
        if (zoneResult.IsFailure)
        {
            return Result<VerifiedSchedule>.Failure(zoneResult.Error);
        }

        var phoneZone = zoneResult.Value;
        var target = TimeZoneInfo.ConvertTime(schedule.PublishAt, phoneZone).DateTime;
        if (phoneZone.IsAmbiguousTime(target))
        {
            return Fail($"{target:yyyy-MM-dd HH:mm} occurs twice in the phone's time zone '{phoneZone.Id}' (clocks go back), so it cannot be scheduled safely.");
        }

        if (phoneZone.IsInvalidTime(target))
        {
            return Fail($"{target:yyyy-MM-dd HH:mm} does not exist in the phone's time zone '{phoneZone.Id}'.");
        }

        var detect = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
        if (detect.IsFailure
            || !string.Equals(detect.Value.Name, YouTubeSelectors.Screens.UploadDetailsReadyForReview, StringComparison.Ordinal)
            || detect.Value.Confidence < 0.8)
        {
            return Fail(
                $"Expected the review screen '{YouTubeSelectors.Screens.UploadDetailsReadyForReview}', found "
                + (detect.IsSuccess ? $"'{detect.Value.Name}' ({detect.Value.Confidence:0.00})." : $"an unreadable screen ({detect.Error.Message})."));
        }

        var details = new UploadDetailsScreen(ui);
        var picker = new SchedulePickerScreen(ui);

        // First pass: open Schedule, set the date and the time, read it back.
        var open = await OpenSchedulePickerAsync(ui, details, picker, expandIfCollapsed: true, cancellationToken).ConfigureAwait(false);
        if (open.IsFailure)
        {
            return Result<VerifiedSchedule>.Failure(open.Error);
        }

        var set = await SetDateAndTimeAsync(ui, picker, target, cancellationToken).ConfigureAwait(false);
        if (set.IsFailure)
        {
            return Result<VerifiedSchedule>.Failure(set.Error);
        }

        var first = await ReadBackAsync(picker, target, "first", cancellationToken).ConfigureAwait(false);
        if (first.IsFailure)
        {
            return Result<VerifiedSchedule>.Failure(first.Error);
        }

        // Second pass: leave the picker, come back and read the value YouTube kept. Only this read-back can issue the authorization.
        var back = await LeavePickerAsync(ui, picker, cancellationToken).ConfigureAwait(false);
        if (back.IsFailure)
        {
            return Result<VerifiedSchedule>.Failure(back.Error);
        }

        var reopen = await OpenSchedulePickerAsync(ui, details, picker, expandIfCollapsed: false, cancellationToken).ConfigureAwait(false);
        if (reopen.IsFailure)
        {
            return Result<VerifiedSchedule>.Failure(reopen.Error);
        }

        var second = await picker.ReadDateFieldAsync(cancellationToken).ConfigureAwait(false);
        if (second.IsFailure)
        {
            return Fail($"The second read-back failed: {second.Error.Message}");
        }

        if (!ScheduleWallClock.TryParseFieldText(second.Value, out var observed, out _))
        {
            return Fail($"The second read-back '{second.Value}' is not a date and time the automation understands.");
        }

        var issued = ReleaseAuthorization.TryIssue(schedule, observed, phoneZone, ui.Clock.UtcNow);
        if (issued.IsFailure)
        {
            return Fail($"The second read-back '{second.Value}' does not match the schedule: {issued.Error.Message}");
        }

        var leave = await LeavePickerAsync(ui, picker, cancellationToken).ConfigureAwait(false);
        if (leave.IsFailure)
        {
            return Result<VerifiedSchedule>.Failure(leave.Error);
        }

        return new VerifiedSchedule(issued.Value, second.Value.Replace('\u202f', ' ').Replace('\u00a0', ' '));
    }

    private static Result<VerifiedSchedule> Fail(string reason) => new Error(AutomationErrorCodes.VerificationFailed, reason);

    private static async Task<Result<TimeZoneInfo>> ReadPhoneTimeZoneAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        var property = await ui.ReadSystemPropertyAsync(PhoneTimeZoneProperty, cancellationToken).ConfigureAwait(false);
        if (property.IsFailure)
        {
            return new Error(AutomationErrorCodes.VerificationFailed, $"The phone's time zone could not be read: {property.Error.Message}");
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(property.Value);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            return new Error(AutomationErrorCodes.VerificationFailed, $"The phone's time zone '{property.Value}' is not known on this PC.");
        }
    }

    /// <summary>Opens the visibility picker from the review screen and waits until the schedule date field is showing. When the picker
    /// opens collapsed it is expanded only if <paramref name="expandIfCollapsed" /> (the first pass); the second pass takes a collapsed
    /// picker as proof that YouTube did not keep the schedule.</summary>
    private static async Task<Result> OpenSchedulePickerAsync(
        UiDriver ui, UploadDetailsScreen details, SchedulePickerScreen picker, bool expandIfCollapsed, CancellationToken cancellationToken)
    {
        var tapRow = await details.TapVisibilityRowAsync(cancellationToken).ConfigureAwait(false);
        if (tapRow.IsFailure)
        {
            return Fail(tapRow.Error.Message).ToResult();
        }

        var reached = await ui.WaitForAnyScreenAsync(
            [YouTubeSelectors.Screens.VisibilityPicker, YouTubeSelectors.Screens.VisibilityPickerSchedule], _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure)
        {
            return Fail(reached.Error.Message).ToResult();
        }

        if (string.Equals(reached.Value.Name, YouTubeSelectors.Screens.VisibilityPickerSchedule, StringComparison.Ordinal))
        {
            return Result.Success();
        }

        if (!expandIfCollapsed)
        {
            return Fail("The visibility picker re-opened without the schedule.").ToResult();
        }

        var tapSchedule = await picker.TapScheduleRowAsync(cancellationToken).ConfigureAwait(false);
        if (tapSchedule.IsFailure)
        {
            return Fail(tapSchedule.Error.Message).ToResult();
        }

        var waitSchedule = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.VisibilityPickerSchedule, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return waitSchedule.IsSuccess ? Result.Success() : Fail(waitSchedule.Error.Message).ToResult();
    }

    private static async Task<Result> SetDateAndTimeAsync(UiDriver ui, SchedulePickerScreen picker, DateTime target, CancellationToken cancellationToken)
    {
        var tapField = await picker.TapDateFieldAsync(cancellationToken).ConfigureAwait(false);
        if (tapField.IsFailure)
        {
            return Fail(tapField.Error.Message).ToResult();
        }

        var waitDate = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.ScheduleDatePicker, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitDate.IsFailure)
        {
            return Fail(waitDate.Error.Message).ToResult();
        }

        var dateDialog = new ScheduleDatePickerScreen(ui);
        var timeDialog = new ScheduleTimePickerScreen(ui);
        var selectDay = await dateDialog.SelectDayAsync(target.Date, cancellationToken).ConfigureAwait(false);
        if (selectDay.IsFailure)
        {
            await timeDialog.CancelAsync(cancellationToken).ConfigureAwait(false);
            return Fail($"The day could not be selected: {selectDay.Error.Message}").ToResult();
        }

        var dateOk = await dateDialog.TapOkAsync(cancellationToken).ConfigureAwait(false);
        if (dateOk.IsFailure)
        {
            return Fail(dateOk.Error.Message).ToResult();
        }

        var waitTime = await ui.WaitForAnyScreenAsync(
            [YouTubeSelectors.Screens.ScheduleTimePickerClock, YouTubeSelectors.Screens.ScheduleTimePickerText], _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitTime.IsFailure)
        {
            return Fail(waitTime.Error.Message).ToResult();
        }

        if (string.Equals(waitTime.Value.Name, YouTubeSelectors.Screens.ScheduleTimePickerClock, StringComparison.Ordinal))
        {
            var toggle = await timeDialog.SwitchToTextModeAsync(cancellationToken).ConfigureAwait(false);
            if (toggle.IsFailure)
            {
                await timeDialog.CancelAsync(cancellationToken).ConfigureAwait(false);
                return Fail(toggle.Error.Message).ToResult();
            }

            var waitText = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.ScheduleTimePickerText, _screenTimeout, cancellationToken).ConfigureAwait(false);
            if (waitText.IsFailure)
            {
                await timeDialog.CancelAsync(cancellationToken).ConfigureAwait(false);
                return Fail(waitText.Error.Message).ToResult();
            }
        }

        var enter = await timeDialog.EnterAsync(target, cancellationToken).ConfigureAwait(false);
        if (enter.IsFailure)
        {
            await timeDialog.CancelAsync(cancellationToken).ConfigureAwait(false);
            return Fail($"The time could not be entered: {enter.Error.Message}").ToResult();
        }

        var timeOk = await timeDialog.TapOkAsync(cancellationToken).ConfigureAwait(false);
        if (timeOk.IsFailure)
        {
            return Fail(timeOk.Error.Message).ToResult();
        }

        var waitPicker = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.VisibilityPickerSchedule, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return waitPicker.IsSuccess ? Result.Success() : Fail(waitPicker.Error.Message).ToResult();
    }

    private static async Task<Result> ReadBackAsync(SchedulePickerScreen picker, DateTime target, string which, CancellationToken cancellationToken)
    {
        var read = await picker.ReadDateFieldAsync(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return Fail($"The {which} read-back failed: {read.Error.Message}").ToResult();
        }

        if (!ScheduleWallClock.TryParseFieldText(read.Value, out var observed, out _))
        {
            return Fail($"The {which} read-back '{read.Value}' is not a date and time the automation understands.").ToResult();
        }

        return observed == target
            ? Result.Success()
            : Fail($"The phone shows '{read.Value}' after the {which} entry, expected {target:yyyy-MM-dd HH:mm}.").ToResult();
    }

    /// <summary>Back from the picker to the review screen (which must be the one with the Upload control).</summary>
    private static async Task<Result> LeavePickerAsync(UiDriver ui, SchedulePickerScreen picker, CancellationToken cancellationToken)
    {
        var back = await picker.TapBackAsync(cancellationToken).ConfigureAwait(false);
        if (back.IsFailure)
        {
            return Fail(back.Error.Message).ToResult();
        }

        var wait = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.UploadDetailsReadyForReview, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return wait.IsSuccess ? Result.Success() : Fail(wait.Error.Message).ToResult();
    }

    private sealed record VerifiedSchedule(ReleaseAuthorization Authorization, string ConfirmedText);
}
