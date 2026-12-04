using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>A builder for <see cref="DeviceInfo" /> with Pixel-shaped defaults, so tests only
/// override what they care about.</summary>
public static class FakeDevice
{
    /// <summary>The default serial used when none is supplied.</summary>
    public const string DefaultSerial = "FAKE0001";

    /// <summary>Builds a connected, authorized device with sensible defaults.</summary>
    public static DeviceInfo Pixel(
        string serial = DefaultSerial,
        string model = "Pixel 8",
        string manufacturer = "Google",
        string androidVersion = "17",
        int sdkLevel = 37,
        DeviceState state = DeviceState.Device,
        string transportId = "1") =>
        new(serial, model, manufacturer, androidVersion, sdkLevel, state, transportId);
}
