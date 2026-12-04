using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Persistence;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Tests.Persistence;

public sealed class JsonMusicCatalogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();

    private string FilePath => Path.Combine(_directory, "catalog.json");

    private JsonMusicCatalog CreateCatalog() =>
        new(FilePath, _clock, NullLogger<JsonMusicCatalog>.Instance);

    [Fact]
    public async Task GetAllAsync_NoFileYet_ReturnsDefaultCatalogSeed()
    {
        var catalog = CreateCatalog();

        var result = await catalog.GetAllAsync(TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldHaveSingleItem();
        result.Value[0].Artist.ShouldBe("Atomik Circus");
        result.Value[0].Title.ShouldBe("My Song");
    }

    [Fact]
    public async Task AddAsync_NewTrack_PersistsAcrossNewInstances()
    {
        var catalog = CreateCatalog();
        var track = new MusicTrack("t2", "Daft Punk", "One More Time");

        var addResult = await catalog.AddAsync(track, TestContext.Current.CancellationToken);

        addResult.IsSuccess.ShouldBeTrue();
        var reopened = CreateCatalog();
        var all = await reopened.GetAllAsync(TestContext.Current.CancellationToken);
        all.Value.ShouldContain(t => t.TrackId == "t2");
    }

    [Fact]
    public async Task AddAsync_DuplicateTrackId_Rejected()
    {
        var catalog = CreateCatalog();
        var track = new MusicTrack("dup", "Artist", "Title");
        await catalog.AddAsync(track, TestContext.Current.CancellationToken);

        var second = await catalog.AddAsync(new MusicTrack("dup", "Other", "Song"), TestContext.Current.CancellationToken);

        second.IsFailure.ShouldBeTrue();
        second.Error.Code.ShouldBe("Catalog.DuplicateTrackId");
    }

    [Fact]
    public async Task RemoveAsync_ExistingTrack_RemovesIt()
    {
        var catalog = CreateCatalog();
        await catalog.AddAsync(new MusicTrack("t3", "Artist", "Title"), TestContext.Current.CancellationToken);

        var removeResult = await catalog.RemoveAsync("t3", TestContext.Current.CancellationToken);

        removeResult.IsSuccess.ShouldBeTrue();
        var all = await catalog.GetAllAsync(TestContext.Current.CancellationToken);
        all.Value.ShouldNotContain(t => t.TrackId == "t3");
    }

    [Fact]
    public async Task RemoveAsync_UnknownTrack_ReturnsNotFound()
    {
        var catalog = CreateCatalog();

        var result = await catalog.RemoveAsync("nope", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Catalog.TrackNotFound");
    }

    [Fact]
    public async Task GetAsync_UnknownTrack_ReturnsNotFound()
    {
        var catalog = CreateCatalog();

        var result = await catalog.GetAsync("nope", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Catalog.TrackNotFound");
    }

    [Fact]
    public async Task SearchAsync_QueryMatchingArtistPrefix_FindsTrack()
    {
        var catalog = CreateCatalog();

        var result = await catalog.SearchAsync("atomik", TestContext.Current.CancellationToken);

        result.Value.ShouldContain(t => t.Artist == "Atomik Circus");
    }

    [Fact]
    public async Task SearchAsync_MultiWordQueryAcrossArtistAndTitle_FindsTrack()
    {
        var catalog = CreateCatalog();

        var result = await catalog.SearchAsync("circus my", TestContext.Current.CancellationToken);

        result.Value.ShouldContain(t => t.Artist == "Atomik Circus" && t.Title == "My Song");
    }

    [Fact]
    public async Task SearchAsync_CaseAndDiacriticsInsensitive_FindsTrack()
    {
        var catalog = CreateCatalog();
        await catalog.AddAsync(new MusicTrack("t4", "Atomík", "Song"), TestContext.Current.CancellationToken);

        var result = await catalog.SearchAsync("atomik", TestContext.Current.CancellationToken);

        result.Value.ShouldContain(t => t.TrackId == "t4");
    }

    [Fact]
    public async Task SearchAsync_MatchViaAlias_FindsTrack()
    {
        var catalog = CreateCatalog();
        await catalog.AddAsync(new MusicTrack("t5", "Someone", "Track", aliases: ["nickname"]), TestContext.Current.CancellationToken);

        var result = await catalog.SearchAsync("nickname", TestContext.Current.CancellationToken);

        result.Value.ShouldContain(t => t.TrackId == "t5");
    }

    [Fact]
    public async Task GetAllAsync_MultipleTracks_OrderedByArtistThenTitle()
    {
        var catalog = CreateCatalog();
        await catalog.AddAsync(new MusicTrack("b1", "Zebra", "Aaa"), TestContext.Current.CancellationToken);
        await catalog.AddAsync(new MusicTrack("b2", "Zebra", "Bbb"), TestContext.Current.CancellationToken);

        var result = await catalog.GetAllAsync(TestContext.Current.CancellationToken);

        var zebraTitles = result.Value.Where(t => t.Artist == "Zebra").Select(t => t.Title).ToList();
        zebraTitles.ShouldBe(["Aaa", "Bbb"]);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
