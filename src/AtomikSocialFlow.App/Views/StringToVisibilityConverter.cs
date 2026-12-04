using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace AtomikSocialFlow.App.Views;

/// <summary>Converts a bound <see cref="string" /> to <see cref="Visibility" />: visible when
/// non-null and non-whitespace, collapsed otherwise (e.g. <c>WorkflowViewModel.ManualActionExpectedValue</c>,
/// which is null for manual actions — such as "enter text" — that have no single expected value to show).</summary>
public sealed class StringToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is string s && !string.IsNullOrWhiteSpace(s) ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
