namespace AtomikSocialFlow.Domain.Tests;

public sealed class MusicTrackTests
{
    [Fact]
    public void Constructor_BlankArtist_Throws()
    {
        Should.Throw<ArgumentException>(() => new MusicTrack("id-1", "   ", "Title"));
    }

    [Fact]
    public void Constructor_BlankTitle_Throws()
    {
        Should.Throw<ArgumentException>(() => new MusicTrack("id-1", "Artist", ""));
    }

    [Fact]
    public void DisplayName_ArtistAndTitle_FormatsWithDash()
    {
        var track = new MusicTrack("id-1", "Atomik Circus", "My Song");

        track.DisplayName.ShouldBe("Atomik Circus - My Song");
    }

    [Fact]
    public void Constructor_NoAliasesOrReferences_DefaultsToEmpty()
    {
        var track = new MusicTrack("id-1", "Artist", "Title");

        track.Aliases.ShouldBeEmpty();
        track.PlatformReferences.ShouldBeEmpty();
        track.Album.ShouldBeNull();
        track.Notes.ShouldBeNull();
    }

    [Fact]
    public void WithPlatformReference_AddsReferenceWithoutBreakingEquality()
    {
        var track = new MusicTrack("id-1", "Artist", "Title");

        var updated = track.WithPlatformReference(Platform.YouTube, new PlatformTrackReference("yt-123", null));

        updated.PlatformReferences[Platform.YouTube].PlatformTrackId.ShouldBe("yt-123");
        updated.ShouldBe(track);
        updated.Equals(track).ShouldBeTrue();
    }

    [Fact]
    public void Equality_SameTrackId_AreEqualRegardlessOfOtherFields()
    {
        var a = new MusicTrack("id-1", "Artist A", "Title A");
        var b = new MusicTrack("id-1", "Artist B", "Title B");

        a.ShouldBe(b);
        a.GetHashCode().ShouldBe(b.GetHashCode());
    }

    [Fact]
    public void Equality_DifferentTrackId_AreNotEqual()
    {
        var a = new MusicTrack("id-1", "Artist", "Title");
        var b = new MusicTrack("id-2", "Artist", "Title");

        a.ShouldNotBe(b);
    }

    [Fact]
    public void Constructor_Aliases_AreStored()
    {
        var track = new MusicTrack("id-1", "Artist", "Title", aliases: new[] { "Alt Title" });

        track.Aliases.ShouldContain("Alt Title");
    }
}

public sealed class MusicSelectionTests
{
    [Fact]
    public void Create_NoQueryProvided_DefaultsToArtistSpaceTitle()
    {
        var track = new MusicTrack("id-1", "Atomik Circus", "My Song");

        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic);

        selection.Query.ShouldBe("Atomik Circus My Song");
    }

    [Fact]
    public void Create_ExplicitQuery_UsesProvidedValue()
    {
        var track = new MusicTrack("id-1", "Atomik Circus", "My Song");

        var selection = MusicSelection.Create(track, MusicSelectionMode.ManualAssisted, "custom query");

        selection.Query.ShouldBe("custom query");
        selection.Mode.ShouldBe(MusicSelectionMode.ManualAssisted);
    }
}
