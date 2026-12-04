using AtomikSocialFlow.Presentation;
using Microsoft.UI.Xaml;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace AtomikSocialFlow.App.Infrastructure;

/// <summary>The WinUI <see cref="IFilePicker" />: native pickers owned by the main window (an
/// unpackaged app must hand the picker its window handle explicitly).</summary>
public sealed class WinUiFilePicker(Window window) : IFilePicker
{
    private static readonly string[] _videoExtensions = [".mp4", ".mov", ".webm", ".3gp", ".avi", ".mkv", ".m4v"];

    /// <inheritdoc />
    public async Task<string?> PickVideoFileAsync(CancellationToken cancellationToken)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.VideosLibrary };
        foreach (var extension in _videoExtensions)
        {
            picker.FileTypeFilter.Add(extension);
        }

        Own(picker);
        var file = await picker.PickSingleFileAsync().AsTask(cancellationToken).ConfigureAwait(false);
        return file?.Path;
    }

    /// <inheritdoc />
    public async Task<string?> PickJsonFileToOpenAsync(CancellationToken cancellationToken)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".json");
        Own(picker);
        var file = await picker.PickSingleFileAsync().AsTask(cancellationToken).ConfigureAwait(false);
        return file?.Path;
    }

    /// <inheritdoc />
    public async Task<string?> PickJsonFileToSaveAsync(string suggestedFileName, CancellationToken cancellationToken)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = suggestedFileName,
        };
        picker.FileTypeChoices.Add("JSON", [".json"]);
        Own(picker);
        var file = await picker.PickSaveFileAsync().AsTask(cancellationToken).ConfigureAwait(false);
        return file?.Path;
    }

    /// <inheritdoc />
    public async Task<string?> PickExecutableAsync(CancellationToken cancellationToken)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add(".exe");
        Own(picker);
        var file = await picker.PickSingleFileAsync().AsTask(cancellationToken).ConfigureAwait(false);
        return file?.Path;
    }

    private void Own(object picker) => InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));
}
