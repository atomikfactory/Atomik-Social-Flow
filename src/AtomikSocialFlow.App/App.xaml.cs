using AtomikSocialFlow.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace AtomikSocialFlow.App;

/// <summary>The WinUI application entry point: builds the composition root and shows
/// <see cref="MainWindow" /> on launch. Publishes nothing, with one opt-in exception: a YouTube Short the user schedules
/// (FR-20) is submitted as scheduled after its time is verified. Otherwise it only prepares a Short
/// up to "Ready for review"; the user publishes on their phone.</summary>
// Explicitly qualified: this project's own namespace (AtomikSocialFlow.App) is a sibling of the
// AtomikSocialFlow.Application project's namespace, and C# resolves an unqualified name against an
// enclosing namespace before a "using" import, so plain "Application" would bind to that namespace
// instead of Microsoft.UI.Xaml.Application.
public partial class App : Microsoft.UI.Xaml.Application
{
    private Window? _window;

    /// <summary>Creates the application and loads its XAML resources.</summary>
    public App() => InitializeComponent();

    /// <summary>The dependency-injection container for the whole app's lifetime.</summary>
    public IServiceProvider Services { get; private set; } = null!;

    /// <inheritdoc />
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var window = new MainWindow();
        _window = window;

        var services = new ServiceCollection();
        CompositionRoot.Configure(services, window);
        Services = services.BuildServiceProvider();

        var logger = Services.GetRequiredService<ILogger<App>>();
        var paths = Services.GetRequiredService<AppDataPaths>();
        var version = typeof(App).Assembly.GetName().Version;

        // CA1873: version/paths.Root are cheap reads (an in-memory Version and a stored string), not
        // an expensive computation; plain LogInformation is used deliberately.
#pragma warning disable CA1873
        logger.LogInformation("Atomik Social Flow starting, version {Version}, data folder {Root}", version, paths.Root);
#pragma warning restore CA1873

        window.Closed += (_, _) =>
        {
            logger.LogInformation("shutting down");
            window.Dispose();

            // Flushes the Serilog file sink: AddInfrastructureLogging registered it with
            // AddSerilog(..., dispose: true), so disposing the DI container's ILoggerFactory
            // (a singleton, disposed along with every other disposable singleton here) closes the
            // underlying Serilog logger and flushes its buffered file writes.
            (Services as IDisposable)?.Dispose();
        };

        window.Initialize(Services, GetInitialVideoPath(logger));
        window.Activate();
    }

    /// <summary>The first command-line argument that names an existing file, if any: launching
    /// <c>AtomikSocialFlow.App.exe "C:\clips\short.mp4"</c> (or dropping a file on the executable)
    /// pre-selects that video. Also how the UI end-to-end tests supply their clip.</summary>
    private static string? GetInitialVideoPath(ILogger<App> logger)
    {
        var candidate = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(File.Exists);
        if (candidate is not null)
        {
            var fullPath = Path.GetFullPath(candidate);
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Pre-selecting video from the command line: {Path}", fullPath);
            }

            return fullPath;
        }

        return null;
    }
}
