using AtomikSocialFlow.Domain;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace AtomikSocialFlow.App.Views;

/// <summary>"PlatformChip_YouTube" / "PlatformChip_Instagram" / "PlatformChip_TikTok" for a bound
/// <see cref="Platform" />: the Prepare page's platform-picker items keep the AutomationId the UI
/// tests expect regardless of how many platforms <c>IPlatformAutomationRegistry.All()</c> returns
/// (docs/plan/09-tiktok-instagram.md §5.1).</summary>
public sealed class PlatformToAutomationIdConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is Platform platform ? $"PlatformChip_{platform}" : string.Empty;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

/// <summary>"PlatformSection_YouTube" / "PlatformSection_Instagram" / "PlatformSection_TikTok" for a
/// bound <see cref="Platform" />: the automation id of a multi-platform batch run's per-platform
/// progress section (docs/plan/09-tiktok-instagram.md §5.1).</summary>
public sealed class PlatformSectionAutomationIdConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is Platform platform ? $"PlatformSection_{platform}" : string.Empty;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

/// <summary>Binds one <see cref="Microsoft.UI.Xaml.Controls.RadioButton" /> per <see cref="RunFinish" />
/// value: true when the bound <see cref="RunFinish" /> equals the enum member named by
/// <c>ConverterParameter</c>. <see cref="ConvertBack" /> only pushes a value back on a check
/// (<c>value == true</c>); the uncheck a RadioButton group fires on its other members is ignored via
/// <see cref="DependencyProperty.UnsetValue" />, so the previously-checked item stays authoritative
/// until a different one is explicitly checked.</summary>
public sealed class RunFinishToBoolConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is RunFinish finish && parameter is string name && Enum.TryParse<RunFinish>(name, out var target) && finish == target;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        value is true && parameter is string name && Enum.TryParse<RunFinish>(name, out var target)
            ? target
            : DependencyProperty.UnsetValue;
}
