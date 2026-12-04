namespace AtomikSocialFlow.Application;

/// <summary>Keeps the phone in portrait while the app drives it, so a phone lying on its side with auto-rotate
/// on cannot flip a page to landscape and push a control off screen. The user's own rotation setting is given
/// back when the returned handle is disposed.</summary>
public interface IScreenRotationLock
{
    /// <summary>Forces portrait on <paramref name="deviceSerial" /> and returns the handle that restores the
    /// user's setting. There is deliberately no cancellation token: a half-applied change must not be possible.
    /// Never throws and never fails a run: on any problem it logs a warning and returns a handle that does
    /// whatever restoring is still needed (possibly nothing). Disposing the handle never throws and is
    /// idempotent.</summary>
    Task<IAsyncDisposable> AcquireAsync(string deviceSerial);
}
