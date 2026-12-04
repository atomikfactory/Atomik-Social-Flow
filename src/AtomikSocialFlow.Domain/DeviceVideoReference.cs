namespace AtomikSocialFlow.Domain;

/// <summary>Where a transferred video landed on the device, plus the MediaStore identity
/// used for intent-based selection in the platform's native picker.</summary>
public sealed record DeviceVideoReference(string RemotePath, string? MediaStoreId, string? ContentUri, long SizeBytes);
