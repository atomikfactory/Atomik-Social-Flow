using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Presentation;
using Microsoft.UI.Xaml.Data;

namespace AtomikSocialFlow.App.Views;

/// <summary>Renders a <see cref="DeviceInfo" /> row of the device picker through
/// <see cref="DeviceDisplay.Describe" />, so a device without a model name (offline, unauthorized, or
/// not yet queried) still shows its serial and state instead of a blank row.</summary>
public sealed class DeviceInfoToDisplayNameConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is DeviceInfo device ? DeviceDisplay.Describe(device) : string.Empty;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
