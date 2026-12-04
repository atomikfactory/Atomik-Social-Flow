namespace AtomikSocialFlow.Platforms.Android.Selectors;

/// <summary>A named, orderable set of strategies for finding one node, plus whether acting on it
/// is forbidden (e.g. Upload/Publish/Save-draft controls, per publish-safety, R9/AC-Y8). <paramref name="ReleaseControl" />
/// marks the one forbidden selector that <see cref="UiDriver.TapAuthorizedAsync" /> may tap with a fresh
/// <see cref="ReleaseAuthorization" /> (docs/plan/12 §3); the catalog loader only accepts it on a forbidden selector whose
/// strategies are all exact id/text/content-description matches.</summary>
public sealed record SelectorDefinition(string Name, bool Forbidden, IReadOnlyList<SelectorStrategy> Strategies, bool ReleaseControl = false);
