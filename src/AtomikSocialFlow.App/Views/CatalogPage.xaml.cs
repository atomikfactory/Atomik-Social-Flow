using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AtomikSocialFlow.App.Views;

/// <summary>Code-behind for the Music catalog page. Every command lives on <see cref="MusicViewModel" />;
/// the only glue here forwards the per-row Edit/Remove clicks to it, because a
/// <c>{Binding ..., ElementName=Root}</c> inside a <see cref="ListView" /> item template is not resolved
/// by WinUI 3 (the template has its own namescope), which left those buttons doing nothing.</summary>
public sealed partial class CatalogPage : Page
{
    /// <summary>Creates the page bound to <paramref name="viewModel" />.</summary>
    public CatalogPage(MusicViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private MusicViewModel ViewModel => (MusicViewModel)DataContext;

    private void OnEditTrackClick(object sender, RoutedEventArgs e)
    {
        if (TrackOf(sender) is { } track)
        {
            ViewModel.BeginEditCommand.Execute(track);
        }
    }

    private void OnRemoveTrackClick(object sender, RoutedEventArgs e)
    {
        if (TrackOf(sender) is { } track)
        {
            ViewModel.RemoveTrackCommand.Execute(track);
        }
    }

    /// <summary>The row's track: a button inside the item template inherits the item as its DataContext.</summary>
    private static MusicTrack? TrackOf(object sender) => (sender as FrameworkElement)?.DataContext as MusicTrack;
}
