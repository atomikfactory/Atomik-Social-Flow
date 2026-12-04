using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Infrastructure.Persistence;

/// <summary>The seed catalog used when no catalog file exists yet.</summary>
public static class DefaultCatalog
{
    /// <summary>The stable id of the single seeded track, so re-seeding is idempotent.</summary>
    public const string SeedTrackId = "seed-atomik-circus-my-song";

    /// <summary>Exactly one track: "Atomik Circus" - "My Song".</summary>
    public static IReadOnlyList<MusicTrack> Seed { get; } = new List<MusicTrack>
    {
        new(SeedTrackId, "Atomik Circus", "My Song"),
    };
}
