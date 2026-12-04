namespace AtomikSocialFlow.Domain;

/// <summary>The volume balance applied when mixing the original clip audio with added music.</summary>
public sealed record AudioMix(Percentage OriginalVolume, Percentage AddedMusicVolume)
{
    /// <summary>The product default: original audio at 100%, added music at 30%.</summary>
    public static AudioMix Default { get; } = new(new Percentage(100), new Percentage(30));
}
