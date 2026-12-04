using System.ComponentModel;
using System.Globalization;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtomikSocialFlow.Presentation;

/// <summary>Backs the Title/Caption fields with live validation against every selected platform's
/// <see cref="PlatformCapabilities" /> (AC-M1, docs/plan/09-tiktok-instagram.md §5): the Title box is
/// shown only when a selected platform has a separate description field (YouTube) and holds that
/// platform's title; the Caption box (bound to <see cref="Description" />, kept for backward
/// compatibility with existing bindings/tests) is always shown and is used as YouTube's description
/// as well as every caption-only platform's caption. <see cref="IsValid" /> is true only when every
/// selected platform's rules are satisfied. Re-validates and re-labels itself whenever
/// <see cref="PlatformSelectionViewModel" />'s selection changes.</summary>
public sealed partial class MetadataViewModel : ObservableObject
{
    private readonly SetMetadataUseCase _setMetadata;
    private readonly PlatformSelectionViewModel _platformSelection;

    /// <summary>Creates the view model, reading capabilities from <paramref name="platformSelection" />.</summary>
    public MetadataViewModel(SetMetadataUseCase setMetadata, PlatformSelectionViewModel platformSelection)
    {
        ArgumentNullException.ThrowIfNull(platformSelection);
        _setMetadata = setMetadata;
        _platformSelection = platformSelection;
        _platformSelection.PropertyChanged += OnPlatformSelectionChanged;
        Validate();
    }

    private IReadOnlyList<PlatformCapabilities> Capabilities => _platformSelection.SelectedCapabilitiesList;

    private List<PlatformCapabilities> DescriptionCapablePlatforms => Capabilities.Where(c => c.SupportsDescription).ToList();

    [ObservableProperty]
    private string _title = string.Empty;

    /// <summary>The Caption/Description box's text: YouTube's description, and every caption-only
    /// platform's caption (its "title" in <see cref="PublishMetadata" /> terms).</summary>
    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private string? _titleError;

    /// <summary>One prefixed message per selected platform whose length rule the Caption/Description
    /// box's text violates (docs/plan/09 §5.1, e.g. "Instagram: caption exceeds 2,200 characters"),
    /// or unprefixed ("Description exceeds 5000 characters.") when exactly one platform is selected.</summary>
    public IReadOnlyList<string> DescriptionErrors { get; private set; } = [];

    /// <summary>The first (or only) <see cref="DescriptionErrors" /> entry, or null when there is
    /// none — a convenience for a single error-line binding.</summary>
    public string? DescriptionError => DescriptionErrors.Count > 0 ? DescriptionErrors[0] : null;

    [ObservableProperty]
    private bool _isValid;

    // CA1822: kept as instance properties (not static) so a XAML {Binding Metadata.TitleLabel} path
    // resolves them, even though phase 2's Title box only ever shows YouTube's fixed "Title" label.
#pragma warning disable CA1822
    /// <summary>"Title": the Title box is only ever shown for a platform with a separate title (see
    /// <see cref="ShowsTitle" />), so its label never varies.</summary>
    public string TitleLabel => "Title";

    /// <summary>The title box's placeholder text.</summary>
    public string TitlePlaceholder => "What is this Short about?";
#pragma warning restore CA1822

    /// <summary>True when the Title box should be shown: any selected platform has a separate
    /// description field (YouTube) and therefore needs a distinct title.</summary>
    public bool ShowsTitle => DescriptionCapablePlatforms.Count > 0;

    /// <summary>"Description" when exactly one platform is selected and it has a separate description
    /// field (YouTube alone); "Caption" when several platforms are selected, or the single selected
    /// platform has no description field (docs/plan/09 §5.1).</summary>
    public string DescriptionLabel =>
        Capabilities.Count == 1 && Capabilities[0].SupportsDescription ? "Description" : "Caption";

    /// <summary>The Caption/Description box's placeholder text, matching <see cref="DescriptionLabel" />.</summary>
    public string DescriptionPlaceholder => DescriptionLabel == "Description"
        ? "Optional. #shorts and hashtags go here."
        : "Write a caption and add hashtags…";

    /// <summary>Characters remaining before <see cref="Title" /> hits the strictest limit among the
    /// description-capable selected platforms (may go negative); 0 when <see cref="ShowsTitle" /> is false.</summary>
    public int TitleRemaining => DescriptionCapablePlatforms.Count == 0
        ? 0
        : DescriptionCapablePlatforms.Min(c => c.TitleMaxLength) - Title.Length;

    /// <summary>Characters remaining before <see cref="Description" /> hits the strictest limit among
    /// every selected platform (may go negative); 0 when nothing is selected.</summary>
    public int DescriptionRemaining => Capabilities.Count == 0
        ? 0
        : Capabilities.Min(c => LimitFor(c)) - Description.Length;

