namespace AtomikSocialFlow.Presentation;

/// <summary>The time zone the Prepare page's release date and time are entered in: the PC's own. An
/// abstraction so tests can pin a zone instead of depending on the machine they run on.</summary>
public interface ILocalTimeZone
{
    /// <summary>The zone the user's date and time are interpreted in.</summary>
    TimeZoneInfo Zone { get; }
}

/// <summary>The real implementation: the PC's current time zone.</summary>
public sealed class SystemLocalTimeZone : ILocalTimeZone
{
    /// <inheritdoc />
    public TimeZoneInfo Zone => TimeZoneInfo.Local;
}
