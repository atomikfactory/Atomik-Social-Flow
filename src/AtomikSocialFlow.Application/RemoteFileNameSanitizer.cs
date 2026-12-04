using System.Globalization;
using System.Text;

namespace AtomikSocialFlow.Application;

/// <summary>Builds a safe, unique remote file name for a video pushed to the device: keeps
/// <c>[A-Za-z0-9._-]</c>, replaces everything else with '_', collapses consecutive replacements,
/// and appends a short unique suffix to avoid collisions.</summary>
public static class RemoteFileNameSanitizer
{
    /// <summary>Replaces every character outside <c>[A-Za-z0-9._-]</c> with '_', collapsing runs of
    /// consecutive underscores produced this way into one.</summary>
    public static string Sanitize(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        var builder = new StringBuilder(fileName.Length);
        var previousWasUnderscore = false;
        foreach (var c in fileName)
        {
            var allowed = IsAllowed(c);
            if (allowed)
            {
                builder.Append(c);
                previousWasUnderscore = false;
            }
            else if (!previousWasUnderscore)
            {
                builder.Append('_');
                previousWasUnderscore = true;
            }
        }

        return builder.ToString();
    }

    /// <summary>Sanitizes <paramref name="fileName" /> and inserts a short unique suffix before the
    /// extension, so repeated calls with the same input never collide.</summary>
    public static string BuildUniqueRemoteFileName(string fileName)
    {
        var sanitized = Sanitize(fileName);
        var extension = Path.GetExtension(sanitized);
        var stem = extension.Length > 0 ? sanitized[..^extension.Length] : sanitized;
        var suffix = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..8];
        return string.Create(CultureInfo.InvariantCulture, $"{stem}_{suffix}{extension}");
    }

    private static bool IsAllowed(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-';
}
