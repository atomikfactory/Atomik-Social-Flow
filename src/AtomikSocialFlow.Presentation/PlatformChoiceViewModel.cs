using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtomikSocialFlow.Presentation;

/// <summary>One selectable platform in <see cref="PlatformSelectionViewModel.Platforms" />: its
/// capabilities, the display strings the Prepare page's chip uses, and whether it is currently
/// chosen for the run.</summary>
public sealed partial class PlatformChoiceViewModel : ObservableObject
{
    /// <summary>Creates a choice from a registered platform's capabilities.</summary>
    public PlatformChoiceViewModel(PlatformCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        Capabilities = capabilities;
    }

    /// <summary>The platform this choice represents.</summary>
    public Platform Platform => Capabilities.Platform;

    /// <summary>This platform's capabilities, as returned by <see cref="IPlatformAutomationRegistry.All" />.</summary>
    public PlatformCapabilities Capabilities { get; }

    /// <summary>"YouTube" / "Instagram" / "TikTok".</summary>
    public string DisplayName => PlatformDisplay.Name(Platform);

    /// <summary>"Short" / "Reel" / "TikTok".</summary>
    public string ShortFormNoun => PlatformDisplay.ShortFormNoun(Platform);

    /// <summary>"Shorts creator" / "Reels editor" / "editor".</summary>
    public string CreatorName => PlatformDisplay.CreatorName(Platform);

    /// <summary>True when this is one of the platform(s) the next "Prepare Short" run targets.
    /// Several choices may be selected at once (docs/plan/09-tiktok-instagram.md §5.1); at least one
    /// always is, which <see cref="PlatformSelectionViewModel" /> enforces by reverting an attempt to
    /// uncheck the last remaining one.</summary>
    [ObservableProperty]
    private bool _isSelected;
}
