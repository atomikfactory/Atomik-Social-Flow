using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Selectors;

/// <summary>The node a <see cref="SelectorResolver" /> found, plus which strategy matched it (for logs).</summary>
public sealed record SelectorResolution(UiNode Node, SelectorStrategy MatchedStrategy);
