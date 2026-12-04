using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace AtomikSocialFlow.App.Views;

/// <summary>Converts a bound <see cref="bool" /> (e.g. <c>DeviceViewModel.ShowDevicePicker</c>) to
/// <see cref="Visibility" /> for classic <c>{Binding}</c> expressions, which — unlike compiled
/// <c>x:Bind</c> — do not coerce bool to Visibility automatically.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        value is Visibility visibility && visibility == Visibility.Visible;
}
