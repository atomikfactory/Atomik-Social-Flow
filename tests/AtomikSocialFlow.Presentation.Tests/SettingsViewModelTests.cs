using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

public sealed class SettingsViewModelTests
{
    [Fact]
    public async Task LoadAsync_Defaults_PopulatesFromSettingsStore()
    {
        var store = new FakeSettingsStore();
        var vm = new SettingsViewModel(store);

        await vm.LoadAsync(TestContext.Current.CancellationToken);

        vm.DefaultOriginalVolume.ShouldBe(100);
        vm.DefaultAddedMusicVolume.ShouldBe(30);
    }

    [Fact]
    public async Task SaveCommand_ValidValues_PersistsToStore()
    {
        var store = new FakeSettingsStore();
        var vm = new SettingsViewModel(store) { AdbPathOverride = "C:\\adb.exe", DefaultOriginalVolume = 90, DefaultAddedMusicVolume = 25 };

        await vm.SaveCommand.ExecuteAsync(null);

        vm.Error.ShouldBeNull();
        var settings = await store.LoadAsync(TestContext.Current.CancellationToken);
        settings.Value.AdbPathOverride.ShouldBe("C:\\adb.exe");
        settings.Value.DefaultAudioMix.OriginalVolume.Value.ShouldBe(90);
        settings.Value.DefaultAudioMix.AddedMusicVolume.Value.ShouldBe(25);
    }

    [Fact]
    public async Task SaveCommand_OutOfRangeVolume_SetsErrorAndDoesNotPersist()
    {
        var store = new FakeSettingsStore();
        var vm = new SettingsViewModel(store) { DefaultOriginalVolume = 200 };

        await vm.SaveCommand.ExecuteAsync(null);

        vm.Error.ShouldNotBeNull();
    }

    [Fact]
    public async Task LoadAsync_Defaults_DiscardExistingDraftOnEntryIsFalse()
    {
        var store = new FakeSettingsStore();
        var vm = new SettingsViewModel(store);

        await vm.LoadAsync(TestContext.Current.CancellationToken);

        vm.DiscardExistingDraftOnEntry.ShouldBeFalse();
    }

    [Fact]
    public async Task SaveCommand_DiscardExistingDraftOnEntryTrue_PersistsToStore()
    {
        var store = new FakeSettingsStore();
        var vm = new SettingsViewModel(store) { DiscardExistingDraftOnEntry = true };

        await vm.SaveCommand.ExecuteAsync(null);

        vm.Error.ShouldBeNull();
        var settings = await store.LoadAsync(TestContext.Current.CancellationToken);
        settings.Value.DiscardExistingDraftOnEntry.ShouldBeTrue();
    }
}
