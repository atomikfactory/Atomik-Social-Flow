using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Builds validated <see cref="PublishMetadata" /> from raw title/description input.</summary>
// CA1822: kept as an instance method (not static) for symmetry with the other use case classes and
// DI registration, even though this one currently has no dependencies to inject.
#pragma warning disable CA1822
public sealed class SetMetadataUseCase
{
    /// <summary>Validates and normalizes <paramref name="title" />/<paramref name="description" /> against <paramref name="capabilities" />.</summary>
    public Result<PublishMetadata> Execute(string? title, string? description, PlatformCapabilities capabilities) =>
        PublishMetadata.Create(title, description, capabilities);
}
#pragma warning restore CA1822
