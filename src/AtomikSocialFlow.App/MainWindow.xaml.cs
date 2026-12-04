using AtomikSocialFlow.App.Views;
using AtomikSocialFlow.Infrastructure;
using AtomikSocialFlow.Presentation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using WinRT.Interop;

namespace AtomikSocialFlow.App;

/// <summary>The single top-level window: a custom title bar (app name + device pill) over a top
/// <see cref="NavigationView" /> switching between Prepare, Music catalog, Diagnostics and Settings.
/// Pages are constructed once <see cref="Initialize" /> supplies the composition root's service
/// provider (they need their view models injected, so plain <see cref="Frame" />.Navigate-by-type
/// activation — which requires a parameterless constructor — is not used here).</summary>
public sealed partial class MainWindow : Window, IDisposable
{
    private static readonly SizeInt32 _defaultSize = new(1180, 940);

    private PreparePage? _preparePage;
    private CatalogPage? _catalogPage;
    private DiagnosticsPage? _diagnosticsPage;
    private SettingsPage? _settingsPage;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;

    /// <summary>Creates the window, loads its XAML, extends content into the title bar, and sizes it.</summary>
    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        ConfigureAppWindow();
    }

    private void ConfigureAppWindow()
    {
        var handle = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(handle);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        if (appWindow is null)
        {
            return;
        }

        appWindow.Resize(_defaultSize);
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 960;
            presenter.PreferredMinimumHeight = 720;
        }

        appWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        appWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        appWindow.TitleBar.ButtonForegroundColor = Colors.White;
    }

    /// <summary>Resolves the page view models from <paramref name="services" />, builds the pages,
    /// shows Prepare, and starts the device-observation loop and initial settings/catalog load for
    /// the lifetime of the app. <paramref name="initialVideoPath" />, when given (the app was launched
    /// with a video file as its argument), is selected exactly as if it had been dropped.</summary>
    public void Initialize(IServiceProvider services, string? initialVideoPath = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var viewModel = services.GetRequiredService<MainViewModel>();
        var paths = services.GetRequiredService<AppDataPaths>();
        viewModel.Settings.DataFolderPath = paths.Root;
        viewModel.Settings.VersionText = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "?";
        AppTitleBar.DataContext = viewModel;

        _preparePage = new PreparePage(viewModel, () => Navigate("Settings"));
        _catalogPage = new CatalogPage(viewModel.Music);
        _diagnosticsPage = new DiagnosticsPage(viewModel.Diagnostics);
        _settingsPage = new SettingsPage(viewModel.Settings);

        ContentFrame.Content = _preparePage;

        _ = InitializeViewModelAsync(viewModel, initialVideoPath);
        _ = viewModel.Device.ObserveAsync(_lifetime.Token);
    }

    /// <summary>Stops the background loops started by <see cref="Initialize" /> (the device observation's
    /// <c>adb track-devices</c>). Called when the window closes, before the services are disposed.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private static async Task InitializeViewModelAsync(MainViewModel viewModel, string? initialVideoPath)
    {
        await viewModel.InitializeAsync();
        if (initialVideoPath is not null)
        {
            await viewModel.Video.AcceptDroppedPathsAsync([initialVideoPath]);
        }
    }

    private void OnNavItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        var tag = args.IsSettingsInvoked ? "Settings" : (args.InvokedItemContainer as NavigationViewItem)?.Tag as string;
        Navigate(tag);
    }

    private void Navigate(string? tag)
    {
        ContentFrame.Content = tag switch
        {
            "Catalog" => _catalogPage,
            "Diagnostics" => _diagnosticsPage,
            "Settings" => _settingsPage,
            _ => _preparePage,
        };

        if (tag == "Settings")
        {
            Nav.SelectedItem = Nav.SettingsItem;
        }
        else
        {
            Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (string?)i.Tag == (tag ?? "Prepare"));
        }
    }
}