    partial void OnTitleChanged(string value) => Validate();

    partial void OnDescriptionChanged(string value) => Validate();

    private void OnPlatformSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PlatformSelectionViewModel.SelectedCapabilitiesList))
        {
            return;
        }

        OnPropertyChanged(nameof(TitleLabel));
        OnPropertyChanged(nameof(TitlePlaceholder));
        OnPropertyChanged(nameof(ShowsTitle));
        OnPropertyChanged(nameof(DescriptionLabel));
        OnPropertyChanged(nameof(DescriptionPlaceholder));
        Validate();
    }

    private void Validate()
    {
        var capabilities = Capabilities;
        var isMulti = capabilities.Count > 1;

        ValidateTitle();
        ValidateDescription(capabilities, isMulti);

        IsValid = TitleError is null && DescriptionErrors.Count == 0;
        OnPropertyChanged(nameof(TitleRemaining));
        OnPropertyChanged(nameof(DescriptionRemaining));
    }

    private void ValidateTitle()
    {
        var descriptionCapable = DescriptionCapablePlatforms;
        if (descriptionCapable.Count == 0)
        {
            TitleError = null;
            return;
        }

        var trimmedTitle = Title.Trim();
        var minTitleMax = descriptionCapable.Min(c => c.TitleMaxLength);
        TitleError = trimmedTitle.Length == 0
            ? "Title cannot be empty."
            : trimmedTitle.Length > minTitleMax
                ? string.Create(CultureInfo.InvariantCulture, $"Title exceeds {minTitleMax} characters.")
                : null;
    }

    private void ValidateDescription(IReadOnlyList<PlatformCapabilities> capabilities, bool isMulti)
    {
        var normalizedDescription = Description.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        var errors = new List<string>();

        foreach (var platformCapabilities in capabilities)
        {
            if (!platformCapabilities.SupportsDescription && normalizedDescription.Length == 0)
            {
                // The Caption box doubles as this platform's title (PublishMetadata.Create rejects an
                // empty title), so it cannot be left empty while a caption-only platform is selected.
                errors.Add(FormatDescriptionError(platformCapabilities, "caption cannot be empty", isMulti));
                continue;
            }

            var limit = LimitFor(platformCapabilities);
            if (normalizedDescription.Length > limit)
            {
                var limitText = isMulti ? limit.ToString("N0", CultureInfo.InvariantCulture) : limit.ToString(CultureInfo.InvariantCulture);
                var fieldWord = FieldWord(platformCapabilities);
                errors.Add(FormatDescriptionError(platformCapabilities, $"{fieldWord} exceeds {limitText} characters", isMulti));
            }
        }

        DescriptionErrors = errors;
        OnPropertyChanged(nameof(DescriptionErrors));
        OnPropertyChanged(nameof(DescriptionError));
    }

    private static string FormatDescriptionError(PlatformCapabilities capabilities, string lowerCaseMessage, bool isMulti) =>
        isMulti
            ? string.Create(CultureInfo.InvariantCulture, $"{PlatformDisplay.Name(capabilities.Platform)}: {lowerCaseMessage}.")
            : char.ToUpperInvariant(lowerCaseMessage[0]) + lowerCaseMessage[1..] + ".";

    private static string FieldWord(PlatformCapabilities capabilities) => capabilities.SupportsDescription ? "description" : "caption";

    private static int LimitFor(PlatformCapabilities capabilities) =>
        capabilities.SupportsDescription ? capabilities.DescriptionMaxLength : capabilities.TitleMaxLength;

    /// <summary>Builds validated <see cref="PublishMetadata" /> for the currently selected platform
    /// (the single-platform run path), or null when <see cref="IsValid" /> is false.</summary>
    public PublishMetadata? Build() => BuildFor(_platformSelection.SelectedCapabilities);

    /// <summary>Builds validated <see cref="PublishMetadata" /> for <paramref name="capabilities" />
    /// (one entry of a multi-platform batch, docs/plan/09 §5.1): a platform with a separate
    /// description field (YouTube) gets <see cref="Title" /> + <see cref="Description" />; a
    /// caption-only platform gets <see cref="Description" /> as its title and an empty description.
    /// Returns null when the result is invalid for that platform.</summary>
    public PublishMetadata? BuildFor(PlatformCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        var title = capabilities.SupportsDescription ? Title : Description;
        var description = capabilities.SupportsDescription ? Description : string.Empty;
        var result = _setMetadata.Execute(title, description, capabilities);
        return result.IsSuccess ? result.Value : null;
    }
}
