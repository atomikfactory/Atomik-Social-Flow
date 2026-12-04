using System.Collections.ObjectModel;
using System.ComponentModel;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtomikSocialFlow.Presentation;

/// <summary>Which platform(s) the next "Prepare Short" run targets, and how it should finish (FR-13,
/// docs/plan/09-tiktok-instagram.md §5.1/§5.2). Singleton, shared by <see cref="VideoViewModel" />,
/// <see cref="MetadataViewModel" /> and <see cref="WorkflowViewModel" /> so all three always see the
/// same choice; each re-validates or re-labels itself from its <c>PropertyChanged</c> notifications.
///
/// <para>Phase 2: several platforms may be selected at once (plus the "All" chip, which selects every
/// registered platform in one step). At least one platform stays selected at all times — unchecking
/// the last one is refused. <see cref="SelectPlatform" /> remains an exclusive single-select helper
/// (deselects every other platform) for callers, and tests, that want to switch the run to exactly
/// one platform; the Prepare page's chips toggle <see cref="PlatformChoiceViewModel.IsSelected" />
/// directly for true multi-select. <see cref="Platforms" /> is always in registry order (YouTube,
/// Instagram, TikTok), and every "selected ..." property below reflects that same order.</para></summary>
public sealed partial class PlatformSelectionViewModel : ObservableObject
{
    private readonly ISettingsStore _settingsStore;
    private bool _isApplyingSelection;
    private bool _suppressPersist = true;

    /// <summary>Creates the view model from every platform <paramref name="registry" /> knows about,
    /// selecting the first one (normally YouTube) until <see cref="LoadAsync" /> restores a persisted
    /// choice.</summary>
    public PlatformSelectionViewModel(IPlatformAutomationRegistry registry, ISettingsStore settingsStore)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(settingsStore);
        _settingsStore = settingsStore;

        Platforms = new ObservableCollection<PlatformChoiceViewModel>(registry.All().Select(c => new PlatformChoiceViewModel(c)));
        foreach (var choice in Platforms)
        {
            choice.PropertyChanged += OnChoicePropertyChanged;
        }

        if (Platforms.Count > 0)
        {
            Platforms[0].IsSelected = true;
        }

