using AtomikSocialFlow.Presentation;
using Microsoft.UI.Xaml.Controls;

namespace AtomikSocialFlow.App.Views;

/// <summary>Code-behind for the developer diagnostics page. No logic beyond DataContext wiring:
/// every command lives on <see cref="DiagnosticsViewModel" />.</summary>
public sealed partial class DiagnosticsPage : Page
{
    /// <summary>Creates the page bound to <paramref name="viewModel" />.</summary>
    public DiagnosticsPage(DiagnosticsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
