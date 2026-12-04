using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>
/// How <see cref="YouTubeAndroidAutomation.OpenCreatorAsync" /> gets from YouTube's Home to the
/// gallery picker with the Shorts creator open. <see cref="CreateButtonEntryStrategy" /> (tap
/// Create -&gt; tap gallery import) is the only implementation in v1.
/// </summary>
/// <remarks>
/// A second strategy is possible but not implemented: sending an <c>ACTION_SEND</c> intent with
/// <c>video/mp4</c> for the transferred file straight to YouTube's share handler
/// (<c>com.google.android.apps.youtube.app.application.Shell_UploadActivity</c>, survey S2). That
/// intent path was not exercised during the survey (the UI path below covers v1 end-to-end), and it
/// is unclear whether it lands directly in the Shorts editor for a vertical clip &lt;= 180 s or in
/// some other upload flow — recorded as survey open question #3. A real
/// <c>ShareIntentEntryStrategy</c> should not be written until that is verified on hardware; adding
/// a stub here would just be untested, unverifiable code.
/// </remarks>
public interface IYouTubeEntryStrategy
{
    /// <summary>Opens the Shorts creator and lands on the gallery picker, ready for
    /// <see cref="YouTubeAndroidAutomation.SelectVideoAsync" /> to pick <paramref name="video" />.</summary>
    Task<Result> OpenCreatorAsync(UiDriver ui, DeviceVideoReference video, CancellationToken cancellationToken);
}
