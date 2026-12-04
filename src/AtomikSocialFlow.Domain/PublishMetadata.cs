namespace AtomikSocialFlow.Domain;

/// <summary>A short's title and description, validated against a platform's
/// <see cref="PlatformCapabilities" /> before construction succeeds.</summary>
public sealed record PublishMetadata
{
    private PublishMetadata(string title, string description)
    {
        Title = title;
        Description = description;
    }

    /// <summary>The trimmed, non-empty title.</summary>
    public string Title { get; }

    /// <summary>The trimmed description with line endings normalized to LF. May be empty.</summary>
    public string Description { get; }

    /// <summary>Validates and normalizes <paramref name="title" />/<paramref name="description" /> against
    /// <paramref name="capabilities" />: trims whitespace, normalizes CRLF to LF, rejects an empty title,
    /// and enforces the platform's length limits.</summary>
    public static Result<PublishMetadata> Create(string? title, string? description, PlatformCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);

        var normalizedTitle = Normalize(title);
        var normalizedDescription = Normalize(description);

        if (normalizedTitle.Length == 0)
        {
            return new Error("Metadata.TitleEmpty", "Title cannot be empty.");
        }

        if (capabilities.SupportsTitle && normalizedTitle.Length > capabilities.TitleMaxLength)
        {
            return new Error("Metadata.TitleTooLong", $"Title exceeds {capabilities.TitleMaxLength} characters.");
        }

        if (capabilities.SupportsDescription && normalizedDescription.Length > capabilities.DescriptionMaxLength)
        {
            return new Error(
                "Metadata.DescriptionTooLong", $"Description exceeds {capabilities.DescriptionMaxLength} characters.");
        }

        return new PublishMetadata(normalizedTitle, normalizedDescription);
    }

    // The WinUI multi-line TextBox writes a lone '\r' for Enter (never "\r\n"), so a plain "\r\n" -> "\n"
    // replacement alone would leave every real line break behind; the second replace mops up whatever
    // lone '\r' remains (docs/plan/10-pixel-11-field-fixes.md, F2).
    private static string Normalize(string? value) =>
        (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
}
