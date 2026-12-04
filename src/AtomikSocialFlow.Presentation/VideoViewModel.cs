using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtomikSocialFlow.Presentation;

/// <summary>Backs the video drop zone / picker (AC-V1..AC-V5): accepts exactly one dropped file,
/// probes and validates it through <see cref="SelectVideoUseCase" />, and exposes a display-ready
/// summary plus errors/warnings. Constraints come from <see cref="PlatformSelectionViewModel.SelectedCapabilities" />,
/// so a currently-selected file is re-validated whenever the platform selection changes
/// (docs/plan/09-tiktok-instagram.md §5).</summary>
public sealed partial class VideoViewModel : ObservableObject
{
    private static readonly string[] _knownVideoExtensions = [".mp4", ".mov", ".webm", ".3gp", ".avi", ".mkv", ".m4v"];

    private readonly SelectVideoUseCase _selectVideo;
    private readonly IFilePicker _filePicker;
    private readonly PlatformSelectionViewModel _platformSelection;

    /// <summary>Creates the view model.</summary>
    public VideoViewModel(SelectVideoUseCase selectVideo, IFilePicker filePicker, PlatformSelectionViewModel platformSelection)
    {
        ArgumentNullException.ThrowIfNull(platformSelection);
        _selectVideo = selectVideo;
        _filePicker = filePicker;
        _platformSelection = platformSelection;
        _platformSelection.PropertyChanged += OnPlatformSelectionChanged;
    }

    /// <summary>The probed asset, once one has been accepted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAsset))]
    private VideoAsset? _asset;

    /// <summary>True once a video has been probed (valid or not), i.e. there is something to preview.</summary>
    public bool HasAsset => Asset is not null;

    /// <summary>Clears the current selection so a new video can be dropped.</summary>
    [RelayCommand]
    private void Clear() => Reset();

    [ObservableProperty]
    private bool _isValid;

    [ObservableProperty]
    private string? _fileName;

    [ObservableProperty]
    private string? _durationText;

    [ObservableProperty]
    private string? _resolutionText;

    [ObservableProperty]
    private string? _orientationText;

    [ObservableProperty]
    private string? _sizeText;

    /// <summary>Validation error messages for the current attempt.</summary>
    public ObservableCollection<string> Errors { get; } = [];

    /// <summary>Validation warnings for the current attempt (e.g. landscape video, AC-V5).</summary>
    public ObservableCollection<string> Warnings { get; } = [];

    /// <summary>Handles a drag-and-drop of local file paths (AC-V1..AC-V3): exactly one video path
    /// is accepted; more than one, or a non-video extension, sets an error and no asset.</summary>
    public async Task AcceptDroppedPathsAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Reset();

        if (paths.Count == 0)
        {
            return;
        }

        if (paths.Count > 1)
        {
            Errors.Add("One video at a time");
            return;
        }

        var path = paths[0];
        var extension = Path.GetExtension(path);
        if (!_knownVideoExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            Errors.Add(string.Create(CultureInfo.InvariantCulture, $"Unsupported file type '{extension}'."));
            return;
        }

        await SelectAsync(path, cancellationToken);
    }

    /// <summary>Opens the native file picker and, when a file is chosen, validates it the same way
    /// as a drop.</summary>
    [RelayCommand]
    private async Task PickFileAsync(CancellationToken cancellationToken)
    {
        var path = await _filePicker.PickVideoFileAsync(cancellationToken);
        if (path is null)
        {
            return;
        }

        Reset();
        await SelectAsync(path, cancellationToken);
    }

    /// <summary>Validates the file against every selected platform's constraints (docs/plan/09 §5.1:
    /// "video validation must pass every selected platform"), each error/warning prefixed with the
    /// platform name; <see cref="IsValid" /> is true only when every selected platform's validation
    /// passes.</summary>
    private async Task SelectAsync(string path, CancellationToken cancellationToken)
    {
        VideoAsset? asset = null;
        var isValid = true;

        foreach (var capabilities in _platformSelection.SelectedCapabilitiesList)
        {
            var platformName = PlatformDisplay.Name(capabilities.Platform);
            var result = await _selectVideo.ExecuteAsync(path, capabilities.VideoConstraints, cancellationToken);
            if (result.IsFailure)
            {
                Errors.Add(result.Error.Message);
                IsValid = false;
                return;
            }

            asset ??= result.Value.Asset;
            foreach (var error in result.Value.Validation.Errors)
            {
                Errors.Add(string.Create(CultureInfo.InvariantCulture, $"{platformName}: {error.Message}"));
            }

            foreach (var warning in result.Value.Validation.Warnings)
            {
                Warnings.Add(string.Create(CultureInfo.InvariantCulture, $"{platformName}: {warning.Message}"));
            }

            isValid &= result.Value.Validation.IsValid;
        }

        Asset = asset;
        IsValid = isValid;
        UpdateSummary(asset!);
    }

    /// <summary>Re-validates the current file against the newly selected platform(s)' constraints
    /// (docs/plan/09-tiktok-instagram.md §5: "the current file is re-validated when the platform
    /// changes"). A no-op when nothing has been selected yet.</summary>
    private void OnPlatformSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PlatformSelectionViewModel.SelectedCapabilitiesList) || Asset is not { } asset)
        {
            return;
        }

        var path = asset.FilePath;
        Errors.Clear();
        Warnings.Clear();
        _ = SelectAsync(path, CancellationToken.None);
    }

    private void UpdateSummary(VideoAsset asset)
    {
        FileName = asset.FileName;
        DurationText = string.Create(
            CultureInfo.InvariantCulture, $"{(int)asset.Duration.TotalMinutes:00}:{asset.Duration.Seconds:00}");
        ResolutionText = string.Create(CultureInfo.InvariantCulture, $"{asset.Width}x{asset.Height}");
        OrientationText = asset.Orientation.ToString();
        SizeText = string.Create(CultureInfo.InvariantCulture, $"{asset.SizeBytes / 1024d / 1024d:0.0} MB");
    }

    private void Reset()
    {
        Errors.Clear();
        Warnings.Clear();
        IsValid = false;
        Asset = null;
        FileName = null;
        DurationText = null;
        ResolutionText = null;
        OrientationText = null;
        SizeText = null;
    }
}
