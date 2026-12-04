using System.Collections.ObjectModel;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtomikSocialFlow.Presentation;

/// <summary>Backs the developer diagnostics page (AC-X1, AC-X2): every command talks to
/// <see cref="IAdbClient" /> for the currently selected serial and shows its result inline.</summary>
public sealed partial class DiagnosticsViewModel : ObservableObject
{
    private readonly IAdbClient _adbClient;
    private readonly IVideoTransferService _videoTransferService;
    private readonly IFixtureRecorder _fixtureRecorder;

    /// <summary>Creates the view model.</summary>
    public DiagnosticsViewModel(IAdbClient adbClient, IVideoTransferService videoTransferService, IFixtureRecorder fixtureRecorder)
    {
        _adbClient = adbClient;
        _videoTransferService = videoTransferService;
        _fixtureRecorder = fixtureRecorder;
    }

    /// <summary>The device serial every command below targets.</summary>
    [ObservableProperty]
    private string? _selectedSerial;

    [ObservableProperty]
    private ReadOnlyMemory<byte> _screenshotBytes;

    [ObservableProperty]
    private string? _rawHierarchyXml;

    [ObservableProperty]
    private string? _currentActivity;

    [ObservableProperty]
    private string? _lastError;

    [ObservableProperty]
    private string? _fixtureScreenName;

    [ObservableProperty]
    private string? _lastFixturePath;

    [ObservableProperty]
    private string? _transferTestPath;

    [ObservableProperty]
    private string? _lastTransferResultPath;

    [ObservableProperty]
    private int _tapX;

    [ObservableProperty]
    private int _tapY;

    [ObservableProperty]
    private int _swipeFromX;

    [ObservableProperty]
    private int _swipeFromY;

    [ObservableProperty]
    private int _swipeToX;

    [ObservableProperty]
    private int _swipeToY;

    [ObservableProperty]
    private string _textToType = string.Empty;

    /// <summary>The flattened element list from the last hierarchy dump.</summary>
    public ObservableCollection<ElementRow> Elements { get; } = [];

    /// <summary>Captures a screenshot of the selected device.</summary>
    [RelayCommand]
    private async Task TakeScreenshotAsync(CancellationToken cancellationToken)
    {
        var result = await _adbClient.TakeScreenshotAsync(RequireSerial(), cancellationToken);
        if (result.IsFailure)
        {
            LastError = result.Error.Message;
            return;
        }

        ScreenshotBytes = result.Value.Png;
        LastError = null;
    }

    /// <summary>Dumps the UI hierarchy and flattens it into <see cref="Elements" />.</summary>
    [RelayCommand]
    private async Task DumpHierarchyAsync(CancellationToken cancellationToken)
    {
        var result = await _adbClient.DumpUiHierarchyAsync(RequireSerial(), cancellationToken);
        if (result.IsFailure)
        {
            LastError = result.Error.Message;
            return;
        }

        RawHierarchyXml = result.Value.RawXml;
        Elements.Clear();
        foreach (var node in result.Value.AllNodes())
        {
            Elements.Add(new ElementRow(
                node.ClassName, node.ResourceId, node.Text, node.ContentDescription,
                $"[{node.Bounds.Left},{node.Bounds.Top}][{node.Bounds.Right},{node.Bounds.Bottom}]", node.Clickable));
        }

        LastError = null;
    }

    /// <summary>Shows the currently resumed activity.</summary>
    [RelayCommand]
    private async Task ShowCurrentActivityAsync(CancellationToken cancellationToken)
    {
        var result = await _adbClient.GetCurrentActivityAsync(RequireSerial(), cancellationToken);
        if (result.IsFailure)
        {
            LastError = result.Error.Message;
            return;
        }

        CurrentActivity = result.Value;
        LastError = null;
    }

    /// <summary>Sends a tap at (<see cref="TapX" />, <see cref="TapY" />).</summary>
    [RelayCommand]
    private async Task TestTapAsync(CancellationToken cancellationToken)
    {
        var result = await _adbClient.SendTapAsync(RequireSerial(), new UiPoint(TapX, TapY), cancellationToken);
        LastError = result.IsFailure ? result.Error.Message : null;
    }

    /// <summary>Sends a swipe from (<see cref="SwipeFromX" />, <see cref="SwipeFromY" />) to
    /// (<see cref="SwipeToX" />, <see cref="SwipeToY" />).</summary>
    [RelayCommand]
    private async Task TestSwipeAsync(CancellationToken cancellationToken)
    {
        var result = await _adbClient.SendSwipeAsync(
            RequireSerial(), new UiPoint(SwipeFromX, SwipeFromY), new UiPoint(SwipeToX, SwipeToY),
            TimeSpan.FromMilliseconds(300), cancellationToken);
        LastError = result.IsFailure ? result.Error.Message : null;
    }

    /// <summary>Sends <see cref="TextToType" /> to the focused field.</summary>
    [RelayCommand]
    private async Task TestTextAsync(CancellationToken cancellationToken)
    {
        var result = await _adbClient.SendTextAsync(RequireSerial(), TextToType, cancellationToken);
        LastError = result.IsFailure ? result.Error.Message : null;
    }

    /// <summary>Launches YouTube on the selected device.</summary>
    [RelayCommand]
    private async Task LaunchYouTubeAsync(CancellationToken cancellationToken)
    {
        var result = await _adbClient.LaunchActivityAsync(
            RequireSerial(), AndroidIntent.LaunchPackage("com.google.android.youtube"), cancellationToken);
        LastError = result.IsFailure ? result.Error.Message : null;
    }

    /// <summary>Records the current screen as a fixture named <see cref="FixtureScreenName" /> (AC-X2).</summary>
    [RelayCommand]
    private async Task RecordFixtureAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(FixtureScreenName))
        {
            LastError = "A screen name is required.";
            return;
        }

        var result = await _fixtureRecorder.RecordAsync(RequireSerial(), FixtureScreenName, cancellationToken);
        if (result.IsFailure)
        {
            LastError = result.Error.Message;
            return;
        }

        LastFixturePath = result.Value;
        LastError = null;
    }

    /// <summary>Pushes <see cref="TransferTestPath" /> to the device through the same transfer
    /// service the workflow uses, for a quick manual smoke test.</summary>
    [RelayCommand]
    private async Task TestTransferAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TransferTestPath))
        {
            LastError = "A local file path is required.";
            return;
        }

        var probeResult = await ProbeForTransferAsync(TransferTestPath, cancellationToken);
        if (probeResult is null)
        {
            return;
        }

        var device = new DeviceInfo(RequireSerial(), null, null, null, null, DeviceState.Device, null);
        var result = await _videoTransferService.TransferAsync(
            device, probeResult, Path.GetFileName(TransferTestPath), null, cancellationToken);
        if (result.IsFailure)
        {
            LastError = result.Error.Message;
            return;
        }

        LastTransferResultPath = result.Value.RemotePath;
        LastError = null;
    }

    private Task<VideoAsset?> ProbeForTransferAsync(string path, CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        try
        {
            var info = new FileInfo(path);
            return Task.FromResult<VideoAsset?>(new VideoAsset(
                path, info.Name, info.Exists ? info.Length : 0, TimeSpan.Zero, 1080, 1920, Path.GetExtension(path).TrimStart('.')));
        }
        catch (IOException ex)
        {
            LastError = ex.Message;
            return Task.FromResult<VideoAsset?>(null);
        }
    }

    private string RequireSerial() =>
        SelectedSerial ?? throw new InvalidOperationException("No device serial is selected.");
}
