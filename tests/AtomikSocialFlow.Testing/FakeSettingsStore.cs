using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>An in-memory <see cref="ISettingsStore" /> seeded with <see cref="AppSettings.CreateDefault" />.</summary>
public sealed class FakeSettingsStore : ISettingsStore
{
    private AppSettings _settings = AppSettings.CreateDefault();

    /// <summary>Replaces the current settings without going through <see cref="SaveAsync" />, for test setup.</summary>
    public void Seed(AppSettings settings) => _settings = settings;

    /// <inheritdoc />
    public Task<Result<AppSettings>> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Result<AppSettings>.Success(_settings));

    /// <inheritdoc />
    public Task<Result> SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        _settings = settings;
        return Task.FromResult(Result.Success());
    }
}
