using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Presentation;

/// <summary>Records a named UI fixture (hierarchy.xml, screenshot.png, activity.txt) for the
/// diagnostics page's "Record fixture" button (AC-X2). The real implementation is delivered later
/// by Infrastructure; this seam lets <see cref="DiagnosticsViewModel" /> compile and be tested now.</summary>
public interface IFixtureRecorder
{
    /// <summary>Records the current screen on <paramref name="serial" /> under <paramref name="screenName" />,
    /// returning the folder it was written to.</summary>
    Task<Result<string>> RecordAsync(string serial, string screenName, CancellationToken cancellationToken);
}
