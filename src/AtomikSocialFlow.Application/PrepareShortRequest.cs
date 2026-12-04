using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>The input to a "Prepare Short" run: the device to run against and the validated draft
/// to prepare. Device connection and video validation are expected to have already happened via
/// <see cref="ConnectDeviceUseCase" /> and <see cref="SelectVideoUseCase" />.</summary>
public sealed record PrepareShortRequest(string DeviceSerial, ShortDraft Draft);
