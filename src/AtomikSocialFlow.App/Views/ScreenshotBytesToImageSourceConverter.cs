using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace AtomikSocialFlow.App.Views;

/// <summary>Converts <c>DiagnosticsViewModel.ScreenshotBytes</c> (a <see cref="ReadOnlyMemory{T}" />
/// of PNG bytes) into a <see cref="BitmapImage" /> for the diagnostics page's screenshot preview
/// (AC-X1). Decoding is asynchronous, so the image updates a moment after the bound property
/// changes rather than on the same tick — acceptable for a developer diagnostics tool.</summary>
public sealed class ScreenshotBytesToImageSourceConverter : IValueConverter
{
    /// <inheritdoc />
    public object? Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is not ReadOnlyMemory<byte> bytes || bytes.IsEmpty)
        {
            return null;
        }

        var image = new BitmapImage();
        _ = LoadAsync(image, bytes);
        return image;
    }

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException("Screenshot images are display-only.");

    private static async Task LoadAsync(BitmapImage image, ReadOnlyMemory<byte> bytes)
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(bytes.ToArray().AsBuffer()).AsTask().ConfigureAwait(true);
        stream.Seek(0);
        await image.SetSourceAsync(stream).AsTask().ConfigureAwait(true);
    }
}
