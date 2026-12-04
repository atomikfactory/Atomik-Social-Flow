using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtomikSocialFlow.Presentation;

/// <summary>Backs the music catalog (AC-C1..AC-C4): the full track list with a live search filter,
/// add / edit / remove, JSON import and export, and the track picked for the next run.
/// Shared by the Prepare step's picker dialog and the Music catalog page.</summary>
public sealed partial class MusicViewModel : ObservableObject
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly IMusicCatalog _catalog;
    private readonly IFilePicker _filePicker;

    /// <summary>Creates the view model.</summary>
    public MusicViewModel(IMusicCatalog catalog, IFilePicker? filePicker = null)
    {
        _catalog = catalog;
        _filePicker = filePicker ?? new NoFilePicker();
    }

    /// <summary>Every catalog track, in catalog order.</summary>
    public ObservableCollection<MusicTrack> Tracks { get; } = [];

    /// <summary>The tracks matching <see cref="SearchText" /> (all of them when it is blank).</summary>
    public ObservableCollection<MusicTrack> FilteredTracks { get; } = [];

    /// <summary>The track the next run will search for in YouTube's sound picker; null keeps the original audio.</summary>
    [ObservableProperty]
    private MusicTrack? _selectedTrack;

    [ObservableProperty]
    private string? _newArtist;

    [ObservableProperty]
    private string? _newTitle;

    [ObservableProperty]
    private string? _error;

    /// <summary>Confirmation of the last import/export, cleared on the next action.</summary>
    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>The track being edited on the catalog page, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private MusicTrack? _editingTrack;

    [ObservableProperty]
    private string? _editArtist;

    [ObservableProperty]
    private string? _editTitle;

    /// <summary>True while a track is being edited.</summary>
    public bool IsEditing => EditingTrack is not null;

    /// <summary>True when the catalog has no tracks at all (empty-state hint).</summary>
    public bool IsEmpty => Tracks.Count == 0;

    /// <summary>"N tracks" for the page header.</summary>
    public string CountText => Tracks.Count == 1 ? "1 track" : $"{Tracks.Count} tracks";

    /// <summary>"Artist - Title" for <see cref="SelectedTrack" />, or null when nothing is selected.</summary>
    public string? SelectedTrackDisplay => SelectedTrack?.DisplayName;

    partial void OnSelectedTrackChanged(MusicTrack? value) => OnPropertyChanged(nameof(SelectedTrackDisplay));

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    /// <summary>Reloads <see cref="Tracks" /> from the catalog.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var result = await _catalog.GetAllAsync(cancellationToken);
        Tracks.Clear();
        if (result.IsSuccess)
        {
            foreach (var track in result.Value)
            {
                Tracks.Add(track);
            }
        }

        OnTracksChanged();
    }

    /// <summary>Adds a track built from <see cref="NewArtist" />/<see cref="NewTitle" /> and selects
    /// it for the next run ("Add and use this track" in the Prepare page's picker); rejects blank
    /// artist or title (AC-C2).</summary>
    [RelayCommand]
    private Task AddTrackAsync(CancellationToken cancellationToken) => AddNewTrackAsync(selectAfterAdd: true, cancellationToken);

    /// <summary>Adds a track built from <see cref="NewArtist" />/<see cref="NewTitle" /> to the catalog
    /// without touching the track picked for the next run (the Music catalog page's "Add": managing the
    /// list must not change what the Prepare page is about to use).</summary>
    [RelayCommand]
    private Task AddToCatalogAsync(CancellationToken cancellationToken) => AddNewTrackAsync(selectAfterAdd: false, cancellationToken);

    private async Task AddNewTrackAsync(bool selectAfterAdd, CancellationToken cancellationToken)
    {
        Error = null;
        StatusMessage = null;
        if (string.IsNullOrWhiteSpace(NewArtist) || string.IsNullOrWhiteSpace(NewTitle))
        {
            Error = "Artist and title are required.";
            return;
        }

        var track = new MusicTrack(Guid.NewGuid().ToString(), NewArtist.Trim(), NewTitle.Trim());
        var result = await _catalog.AddAsync(track, cancellationToken);
        if (result.IsFailure)
        {
            Error = result.Error.Message;
            return;
        }

        Tracks.Add(result.Value);
        OnTracksChanged();
        if (selectAfterAdd)
        {
            SelectedTrack = result.Value;
        }

        NewArtist = null;
        NewTitle = null;
    }

    /// <summary>Removes <paramref name="track" /> from the catalog.</summary>
    [RelayCommand]
    private async Task RemoveTrackAsync(MusicTrack? track, CancellationToken cancellationToken)
    {
        if (track is null)
        {
            return;
        }

        Error = null;
        var result = await _catalog.RemoveAsync(track.TrackId, cancellationToken);
        if (result.IsFailure)
        {
            Error = result.Error.Message;
            return;
        }

        Tracks.Remove(track);
        OnTracksChanged();
        if (Equals(SelectedTrack, track))
        {
            SelectedTrack = null;
        }

        if (Equals(EditingTrack, track))
        {
            CancelEdit();
        }
    }

    /// <summary>Starts editing <paramref name="track" />'s artist and title.</summary>
    [RelayCommand]
    private void BeginEdit(MusicTrack? track)
    {
        if (track is null)
        {
            return;
        }

        EditingTrack = track;
        EditArtist = track.Artist;
        EditTitle = track.Title;
        Error = null;
    }

    /// <summary>Cancels the current edit.</summary>
    [RelayCommand]
    private void CancelEdit()
    {
        EditingTrack = null;
        EditArtist = null;
        EditTitle = null;
    }

    /// <summary>Saves the edited artist/title, keeping the track id, aliases and platform references.</summary>
    [RelayCommand]
    private async Task SaveEditAsync(CancellationToken cancellationToken)
    {
        if (EditingTrack is not { } original)
        {
            return;
        }

        Error = null;
        if (string.IsNullOrWhiteSpace(EditArtist) || string.IsNullOrWhiteSpace(EditTitle))
        {
            Error = "Artist and title are required.";
            return;
        }

        var updated = new MusicTrack(original.TrackId, EditArtist.Trim(), EditTitle.Trim(), original.PlatformReferences, original.Aliases, original.Album, original.Notes);
        var removed = await _catalog.RemoveAsync(original.TrackId, cancellationToken);
        if (removed.IsFailure)
        {
            Error = removed.Error.Message;
            return;
        }

        var added = await _catalog.AddAsync(updated, cancellationToken);
        if (added.IsFailure)
        {
            Error = added.Error.Message;
            return;
        }

        var index = Tracks.IndexOf(original);
        if (index >= 0)
        {
            Tracks[index] = added.Value;
        }
        else
        {
            Tracks.Add(added.Value);
        }

        if (Equals(SelectedTrack, original))
        {
            // MusicTrack equality is by id, so the setter would treat the updated track as "no change".
            SelectedTrack = null;
            SelectedTrack = added.Value;
        }

        OnTracksChanged();
        CancelEdit();
    }

    /// <summary>Writes every track to a JSON file chosen by the user.</summary>
    [RelayCommand]
    private async Task ExportAsync(CancellationToken cancellationToken)
    {
        Error = null;
        StatusMessage = null;
        var path = await _filePicker.PickJsonFileToSaveAsync("atomik-music-catalog.json", cancellationToken);
        if (path is null)
        {
            return;
        }

        var result = await ExportToFileAsync(path, cancellationToken);
        if (result.IsFailure)
        {
            Error = result.Error.Message;
            return;
        }

        StatusMessage = $"Exported {Tracks.Count} track(s) to {path}.";
    }

    /// <summary>Adds the tracks of a JSON file chosen by the user (exported by this app, or a plain
    /// list of objects with <c>artist</c> and <c>title</c>); tracks already present (same artist and
    /// title, case-insensitive) are skipped.</summary>
    [RelayCommand]
    private async Task ImportAsync(CancellationToken cancellationToken)
    {
        Error = null;
        StatusMessage = null;
        var path = await _filePicker.PickJsonFileToOpenAsync(cancellationToken);
        if (path is null)
        {
            return;
        }

        var result = await ImportFromFileAsync(path, cancellationToken);
        if (result.IsFailure)
        {
            Error = result.Error.Message;
            return;
        }

        StatusMessage = $"Imported {result.Value.Added} track(s), skipped {result.Value.Skipped} already present.";
    }

    /// <summary>Export without a picker (testable core of <see cref="ExportCommand" />).</summary>
    public async Task<Result> ExportToFileAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            var payload = Tracks.Select(t => new TrackDto(t.Artist, t.Title, t.Aliases.Count == 0 ? null : t.Aliases, t.Album, t.Notes)).ToList();
            await using var stream = File.Create(path);
            await JsonSerializer.SerializeAsync(stream, payload, _jsonOptions, cancellationToken);
            return Result.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Result.Failure("Catalog.ExportFailed", $"Could not write '{path}': {ex.Message}");
        }
    }

    /// <summary>Import without a picker (testable core of <see cref="ImportCommand" />).</summary>
    public async Task<Result<(int Added, int Skipped)>> ImportFromFileAsync(string path, CancellationToken cancellationToken = default)
    {
        List<TrackDto>? payload;
        try
        {
            await using var stream = File.OpenRead(path);
            payload = await JsonSerializer.DeserializeAsync<List<TrackDto>>(stream, _jsonOptions, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Result<(int, int)>.Failure(new Error("Catalog.ImportFailed", $"Could not read '{path}' as a track list: {ex.Message}"));
        }

        if (payload is null)
        {
            return Result<(int, int)>.Failure(new Error("Catalog.ImportFailed", $"'{path}' does not contain a track list."));
        }

        var added = 0;
        var skipped = 0;
        foreach (var dto in payload)
        {
            if (string.IsNullOrWhiteSpace(dto.Artist) || string.IsNullOrWhiteSpace(dto.Title))
            {
                skipped++;
                continue;
            }

            var exists = Tracks.Any(t =>
                string.Equals(t.Artist, dto.Artist.Trim(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(t.Title, dto.Title.Trim(), StringComparison.OrdinalIgnoreCase));
            if (exists)
            {
                skipped++;
                continue;
            }

            var track = new MusicTrack(Guid.NewGuid().ToString(), dto.Artist.Trim(), dto.Title.Trim(), aliases: dto.Aliases, album: dto.Album, notes: dto.Notes);
            var result = await _catalog.AddAsync(track, cancellationToken);
            if (result.IsFailure)
            {
                return Result<(int, int)>.Failure(result.Error);
            }

            Tracks.Add(result.Value);
            added++;
        }

        OnTracksChanged();
        return (added, skipped);
    }

    private void OnTracksChanged()
    {
        ApplyFilter();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
    }

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        FilteredTracks.Clear();
        foreach (var track in Tracks)
        {
            if (query.Length == 0 || Matches(track, query))
            {
                FilteredTracks.Add(track);
            }
        }
    }

    private static bool Matches(MusicTrack track, string query) =>
        track.Artist.Contains(query, StringComparison.OrdinalIgnoreCase)
        || track.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
        || track.Aliases.Any(a => a.Contains(query, StringComparison.OrdinalIgnoreCase));

    /// <summary>The interchange shape of one track in an exported/imported JSON list.</summary>
    private sealed record TrackDto(string Artist, string Title, IReadOnlyList<string>? Aliases, string? Album, string? Notes);

    private sealed class NoFilePicker : IFilePicker
    {
        public Task<string?> PickVideoFileAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }
}
