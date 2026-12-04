using AtomikSocialFlow.Application;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

public sealed class AudioMixViewModelTests
{
    private static AudioMixViewModel Make(out FakeSettingsStore settingsStore)
    {
        settingsStore = new FakeSettingsStore();
        return new AudioMixViewModel(new ConfigureAudioUseCase(settingsStore), settingsStore);
    }

    [Fact]
    public void Defaults_AreOneHundredAndThirty()
    {
        var vm = Make(out _);

        vm.OriginalVolume.ShouldBe(100);
        vm.AddedMusicVolume.ShouldBe(30);
        vm.IsValid.ShouldBeTrue();
    }

    [Fact]
    public async Task LoadDefaultsAsync_SeededSettings_PopulatesFromSettings()
    {
        var vm = Make(out var settingsStore);
        await settingsStore.SaveAsync(
            (await settingsStore.LoadAsync(TestContext.Current.CancellationToken)).Value with
            {
                DefaultAudioMix = new AtomikSocialFlow.Domain.AudioMix(new AtomikSocialFlow.Domain.Percentage(80), new AtomikSocialFlow.Domain.Percentage(40)),
            },
            TestContext.Current.CancellationToken);

        await vm.LoadDefaultsAsync(TestContext.Current.CancellationToken);

        vm.OriginalVolume.ShouldBe(80);
        vm.AddedMusicVolume.ShouldBe(40);
    }

    [Theory]
    [InlineData(-1, 30)]
    [InlineData(101, 30)]
    [InlineData(100, -1)]
    [InlineData(100, 101)]
    public void IsValid_OutOfRangeVolumes_IsFalse(int original, int added)
    {
        var vm = Make(out _);

        vm.OriginalVolume = original;
        vm.AddedMusicVolume = added;

        vm.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task SaveAsync_OutOfRangeVolume_ReturnsFalseWithError()
    {
        var vm = Make(out _);
        vm.OriginalVolume = 150;

        var saved = await vm.SaveAsync(TestContext.Current.CancellationToken);

        saved.ShouldBeFalse();
        vm.Error.ShouldNotBeNull();
    }

    [Fact]
    public async Task SaveAsync_ValidVolumes_PersistsAsNewDefault()
    {
        var vm = Make(out var settingsStore);
        vm.OriginalVolume = 90;
        vm.AddedMusicVolume = 20;

        var saved = await vm.SaveAsync(TestContext.Current.CancellationToken);

        saved.ShouldBeTrue();
        var settings = await settingsStore.LoadAsync(TestContext.Current.CancellationToken);
        settings.Value.DefaultAudioMix.OriginalVolume.Value.ShouldBe(90);
        settings.Value.DefaultAudioMix.AddedMusicVolume.Value.ShouldBe(20);
    }
}
