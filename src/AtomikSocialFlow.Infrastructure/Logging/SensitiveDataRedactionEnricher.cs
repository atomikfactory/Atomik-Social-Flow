using Serilog.Core;
using Serilog.Events;

namespace AtomikSocialFlow.Infrastructure.Logging;

/// <summary>
/// Masks the value of any structured log property whose name contains "token", "password",
/// "secret", "authorization", or "cookie" (case-insensitive) with <c>"***"</c>. Applied to every
/// log event so a stray <c>{Token}</c>/<c>{Password}</c> argument can never reach the log file
/// (NFR-04).
/// </summary>
public sealed class SensitiveDataRedactionEnricher : ILogEventEnricher
{
    private static readonly string[] _sensitiveNameFragments = ["token", "password", "secret", "authorization", "cookie"];
    private static readonly LogEventPropertyValue _redactedValue = new ScalarValue("***");

    /// <inheritdoc />
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);

        List<string>? sensitiveKeys = null;
        foreach (var property in logEvent.Properties)
        {
            if (IsSensitive(property.Key))
            {
                (sensitiveKeys ??= []).Add(property.Key);
            }
        }

        if (sensitiveKeys is null)
        {
            return;
        }

        foreach (var key in sensitiveKeys)
        {
            logEvent.AddOrUpdateProperty(new LogEventProperty(key, _redactedValue));
        }
    }

    private static bool IsSensitive(string propertyName) =>
        _sensitiveNameFragments.Any(fragment => propertyName.Contains(fragment, StringComparison.OrdinalIgnoreCase));
}
