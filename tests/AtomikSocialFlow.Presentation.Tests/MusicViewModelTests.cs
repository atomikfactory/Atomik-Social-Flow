using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

public sealed class MusicViewModelTests
{
    [Fact]
    public async Task RefreshAsync_SeededCatalog_PopulatesTracks()
    {
        var catalog = new FakeMusicCatalog();
        catalog.Seed(new AtomikSocialFlow.Domain.MusicTrack("id-1", "Atomik Circus", "My Song"));
        var vm = new MusicViewModel(catalog);

        await vm.RefreshAsync(TestContext.Current.CancellationToken);

        vm.Tracks.Count.ShouldBe(1);
        vm.Tracks[0].DisplayName.ShouldBe("Atomik Circus - My Song");
    }

    [Fact]
    public async Task AddTrackCommand_ValidArtistAndTitle_AddsAndSelectsTrack()
    {
        var catalog = new FakeMusicCatalog();
        var vm = new MusicViewModel(catalog) { NewArtist = "Atomik Circus", NewTitle = "My Song" };

        await vm.AddTrackCommand.ExecuteAsync(null);

        vm.Tracks.Count.ShouldBe(1);
        vm.SelectedTrack!.DisplayName.ShouldBe("Atomik Circus - My Song");
        vm.SelectedTrackDisplay.ShouldBe("Atomik Circus - My Song");
        vm.Error.ShouldBeNull();
    }

    [Fact]
    public async Task AddToCatalogCommand_AddsTheTrackWithoutChangingTheSelection()
    {
        // UI run 2026-09-22: adding a throwaway track on the catalog page selected it for the run, and removing
        // it then cleared the selection, so Prepare ran with no track at all.
        var catalog = new FakeMusicCatalog();
        var existing = new AtomikSocialFlow.Domain.MusicTrack("id-1", "Atomik Circus", "My Song");
        catalog.Seed(existing);
        var vm = new MusicViewModel(catalog);
        await vm.RefreshAsync(TestContext.Current.CancellationToken);
        vm.SelectedTrack = vm.Tracks[0];
        vm.NewArtist = "Atomik Circus";
        vm.NewTitle = "Crowd Noise";

        await vm.AddToCatalogCommand.ExecuteAsync(null);

        vm.Tracks.Count.ShouldBe(2);
        vm.SelectedTrack.ShouldBe(existing);
        vm.NewArtist.ShouldBeNull();
        vm.Error.ShouldBeNull();
    }

    [Theory]
    [InlineData("", "Title")]
    [InlineData("Artist", "")]
    [InlineData(" ", " ")]
    public async Task AddTrackCommand_BlankArtistOrTitle_IsRejected(string artist, string title)
    {
        var catalog = new FakeMusicCatalog();
        var vm = new MusicViewModel(catalog) { NewArtist = artist, NewTitle = title };

        await vm.AddTrackCommand.ExecuteAsync(null);

        vm.Tracks.ShouldBeEmpty();
        vm.Error.ShouldNotBeNull();
    }

    [Fact]
    public async Task RemoveTrackCommand_ExistingTrack_RemovesFromCatalogAndClearsSelection()
    {
        var catalog = new FakeMusicCatalog();
        var track = new AtomikSocialFlow.Domain.MusicTrack("id-1", "Atomik Circus", "My Song");
        catalog.Seed(track);
        var vm = new MusicViewModel(catalog);
        await vm.RefreshAsync(TestContext.Current.CancellationToken);
        vm.SelectedTrack = vm.Tracks[0];

        await vm.RemoveTrackCommand.ExecuteAsync(track);

        vm.Tracks.ShouldBeEmpty();
        vm.SelectedTrack.ShouldBeNull();
    }
}
