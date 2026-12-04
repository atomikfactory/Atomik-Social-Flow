using System.Globalization;

namespace AtomikSocialFlow.Domain;

/// <summary>Pure rule evaluation of a <see cref="VideoAsset" /> against <see cref="VideoConstraints" />.
/// File existence/readability are passed in as facts rather than probed here, so this stays testable
/// without touching the file system.</summary>
public static class VideoValidator
{
    /// <summary>Validates <paramref name="asset" /> against <paramref name="constraints" />, given
    /// externally-probed <paramref name="fileExists" />/<paramref name="isReadable" /> facts.</summary>
    public static VideoValidationResult Validate(VideoAsset asset, VideoConstraints constraints, bool fileExists, bool isReadable)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(constraints);

        var errors = new List<ValidationIssue>();
        var warnings = new List<ValidationIssue>();

        if (!fileExists)
        {
            errors.Add(new ValidationIssue("Video.NotFound", "The video file does not exist.", ValidationSeverity.Error));
        }
        else if (!isReadable)
        {
            errors.Add(new ValidationIssue("Video.NotReadable", "The video file cannot be read.", ValidationSeverity.Error));
        }

        if (!ContainsOrdinalIgnoreCase(constraints.AllowedContainers, asset.Container))
        {
            errors.Add(new ValidationIssue(
                "Video.UnsupportedContainer",
                string.Create(CultureInfo.InvariantCulture, $"Container '{asset.Container}' is not supported."),
                ValidationSeverity.Error));
        }

        if (asset.Duration > constraints.MaxDuration)
        {
            errors.Add(new ValidationIssue(
                "Video.DurationExceeded",
                string.Create(CultureInfo.InvariantCulture, $"Duration {asset.Duration} exceeds the maximum of {constraints.MaxDuration}."),
                ValidationSeverity.Error));
        }

        if (asset.SizeBytes > constraints.MaxFileSizeBytes)
        {
            warnings.Add(new ValidationIssue(
                "Video.FileTooLarge",
                string.Create(CultureInfo.InvariantCulture, $"File size {asset.SizeBytes} exceeds the recommended maximum of {constraints.MaxFileSizeBytes} bytes."),
                ValidationSeverity.Warning));
        }

        if (Math.Min(asset.Width, asset.Height) < constraints.MinShortSide)
        {
            warnings.Add(new ValidationIssue(
                "Video.TooSmall",
                string.Create(CultureInfo.InvariantCulture, $"The shorter side is below the recommended {constraints.MinShortSide}px."),
                ValidationSeverity.Warning));
        }

        if (constraints.RequireVertical && asset.Orientation != VideoOrientation.Portrait)
        {
            warnings.Add(new ValidationIssue("Video.NotVertical", "The video is not vertical.", ValidationSeverity.Warning));
        }

        return new VideoValidationResult(errors.Count == 0, errors, warnings);
    }

    private static bool ContainsOrdinalIgnoreCase(IReadOnlyList<string> values, string value)
    {
        foreach (var candidate in values)
        {
            if (string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
