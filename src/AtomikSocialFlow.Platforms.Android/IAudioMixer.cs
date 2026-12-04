using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android;

/// <summary>Applies an <see cref="AudioMix" /> through a platform's native volume controls (the
/// volume sheet must already be open) and verifies it by reading the sliders back.</summary>
public interface IAudioMixer
{
    /// <summary>Applies <paramref name="mix" /> via <paramref name="ui" /> and returns
    /// <see cref="AudioMixOutcome.Applied" /> only once the read-back matches.</summary>
    Task<Result<AudioMixOutcome>> ApplyAsync(UiDriver ui, AudioMix mix, CancellationToken cancellationToken);
}
