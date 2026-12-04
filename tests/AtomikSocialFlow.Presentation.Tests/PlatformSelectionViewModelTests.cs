using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

/// <summary>Covers <see cref="PlatformSelectionViewModel" /> (docs/plan/09-tiktok-instagram.md §5.1/§5.2):
/// multi-select (several platforms may be checked at once, at least one always stays selected), the
/// "All" chip, the Finish (FR-13) default and its all-must-support-drafts guard, and persistence
/// through <see cref="AppSettings.LastPlatforms" />/<see cref="AppSettings.LastFinish" />.</summary>
public sealed class PlatformSelectionViewModelTests
{
    private sealed class FakeRegistry(params PlatformCapabilities[] capabilities) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) =>
            new Error("Platform.NotRegistered", "not registered");

        public IReadOnlyList<PlatformCapabilities> All() => capabilities;
    }

    private static PlatformCapabilities Capabilities(Platform platform, bool supportsDrafts, bool supportsDescription = true) => new(
        platform,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: supportsDescription,
        SupportsDrafts: supportsDrafts,
        SupportsManualReview: true,
        TitleMaxLength: platform == Platform.YouTube ? 100 : 2200,
        DescriptionMaxLength: supportsDescription ? 5000 : 0,
        VideoConstraints: new VideoConstraints(["mp4"], TimeSpan.FromSeconds(180), 2_000_000_000, 240, AspectRatio.FromDimensions(9, 16), true));

    private static readonly PlatformCapabilities _youTube = Capabilities(Platform.YouTube, supportsDrafts: false);
    private static readonly PlatformCapabilities _instagram = Capabilities(Platform.Instagram, supportsDrafts: true, supportsDescription: false);
    private static readonly PlatformCapabilities _tikTok = Capabilities(Platform.TikTok, supportsDrafts: true, supportsDescription: false);

    [Fact]
    public void Constructor_SelectsOnlyTheFirstRegisteredPlatform_WithDefaultFinish()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());

        vm.Platforms.Count.ShouldBe(3);
        vm.SelectedPlatforms.ShouldBe([Platform.YouTube]);
        vm.SelectedPlatform.ShouldBe(Platform.YouTube);
        vm.SelectedCapabilities.ShouldBe(_youTube);
        vm.IsMultiSelect.ShouldBeFalse();
        vm.Platforms.Single(p => p.Platform == Platform.YouTube).IsSelected.ShouldBeTrue();
        vm.Platforms.Where(p => p.Platform != Platform.YouTube).ShouldAllBe(p => !p.IsSelected);
        vm.Finish.ShouldBe(RunFinish.StopAtReview);
        vm.CanSaveDraft.ShouldBeFalse();
    }

    [Fact]
    public void CheckingASecondChip_AddsItToTheSelectionWithoutDeselectingTheFirst()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());

        vm.Platforms.Single(p => p.Platform == Platform.Instagram).IsSelected = true;

        vm.SelectedPlatforms.ShouldBe([Platform.YouTube, Platform.Instagram]);
        vm.IsMultiSelect.ShouldBeTrue();
        vm.Platforms.Single(p => p.Platform == Platform.TikTok).IsSelected.ShouldBeFalse();
    }

    [Fact]
    public void SelectedPlatforms_AreAlwaysInRegistryOrder_RegardlessOfCheckOrder()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());

        vm.Platforms.Single(p => p.Platform == Platform.TikTok).IsSelected = true;
        vm.Platforms.Single(p => p.Platform == Platform.Instagram).IsSelected = true;

        vm.SelectedPlatforms.ShouldBe([Platform.YouTube, Platform.Instagram, Platform.TikTok]);
    }

    [Fact]
    public void UncheckingTheLastSelectedPlatform_IsRefused_AtLeastOneStaysSelected()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram), new FakeSettingsStore());

        vm.Platforms.Single(p => p.Platform == Platform.YouTube).IsSelected = false;

        vm.Platforms.Single(p => p.Platform == Platform.YouTube).IsSelected.ShouldBeTrue("unchecking the only selected platform must be reverted");
        vm.SelectedPlatforms.ShouldBe([Platform.YouTube]);
    }

    [Fact]
    public void UncheckingOneOfSeveralSelectedPlatforms_LeavesTheRestSelected()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());
        vm.SelectAllPlatforms();

        vm.Platforms.Single(p => p.Platform == Platform.Instagram).IsSelected = false;

        vm.SelectedPlatforms.ShouldBe([Platform.YouTube, Platform.TikTok]);
    }

    [Fact]
    public void SelectAllPlatforms_SelectsEveryRegisteredPlatform()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());

        vm.SelectAllPlatforms();

        vm.SelectedPlatforms.ShouldBe([Platform.YouTube, Platform.Instagram, Platform.TikTok]);
        vm.Platforms.ShouldAllBe(p => p.IsSelected);
        vm.IsMultiSelect.ShouldBeTrue();
    }

    [Fact]
    public void SelectAllCommand_SelectsEveryRegisteredPlatform()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());

        vm.SelectAllCommand.Execute(null);

        vm.SelectedPlatforms.ShouldBe([Platform.YouTube, Platform.Instagram, Platform.TikTok]);
    }

    [Fact]
    public void SelectPlatform_IsAnExclusiveSingleSelectHelper_DeselectingEveryOtherPlatform()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());
        vm.SelectAllPlatforms();

        vm.SelectPlatform(Platform.Instagram);

        vm.SelectedPlatforms.ShouldBe([Platform.Instagram]);
        vm.IsMultiSelect.ShouldBeFalse();
        vm.Platforms.Single(p => p.Platform == Platform.Instagram).IsSelected.ShouldBeTrue();
        vm.Platforms.Where(p => p.Platform != Platform.Instagram).ShouldAllBe(p => !p.IsSelected);
        vm.CanSaveDraft.ShouldBeTrue();
    }

    [Fact]
    public void CanSaveDraft_RequiresEverySelectedPlatformToSupportDrafts()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());

        vm.Platforms.Single(p => p.Platform == Platform.Instagram).IsSelected = true;
        vm.CanSaveDraft.ShouldBeFalse("YouTube (selected by default) does not support drafts");

        vm.Platforms.Single(p => p.Platform == Platform.YouTube).IsSelected = false;
        vm.CanSaveDraft.ShouldBeTrue("only Instagram is selected now, and it supports drafts");

        vm.Platforms.Single(p => p.Platform == Platform.TikTok).IsSelected = true;
        vm.CanSaveDraft.ShouldBeTrue("both Instagram and TikTok support drafts");
    }

    [Fact]
    public void SelectingASecondPlatformWithoutDrafts_WhileFinishIsSaveDraft_FallsBackToStopAtReview()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram), new FakeSettingsStore());
        vm.SelectPlatform(Platform.Instagram);
        vm.Finish = RunFinish.SaveDraft;
        vm.CanSaveDraft.ShouldBeTrue();

        vm.Platforms.Single(p => p.Platform == Platform.YouTube).IsSelected = true;

        vm.CanSaveDraft.ShouldBeFalse("YouTube does not support drafts, so the union no longer does either");
        vm.Finish.ShouldBe(RunFinish.StopAtReview);
    }

    [Fact]
    public void SelectedPlatformsName_JoinsEverySelectedPlatformsName()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());
        vm.SelectedPlatformsName.ShouldBe("YouTube");

        vm.Platforms.Single(p => p.Platform == Platform.Instagram).IsSelected = true;
        vm.SelectedPlatformsName.ShouldBe("YouTube and Instagram");

        vm.Platforms.Single(p => p.Platform == Platform.TikTok).IsSelected = true;
        vm.SelectedPlatformsName.ShouldBe("YouTube, Instagram and TikTok");
    }

    [Fact]
    public void PrepareButtonText_NamesTheCountOnlyWhenSeveralAreSelected()
    {
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), new FakeSettingsStore());
        vm.PrepareButtonText.ShouldBe("Prepare Short");

        vm.SelectAllPlatforms();

        vm.PrepareButtonText.ShouldBe("Prepare on 3 platforms");
    }

    [Fact]
    public async Task LoadAsync_RestoresThePersistedPlatformsAndFinish()
    {
        var store = new FakeSettingsStore();
        store.Seed(AppSettings.CreateDefault() with { LastPlatforms = [Platform.Instagram, Platform.TikTok], LastFinish = RunFinish.SaveDraft });
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), store);
        vm.SelectedPlatforms.ShouldBe([Platform.YouTube], "the default until LoadAsync restores the persisted choice");

        await vm.LoadAsync(TestContext.Current.CancellationToken);

        vm.SelectedPlatforms.ShouldBe([Platform.Instagram, Platform.TikTok]);
        vm.Finish.ShouldBe(RunFinish.SaveDraft);
    }

    [Fact]
    public async Task LoadAsync_APlatformNoLongerRegistered_IsDroppedButOthersAreRestored()
    {
        var store = new FakeSettingsStore();
        store.Seed(AppSettings.CreateDefault() with { LastPlatforms = [Platform.Instagram, Platform.TikTok], LastFinish = RunFinish.StopAtReview });
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram), store);

        await vm.LoadAsync(TestContext.Current.CancellationToken);

        vm.SelectedPlatforms.ShouldBe([Platform.Instagram]);
    }

    [Fact]
    public async Task LoadAsync_NoPersistedPlatformIsStillRegistered_KeepsTheDefaultSelection()
    {
        var store = new FakeSettingsStore();
        store.Seed(AppSettings.CreateDefault() with { LastPlatforms = [Platform.TikTok], LastFinish = RunFinish.StopAtReview });
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram), store);

        await vm.LoadAsync(TestContext.Current.CancellationToken);

        vm.SelectedPlatforms.ShouldBe([Platform.YouTube]);
    }

    [Fact]
    public async Task SelectingPlatforms_PersistsTheWholeListAsLastPlatforms_ThroughTheSettingsStore()
    {
        var store = new FakeSettingsStore();
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram, _tikTok), store);

        vm.Platforms.Single(p => p.Platform == Platform.Instagram).IsSelected = true;
        await Task.Yield(); // the persist fire-and-forget runs against the fully-synchronous FakeSettingsStore

        var reloaded = await store.LoadAsync(TestContext.Current.CancellationToken);
        reloaded.Value.LastPlatforms.ShouldBe([Platform.YouTube, Platform.Instagram]);
    }

    [Fact]
    public async Task ChangingFinish_PersistsItThroughTheSettingsStore()
    {
        var store = new FakeSettingsStore();
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram), store);
        vm.SelectPlatform(Platform.Instagram);

        vm.Finish = RunFinish.SaveDraft;
        await Task.Yield();

        var reloaded = await store.LoadAsync(TestContext.Current.CancellationToken);
        reloaded.Value.LastFinish.ShouldBe(RunFinish.SaveDraft);
    }

    [Fact]
    public void ShowsMusicCard_TrueWhenAnySelectedPlatformSupportsMusic()
    {
        var musicless = Capabilities(Platform.TikTok, supportsDrafts: true, supportsDescription: false) with { SupportsMusicSelection = false, SupportsAudioMixing = false };
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, musicless), new FakeSettingsStore());
        vm.SelectPlatform(Platform.TikTok);
        vm.ShowsMusicCard.ShouldBeFalse();
        vm.ShowsAudioMixCard.ShouldBeFalse();

        vm.Platforms.Single(p => p.Platform == Platform.YouTube).IsSelected = true;

        vm.ShowsMusicCard.ShouldBeTrue("YouTube supports music, and only one selected platform needs to");
        vm.ShowsAudioMixCard.ShouldBeTrue();
    }

    [Fact]
    public void Finish_ScheduleRelease_IsNeverAccepted_FallsBackToStopAtReview()
    {
        var store = new FakeSettingsStore();
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram), store);

        vm.Finish = RunFinish.ScheduleRelease;

        vm.Finish.ShouldBe(RunFinish.StopAtReview);
    }

    [Fact]
    public async Task LoadAsync_PersistedScheduleRelease_FallsBackToStopAtReview_AndIsNeverSavedBack()
    {
        var store = new FakeSettingsStore();
        store.Seed(AppSettings.CreateDefault() with { LastFinish = RunFinish.ScheduleRelease });
        var vm = new PlatformSelectionViewModel(new FakeRegistry(_youTube, _instagram), store);

        await vm.LoadAsync(TestContext.Current.CancellationToken);
        vm.Platforms.Single(p => p.Platform == Platform.Instagram).IsSelected = true;

        vm.Finish.ShouldBe(RunFinish.StopAtReview);
        var saved = await store.LoadAsync(TestContext.Current.CancellationToken);
        saved.Value.LastFinish.ShouldNotBe(RunFinish.ScheduleRelease);
    }
}