        _suppressPersist = false;
    }

    /// <summary>Every registered platform, selectable, in registry order. Several may be
    /// <see cref="PlatformChoiceViewModel.IsSelected" /> at once; at least one always is.</summary>
    public ObservableCollection<PlatformChoiceViewModel> Platforms { get; }

    /// <summary>Every selected platform, in registry order. Never empty.</summary>
    public IReadOnlyList<Platform> SelectedPlatforms => Platforms.Where(p => p.IsSelected).Select(p => p.Platform).ToList();

    /// <summary>The capabilities of every selected platform, in the same order as <see cref="SelectedPlatforms" />.</summary>
    public IReadOnlyList<PlatformCapabilities> SelectedCapabilitiesList => Platforms.Where(p => p.IsSelected).Select(p => p.Capabilities).ToList();

    /// <summary>True when more than one platform is selected (the batch "prepare on several
    /// platforms" path, docs/plan/09 §5.1/§5.2).</summary>
    public bool IsMultiSelect => SelectedPlatforms.Count > 1;

    /// <summary>The first selected platform, in registry order — the only one when exactly one is
    /// selected. Kept for single-platform call sites/tests; a multi-platform run builds one draft per
    /// entry in <see cref="SelectedPlatforms" /> instead of using this alone.</summary>
    public Platform SelectedPlatform => SelectedPlatforms[0];

    /// <summary>The capabilities of <see cref="SelectedPlatform" />.</summary>
    public PlatformCapabilities SelectedCapabilities => SelectedCapabilitiesList[0];

    /// <summary>"YouTube" / "Instagram" / "TikTok" for <see cref="SelectedPlatform" />.</summary>
    public string SelectedPlatformName => PlatformDisplay.Name(SelectedPlatform);

    /// <summary>"YouTube", "YouTube and Instagram", or "YouTube, Instagram and TikTok" — every
    /// selected platform's name, joined in registry order.</summary>
    public string SelectedPlatformsName => JoinNames(SelectedPlatforms);

    /// <summary>True when the Music card should be shown: any selected platform supports it.</summary>
    public bool ShowsMusicCard => SelectedCapabilitiesList.Any(c => c.SupportsMusicSelection);

    /// <summary>True when the Audio mix card should be shown: any selected platform supports it.</summary>
    public bool ShowsAudioMixCard => SelectedCapabilitiesList.Any(c => c.SupportsAudioMixing);

    /// <summary>The Prepare page's platform-aware intro line.</summary>
    public string IntroStatement => IsYouTubeReleaseScheduled
        ? (IsMultiSelect
            ? $"Six steps per platform. The automation drives the {SelectedPlatformsName} apps on your phone, one at a time. It stops at each review screen except YouTube's: there it sets the release time, verifies it and submits the Short as scheduled. Nothing else is published."
            : $"Six steps. The automation drives the {SelectedPlatformName} app on your phone, sets the release time, verifies it and submits the Short as scheduled. It stays not public until that time.")
        : IsMultiSelect
        ? $"Six steps per platform. The automation drives the {SelectedPlatformsName} apps on your phone, one at a time, and stops at each one's review screen — you press Publish yourself."
        : $"Six steps. The automation drives the {SelectedPlatformName} app on your phone and stops at the review screen — you press Publish yourself.";

    /// <summary>The Video card's platform-aware validation note.</summary>
    public string VideoValidationStatement => IsMultiSelect
        ? $"The file is validated against {SelectedPlatformsName}'s rules (container, duration, size, orientation) and never modified. It is copied to the phone when you press Prepare."
        : $"The file is validated against {SelectedPlatformName}'s rules (container, duration, size, orientation) and never modified. It is copied to the phone when you press Prepare.";

    /// <summary>The Music card's platform-aware search note.</summary>
    public string MusicSearchStatement => IsMultiSelect
        ? "Searched in each selected platform's sound picker as \"Artist - Title\"; if nothing matches confidently, the run pauses and asks you."
        : $"Searched in {SelectedPlatformName}'s sound picker as \"Artist - Title\"; if nothing matches confidently, the run pauses and asks you.";

    /// <summary>The Prepare card's platform-aware safety sentence.</summary>
    public string ReviewSafetyStatement => IsYouTubeReleaseScheduled
        ? (IsMultiSelect
            ? $"Stops at each of {SelectedPlatformsName}'s review screens with the Publish button visible, except YouTube: after verifying the scheduled time the app taps Upload Short itself, and the Short stays not public until then. Nothing else is published by this app."
            : "After verifying the scheduled time, the app taps Upload Short itself and the Short stays not public until then. Nothing else is published by this app.")
        : IsMultiSelect
        ? $"Stops at each of {SelectedPlatformsName}'s review screens with the Publish button visible. Nothing is ever published by this app."
        : $"Stops at {SelectedPlatformName}'s review screen with the Publish button visible. Nothing is ever published by this app.";

    /// <summary>True while the Prepare page's "Schedule YouTube release" is on and applies (set by
    /// <see cref="ScheduleReleaseViewModel" />): the safety copy then says the app submits the YouTube Short as
    /// scheduled. Never persisted.</summary>
    public bool IsYouTubeReleaseScheduled
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IntroStatement));
            OnPropertyChanged(nameof(ReviewSafetyStatement));
        }
    }

    /// <summary>The Prepare button's label: "Prepare Short" for one platform, "Prepare on N
    /// platforms" for several.</summary>
    public string PrepareButtonText => IsMultiSelect ? $"Prepare on {SelectedPlatforms.Count} platforms" : "Prepare Short";

    /// <summary>How the run ends after the review screen (FR-13). Persisted; defaults to stopping at
    /// the review screen.</summary>
    [ObservableProperty]
    private RunFinish _finish = RunFinish.StopAtReview;

    /// <summary>True when every selected platform can save a draft, i.e. whether <see cref="Finish" />
    /// may be <see cref="RunFinish.SaveDraft" /> (docs/plan/09 §5.1: "Finish: CanSaveDraft when every
    /// selected platform supports drafts").</summary>
    public bool CanSaveDraft => SelectedCapabilitiesList.Count > 0 && SelectedCapabilitiesList.All(c => c.SupportsDrafts);

    partial void OnFinishChanged(RunFinish value)
    {
        // FR-20: a scheduled release is a per-run choice made on the Prepare page's schedule section, never a
        // remembered setting; it can neither be chosen here nor come back from a saved settings file.
        if (value == RunFinish.ScheduleRelease)
        {
            Finish = RunFinish.StopAtReview;
            return;
        }

        if (!_suppressPersist)
        {
            _ = PersistAsync();
        }
    }

    /// <summary>Selects only <paramref name="platform" />, deselecting every other one: an exclusive
    /// single-select helper for callers (and tests) that want to switch the run to exactly one
    /// platform. A platform not in <see cref="Platforms" /> is ignored.</summary>
    public void SelectPlatform(Platform platform)
    {
        var match = Platforms.FirstOrDefault(c => c.Platform == platform);
        if (match is null)
        {
            return;
        }

        ApplySelection(choice => ReferenceEquals(choice, match));
    }

    /// <summary>Selects every registered platform (the "All" chip, docs/plan/09 §5.1).</summary>
    public void SelectAllPlatforms() => ApplySelection(_ => true);

    /// <summary>Command backing the Prepare page's "All" chip.</summary>
    [RelayCommand]
    private void SelectAll() => SelectAllPlatforms();

    private void ApplySelection(Func<PlatformChoiceViewModel, bool> isSelected)
    {
        _isApplyingSelection = true;
        try
        {
            foreach (var choice in Platforms)
            {
                choice.IsSelected = isSelected(choice);
            }
        }
        finally
        {
            _isApplyingSelection = false;
        }

        EnsureFinishIsSupported();
        RaiseSelectionChanged();

        if (!_suppressPersist)
        {
            _ = PersistAsync();
        }
    }

    /// <summary>Restores the persisted platform(s)/finish choice, ignoring any platform no longer
    /// registered (backward-compatible with a settings file saved before this platform existed, or
    /// with one that no longer registers a platform the file remembers). Falls back to the
    /// constructor's default (the first registered platform) when none of the persisted platforms is
    /// still registered.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var result = await _settingsStore.LoadAsync(cancellationToken);
        if (result.IsFailure)
        {
            return;
        }

        _suppressPersist = true;
        try
        {
            if (result.Value.LastPlatforms is { Count: > 0 } lastPlatforms)
            {
                var matched = new HashSet<Platform>(lastPlatforms.Where(p => Platforms.Any(c => c.Platform == p)));
                if (matched.Count > 0)
                {
                    ApplySelectionWithoutPersisting(choice => matched.Contains(choice.Platform));
                }
            }

            Finish = result.Value.LastFinish;
            EnsureFinishIsSupported();
        }
        finally
        {
            _suppressPersist = false;
        }
    }

    private void ApplySelectionWithoutPersisting(Func<PlatformChoiceViewModel, bool> isSelected)
    {
        _isApplyingSelection = true;
        try
        {
            foreach (var choice in Platforms)
            {
                choice.IsSelected = isSelected(choice);
            }
        }
        finally
        {
            _isApplyingSelection = false;
        }

        EnsureFinishIsSupported();
        RaiseSelectionChanged();
    }

    /// <summary>Reacts to a chip's <see cref="PlatformChoiceViewModel.IsSelected" /> being toggled
    /// directly (the Prepare page's multi-select chips): keeps at least one platform selected — an
    /// attempt to uncheck the last remaining one is reverted — and otherwise leaves every other
    /// platform's selection alone, so several chips can be checked at once.</summary>
    private void OnChoicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isApplyingSelection || e.PropertyName != nameof(PlatformChoiceViewModel.IsSelected) || sender is not PlatformChoiceViewModel choice)
        {
            return;
        }

        if (!choice.IsSelected && Platforms.All(p => !p.IsSelected))
        {
            _isApplyingSelection = true;
            try
            {
                choice.IsSelected = true;
            }
            finally
            {
                _isApplyingSelection = false;
            }

            return;
        }

        EnsureFinishIsSupported();
        RaiseSelectionChanged();

        if (!_suppressPersist)
        {
            _ = PersistAsync();
        }
    }

    private void RaiseSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedPlatforms));
        OnPropertyChanged(nameof(SelectedCapabilitiesList));
        OnPropertyChanged(nameof(IsMultiSelect));
        OnPropertyChanged(nameof(SelectedPlatform));
        OnPropertyChanged(nameof(SelectedCapabilities));
        OnPropertyChanged(nameof(SelectedPlatformName));
        OnPropertyChanged(nameof(SelectedPlatformsName));
        OnPropertyChanged(nameof(CanSaveDraft));
        OnPropertyChanged(nameof(ShowsMusicCard));
        OnPropertyChanged(nameof(ShowsAudioMixCard));
        OnPropertyChanged(nameof(IntroStatement));
        OnPropertyChanged(nameof(VideoValidationStatement));
        OnPropertyChanged(nameof(MusicSearchStatement));
        OnPropertyChanged(nameof(ReviewSafetyStatement));
        OnPropertyChanged(nameof(PrepareButtonText));
    }

    /// <summary>Saving a draft is only possible when every selected platform supports it
    /// (<see cref="ShortDraft.Create" /> would otherwise reject the run): selecting a platform without
    /// drafts falls back to stopping at the review screen instead of failing later.</summary>
    private void EnsureFinishIsSupported()
    {
        if (Finish == RunFinish.SaveDraft && !CanSaveDraft)
        {
            Finish = RunFinish.StopAtReview;
        }
    }

    private async Task PersistAsync()
    {
        var loadResult = await _settingsStore.LoadAsync(CancellationToken.None);
        if (loadResult.IsFailure)
        {
            return;
        }

        var updated = loadResult.Value with { LastPlatforms = SelectedPlatforms, LastFinish = Finish };
        await _settingsStore.SaveAsync(updated, CancellationToken.None);
    }

    private static string JoinNames(IReadOnlyList<Platform> platforms)
    {
        var names = platforms.Select(PlatformDisplay.Name).ToList();
        return names.Count switch
        {
            0 => string.Empty,
            1 => names[0],
            2 => $"{names[0]} and {names[1]}",
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        };
    }
}
