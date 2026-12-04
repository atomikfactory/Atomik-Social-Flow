using System.Runtime.CompilerServices;

// Grants the test project access to internal types (DTO shapes, the ffprobe JSON parser, the
// dumpsys versionName parser, ...) that are implementation details behind the public
// IMusicCatalog/ISettingsStore/IWorkflowStateStore/IDiagnosticsCollector/IVideoProbe surface.
[assembly: InternalsVisibleTo("AtomikSocialFlow.Infrastructure.Tests")]
