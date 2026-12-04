using AtomikSocialFlow.Presentation;
using Microsoft.UI.Xaml.Controls;

namespace AtomikSocialFlow.App.Views;

/// <summary>Code-behind for the Settings page. No logic beyond DataContext wiring: every command
/// lives on <see cref="SettingsViewModel" />.</summary>
public sealed partial class SettingsPage : Page
{
    /// <summary>Creates the page bound to <paramref name="viewModel" />.</summary>
    public SettingsPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
