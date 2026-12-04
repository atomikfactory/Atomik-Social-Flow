using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Instagram.Tests;

public sealed class InstagramAudioMixerTests
{
    private const string Serial = "ABCDEF01234567";
    private const string SliderClassName = "com.instagram.ui.igeditseekbar.IgEditSeekBar";
    private static readonly UiBounds _sliderBounds = new(106, 1977, 911, 2061);

    private static string FixturePath(string screen) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "instagram", "447.0.0.55.81", screen, "hierarchy.xml");

    private static UiHierarchy Fixture(string screen) => FixtureLoader.LoadHierarchy(FixturePath(screen));

    private static UiDriver BuildDriver(FakeAdbClient adb, FakeClock? clock = null) =>
        new(adb, clock ?? new FakeClock(), InstagramSelectorCatalogLoader.Load().Value, Serial, NullLogger<UiDriver>.Instance);

    private static UiHierarchy Hierarchy(params UiNode[] topLevelChildren)
    {
        var root = new UiNode(0, "hierarchy", string.Empty, string.Empty, string.Empty, string.Empty, default, false, true, false, false, false, false, false, topLevelChildren);
        return new UiHierarchy(root, 0, rawXml: "<hierarchy/>");
    }

    private static UiNode Node(
        string resourceId = "", string text = "", string contentDesc = "", string className = "android.widget.TextView", UiBounds? bounds = null) =>
        new(0, className, "com.instagram.android", resourceId, text, contentDesc, bounds ?? new UiBounds(0, 0, 100, 40), true, true, false, false, false, false, false, []);

    private static UiHierarchy SliderValueHierarchy(int value) => Hierarchy(Node(resourceId: "volume_control_card_slider_value", text: value.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static UiHierarchy SliderHierarchy() => Hierarchy(Node(resourceId: "volume_control_card_slider", className: SliderClassName, bounds: _sliderBounds));

    private static UiHierarchy DoneButtonHierarchy() =>
        Hierarchy(Node(resourceId: "stacked_timeline_bottom_sheet_done_button", text: "Done"));

    private static UiHierarchy VideoClipRowHierarchy() => Hierarchy(Node(contentDesc: "Video Clip"));

    private static UiHierarchy VolumeOptionRowHierarchy() => Hierarchy(Node(text: "Volume"));

    private static UiHierarchy NoNodesHierarchy() => Hierarchy();

    [Fact]
    public async Task ApplyAsync_RealRecordedSingleDragNeverConverges_ReturnsUnverifiedWithObservedMusicVolume()
    {
        // Real recorded drag (docs/plan/09-tiktok-instagram.md I8): a target of 30% read back as 19%
        // after one drag. With only these two recorded values, 3 correction attempts never converge
        // within +/-1 of 30, and the "Video Clip" row is absent from the Editor fixture used for the
        // next tap, so the original-audio side is reported unverified too (I9's own experience).
        var adb = new FakeAdbClient();
        var before = Fixture("AudioVolumeCard");
        var after = Fixture("AudioVolumeCardAdjusted");

        adb.EnqueueHierarchy(before); // initial read: 100%
        for (var attempt = 0; attempt < 3; attempt++)
        {
            adb.EnqueueHierarchy(attempt == 0 ? before : after); // resolve slider bounds
            adb.EnqueueHierarchy(after); // re-read: 19%
        }

        adb.EnqueueHierarchy(after); // tap "Done"
        adb.EnqueueHierarchy(Fixture("Editor")); // tap "Video Clip" -- absent here, so it fails

        var driver = BuildDriver(adb);
        var mixer = new InstagramAudioMixer();

        var result = await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var unverified = result.Value.ShouldBeOfType<AudioMixOutcome.Unverified>();
        unverified.Observed!.AddedMusicVolume.Value.ShouldBe(19);
        unverified.Reason.ShouldContain("did not converge");
        unverified.Reason.ShouldContain("video clip");

        adb.Swipes.Count.ShouldBe(3); // one drag per correction attempt
        adb.Taps.Count.ShouldBe(1); // only "Done"; the failed "Video Clip" tap never reaches SendTapAsync
    }

    [Fact]
    public async Task ApplyAsync_SliderConvergesAfterOneCorrection_ReturnsUnverifiedWithConvergedMusicVolume_WhenVideoClipRowIsMissing()
    {
        var adb = new FakeAdbClient();
        adb.EnqueueHierarchy(SliderValueHierarchy(100)); // initial read
        adb.EnqueueHierarchy(SliderHierarchy()); // attempt 1: resolve slider bounds
        adb.EnqueueHierarchy(SliderValueHierarchy(25)); // attempt 1: re-read (close, not yet converged)
        adb.EnqueueHierarchy(SliderHierarchy()); // attempt 2: resolve slider bounds
        adb.EnqueueHierarchy(SliderValueHierarchy(30)); // attempt 2: re-read (converged, target 30)
        adb.EnqueueHierarchy(DoneButtonHierarchy()); // tap "Done"
        adb.EnqueueHierarchy(NoNodesHierarchy()); // tap "Video Clip" -- absent, so it fails

        var driver = BuildDriver(adb);
        var mixer = new InstagramAudioMixer();

        var result = await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var unverified = result.Value.ShouldBeOfType<AudioMixOutcome.Unverified>();
        unverified.Observed!.AddedMusicVolume.Value.ShouldBe(30);

        adb.Swipes.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ApplyAsync_RelativeSlider_StartsEveryDragInsideTheSliderAndLearnsItsScale()
    {
        // Pixel 11 Pro, Instagram 448 (2026-09-23): the slider moves by the drag's distance wherever the drag starts
        // (150 px took it 100 -> 79, 350 px took it 79 -> 30: ~7.1 px per point on bounds 805 px wide), and a drag
        // starting at bounds.Right (911, exclusive) misses the slider entirely. Scripted with that real scale.
        var adb = new FakeAdbClient();
        adb.EnqueueHierarchy(SliderValueHierarchy(100)); // initial read
        adb.EnqueueHierarchy(SliderHierarchy()); // attempt 1: resolve slider bounds
        adb.EnqueueHierarchy(SliderValueHierarchy(21)); // estimated 8.05 px/point -> -563 px -> -79 points on the device
        adb.EnqueueHierarchy(SliderHierarchy()); // attempt 2: resolve slider bounds
        adb.EnqueueHierarchy(SliderValueHierarchy(30)); // learned 7.1 px/point -> +64 px -> +9 points
        adb.EnqueueHierarchy(DoneButtonHierarchy()); // tap "Done"
        adb.EnqueueHierarchy(NoNodesHierarchy()); // tap "Video Clip" -- absent, so it fails

        var result = await new InstagramAudioMixer().ApplyAsync(BuildDriver(adb), AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<AudioMixOutcome.Unverified>().Observed!.AddedMusicVolume.Value.ShouldBe(30);
        adb.Swipes.Count.ShouldBe(2);
        foreach (var (start, _) in adb.Swipes)
        {
            start.X.ShouldBeInRange(_sliderBounds.Left, _sliderBounds.Right - 1, "every drag must start on the slider itself");
        }

        (adb.Swipes[0].End.X - adb.Swipes[0].Start.X).ShouldBeInRange(-566, -562); // 70 points at the 805/100 estimate
        (adb.Swipes[1].End.X - adb.Swipes[1].Start.X).ShouldBeInRange(61, 67); // 9 points at the learned 564/79 scale
    }

    [Fact]
    public async Task ApplyAsync_AddingMusicMutedTheClip_UnmutesTheVideoTrackThenSetsTheClipVolume()
    {
        // Pixel 11 Pro, Instagram 448 (2026-09-23): adding music mutes the clip's own audio (the narration). The clip's
        // Volume option then greys out and opens nothing (the survey's I9). The video track's audio toggle, shown at the
        // timeline start, unmutes it; after that the "Clip audio" card opens at 100.
        var adb = new FakeAdbClient();
        adb.EnqueueHierarchy(SliderValueHierarchy(30)); // music: already at target
        adb.EnqueueHierarchy(DoneButtonHierarchy()); // tap "Done" (music card)
        adb.EnqueueHierarchy(VideoClipRowHierarchy()); // tap "Video Clip"
        adb.EnqueueHierarchy(VolumeOptionRowHierarchy()); // tap "Volume" (greyed out: nothing opens)
        for (var poll = 0; poll < 5; poll++)
        {
            adb.EnqueueHierarchy(NoNodesHierarchy()); // 2 s wait for the clip's card, polled every 500 ms
        }

        adb.EnqueueHierarchy(Hierarchy(Node(resourceId: "clips_action_bar_back_button", contentDesc: "Back"))); // leave the clip options
        adb.EnqueueHierarchy(NoNodesHierarchy()); // toggle not visible yet (timeline not at its start)
        adb.EnqueueHierarchy(Hierarchy(Node(resourceId: "timebar_recyclerview", bounds: new UiBounds(0, 1562, 1080, 1646)))); // scroll it
        adb.EnqueueHierarchy(Hierarchy(Node(resourceId: "track_toggle_button", contentDesc: "Mute track audio", bounds: new UiBounds(21, 1672, 110, 1767))));
        adb.EnqueueHierarchy(VideoClipRowHierarchy()); // tap "Video Clip" again
        adb.EnqueueHierarchy(VolumeOptionRowHierarchy()); // tap "Volume" again
        adb.EnqueueHierarchy(SliderValueHierarchy(100)); // the "Clip audio" card opens
        adb.EnqueueHierarchy(SliderValueHierarchy(100)); // original: initial read, already at target
        adb.EnqueueHierarchy(DoneButtonHierarchy()); // tap "Done" (clip card)

        var result = await new InstagramAudioMixer().ApplyAsync(BuildDriver(adb), AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var applied = result.Value.ShouldBeOfType<AudioMixOutcome.Applied>();
        applied.VerifiedMix.OriginalVolume.Value.ShouldBe(100);
        applied.VerifiedMix.AddedMusicVolume.Value.ShouldBe(30);
        adb.Swipes.ShouldHaveSingleItem();
        adb.Swipes[0].End.X.ShouldBeGreaterThan(adb.Swipes[0].Start.X, "scrolling towards the timeline start drags right");
        adb.Swipes[0].Start.Y.ShouldBe(1604); // on the time bar, never on a track (a drag there trims or moves clips)
        adb.Taps.ShouldContain(new UiPoint(65, 1719)); // the video track's audio toggle
    }

    [Fact]
    public async Task ApplyAsync_BothSlidersAlreadyAtTarget_ReturnsApplied()
    {
        var adb = new FakeAdbClient();
        adb.EnqueueHierarchy(SliderValueHierarchy(30)); // music: already at target, no drag needed
        adb.EnqueueHierarchy(DoneButtonHierarchy()); // tap "Done" (music card)
        adb.EnqueueHierarchy(VideoClipRowHierarchy()); // tap "Video Clip"
        adb.EnqueueHierarchy(VolumeOptionRowHierarchy()); // tap "Volume"
        adb.EnqueueHierarchy(SliderValueHierarchy(100)); // original: card open, already at target
        adb.EnqueueHierarchy(SliderValueHierarchy(100)); // original: initial read (WaitForSelectorAsync + ApplyToOpenSliderAsync's own read)
        adb.EnqueueHierarchy(DoneButtonHierarchy()); // tap "Done" (original card)

        var driver = BuildDriver(adb);
        var mixer = new InstagramAudioMixer();

        var result = await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var applied = result.Value.ShouldBeOfType<AudioMixOutcome.Applied>();
        applied.VerifiedMix.OriginalVolume.Value.ShouldBe(100);
        applied.VerifiedMix.AddedMusicVolume.Value.ShouldBe(30);

        adb.Swipes.ShouldBeEmpty(); // both sliders were already at their targets
        adb.Taps.Count.ShouldBe(4); // Done, Video Clip, Volume, Done
    }
}
