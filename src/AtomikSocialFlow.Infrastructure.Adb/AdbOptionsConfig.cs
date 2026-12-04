namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>Configuration for <see cref="ServiceCollectionExtensions.AddAdbInfrastructure" />.</summary>
public sealed class AdbOptionsConfig
{
    /// <summary>An explicit path to <c>adb.exe</c> (e.g. from application settings), tried before
    /// <c>PATH</c> and the well-known SDK locations. Leave null to use the normal search order.</summary>
    public string? AdbPathOverride { get; set; }
}
