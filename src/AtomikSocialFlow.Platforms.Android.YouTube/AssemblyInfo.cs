using System.Runtime.CompilerServices;

// Grants the test project access to internal helpers (ScheduleWallClock, the schedule page objects) that are implementation
// details behind IMobilePlatformAutomation.
[assembly: InternalsVisibleTo("AtomikSocialFlow.Platforms.Android.YouTube.Tests")]
