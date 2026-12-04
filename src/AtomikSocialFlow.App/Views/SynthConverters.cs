using System.Globalization;
using AtomikSocialFlow.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;

namespace AtomikSocialFlow.App.Views;

/// <summary>Visible when the bound bool is false.</summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
}

/// <summary>Visible when the bound value is non-null; pass <c>Invert</c> as the parameter to flip.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var visibleWhenNull = string.Equals(parameter as string, "Invert", StringComparison.Ordinal);
        return (value is null) == visibleWhenNull ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
}

/// <summary>Segoe Fluent Icons glyph for a workflow step's status (ring, dot, check, cross, exclamation).</summary>
public sealed class StepStatusToGlyphConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) => value switch
    {
        StepStatus.Running => "",
        StepStatus.Done => "",
        StepStatus.Failed => "",
        StepStatus.ActionRequired => "",
        // docs/plan/11: a music (or audio) step the run skipped rather than ran, sharing the same
        // contiguous glyph range as the other statuses above.
        StepStatus.Skipped => "",
        _ => "",
    };

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
}

/// <summary>Palette brush for a workflow step's status: muted, cyan, pink, yellow, violet.</summary>
public sealed class StepStatusToBrushConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) => value switch
    {
        StepStatus.Running or StepStatus.Done => Brush("SynthCyanBrush"),
        StepStatus.Failed => Brush("SynthPinkBrush"),
        StepStatus.ActionRequired => Brush("SynthYellowBrush"),
        // docs/plan/11: violet keeps a skipped music/audio step visually distinct from every other
        // status (muted/cyan/pink/yellow are all already taken above).
        StepStatus.Skipped => Brush("SynthVioletBrush"),
        _ => Brush("SynthMutedBrush"),
    };

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();

    // Fully qualified: the sibling AtomikSocialFlow.Application namespace shadows the WinUI Application type here.
    internal static Brush Brush(string key) => (Brush)Microsoft.UI.Xaml.Application.Current.Resources[key];
}

/// <summary>Cyan when true (connected / found), pink when false.</summary>
public sealed class BoolToStatusBrushConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) =>
        StepStatusToBrushConverter.Brush(value is true ? "SynthCyanBrush" : "SynthPinkBrush");

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
}

/// <summary>"75 %" for a bound int or double.</summary>
public sealed class IntToPercentTextConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, string language) => value switch
    {
        int i => string.Create(CultureInfo.InvariantCulture, $"{i} %"),
        double d => string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(d)} %"),
        _ => string.Empty,
    };

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
}
