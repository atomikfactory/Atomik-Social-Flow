namespace AtomikSocialFlow.Domain;

/// <summary>How a <see cref="MusicSelection" /> was resolved.</summary>
public enum MusicSelectionMode
{
    /// <summary>The matcher found a confident result and selected it without user input.</summary>
    Automatic = 0,

    /// <summary>The user confirmed or picked the track manually after an ACTION REQUIRED pause.</summary>
    ManualAssisted = 1,
}
