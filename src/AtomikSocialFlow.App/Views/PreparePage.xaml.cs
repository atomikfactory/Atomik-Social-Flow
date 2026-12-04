using System.ComponentModel;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.System;

namespace AtomikSocialFlow.App.Views;

/// <summary>Code-behind for the Prepare page. Kept thin: WinRT glue the Presentation layer (no
/// WinUI references) cannot touch — drag-and-drop through <see cref="DataPackageView" />, the video
/// preview through <see cref="MediaSource" /> / <see cref="MediaPlayer" />, the track picker
/// <see cref="ContentDialog" />, and navigation to Settings.</summary>
public sealed partial class PreparePage : Page
{
    private readonly Action _openSettings;

    /// <summary>Creates the page bound to <paramref name="viewModel" />; <paramref name="openSettings" />
    /// is invoked by the "adb not found" bar's button.</summary>
    public PreparePage(MainViewModel viewModel, Action openSettings)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(openSettings);
        InitializeComponent();
        DataContext = viewModel;
        _openSettings = openSettings;
        viewModel.Video.PropertyChanged += OnVideoPropertyChanged;
        viewModel.Music.PropertyChanged += OnMusicPropertyChanged;
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e) => _openSettings();

    // ---- Drag and drop -------------------------------------------------------------------------

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Use this video";
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var paths = items.OfType<StorageFile>().Select(f => f.Path).ToList();
            await ViewModel.Video.AcceptDroppedPathsAsync(paths);
        }
        finally
        {
            deferral.Complete();
        }
    }

    // ---- Video preview -------------------------------------------------------------------------

    private void OnVideoPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VideoViewModel.Asset))
        {
            UpdatePreview(ViewModel.Video.Asset);
        }
    }

    /// <summary>Points the preview player at the newly accepted video (or clears it), releasing the
    /// previous <see cref="MediaSource" /> so the old file handle is not kept open. The player is left
    /// paused on the first frame; Play/Pause is explicit (button or tap).</summary>
    private void UpdatePreview(VideoAsset? asset)
    {
        var previous = PreviewPlayer.Source as IDisposable;
        PreviewPlayer.Source = null;
        previous?.Dispose();
        ShowPlaybackState(playing: false);

        if (asset is null)
        {
            return;
        }

        PreviewPlayer.Source = MediaSource.CreateFromUri(new Uri(asset.FilePath));
        if (PreviewPlayer.MediaPlayer is { } player)
        {
            player.IsLoopingEnabled = true;
            player.PlaybackSession.PlaybackStateChanged -= OnPlaybackStateChanged;
            player.PlaybackSession.PlaybackStateChanged += OnPlaybackStateChanged;
        }
    }

    private void OnPlaybackStateChanged(MediaPlaybackSession sender, object args) =>
        DispatcherQueue.TryEnqueue(() => ShowPlaybackState(sender.PlaybackState == MediaPlaybackState.Playing));

    private void ShowPlaybackState(bool playing)
    {
        PlayPauseLabel.Text = playing ? "Pause" : "Play";
        PlayPauseGlyph.Glyph = playing ? "" : "";
        // The button's UIA name is what the UI tests (and screen readers) read.
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PlayPauseButton, PlayPauseLabel.Text);
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) => TogglePlayback();

    private void OnPreviewTapped(object sender, TappedRoutedEventArgs e) => TogglePlayback();

    private void TogglePlayback()
    {
        if (PreviewPlayer.Source is null || PreviewPlayer.MediaPlayer is not { } player)
        {
            return;
        }

        if (player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            player.Pause();
        }
        else
        {
            player.Play();
        }
    }

    /// <summary>Opens the selected video in the user's default video player.</summary>
    private async void OnOpenInPlayerClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Video.Asset is not { } asset)
        {
            return;
        }

        var file = await StorageFile.GetFileFromPathAsync(asset.FilePath);
        await Launcher.LaunchFileAsync(file);
    }

    // ---- Track picker --------------------------------------------------------------------------

    private bool _closeDialogOnSelection;

    private async void OnChooseTrackClick(object sender, RoutedEventArgs e)
    {
        ViewModel.Music.SearchText = string.Empty;
        ViewModel.Music.Error = null;
        TrackPickerDialog.XamlRoot = XamlRoot;
        _closeDialogOnSelection = true;
        try
        {
            await TrackPickerDialog.ShowAsync();
        }
        finally
        {
            _closeDialogOnSelection = false;
        }
    }

    private void OnClearTrackClick(object sender, RoutedEventArgs e) => ViewModel.Music.SelectedTrack = null;

    /// <summary>Forwards a real pick in the list to the view model. Deselections are ignored: the list
    /// also reports one every time <see cref="MusicViewModel.FilteredTracks" /> is rebuilt (catalog
    /// changes, search keystrokes), and those must not clear the track chosen for the run.</summary>
    private void OnTrackListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is MusicTrack track)
        {
            ViewModel.Music.SelectedTrack = track;
        }
    }

    /// <summary>Picking a row, or "Add and use this track", selects a track in the view model; that
    /// selection is the signal to close the dialog so the user lands back on the step with the track shown.</summary>
    private void OnMusicPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_closeDialogOnSelection && e.PropertyName == nameof(MusicViewModel.SelectedTrack) && ViewModel.Music.SelectedTrack is not null)
        {
            TrackPickerDialog.Hide();
        }
    }
}
