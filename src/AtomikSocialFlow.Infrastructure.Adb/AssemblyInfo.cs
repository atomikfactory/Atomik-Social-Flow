using System.Runtime.CompilerServices;

// Grants the test projects access to internal types (IAdbProcessRunner, parsers, ShellCommandRenderer,
// AdbTextEscaper, MediaStoreCommands, ...) that are implementation details behind the public
// IAdbClient/IAdbLocator/IDeviceService/IVideoTransferService surface.
[assembly: InternalsVisibleTo("AtomikSocialFlow.Infrastructure.Adb.Tests")]
[assembly: InternalsVisibleTo("AtomikSocialFlow.Testing")]
[assembly: InternalsVisibleTo("AtomikSocialFlow.Integration.Tests")]
