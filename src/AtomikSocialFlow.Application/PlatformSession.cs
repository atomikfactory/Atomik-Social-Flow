using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>An opaque handle to an open platform-app session on a device, returned by
/// <see cref="IMobilePlatformAutomation.OpenAppAsync" /> and threaded through the rest of the
/// automation calls for that run.</summary>
public sealed record PlatformSession(string DeviceSerial, Platform Platform);
