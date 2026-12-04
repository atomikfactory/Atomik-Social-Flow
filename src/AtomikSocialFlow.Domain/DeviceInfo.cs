namespace AtomikSocialFlow.Domain;

/// <summary>A connected Android device as reported by ADB.</summary>
public sealed record DeviceInfo(
    string Serial,
    string? Model,
    string? Manufacturer,
    string? AndroidVersion,
    int? SdkLevel,
    DeviceState State,
    string? TransportId);
