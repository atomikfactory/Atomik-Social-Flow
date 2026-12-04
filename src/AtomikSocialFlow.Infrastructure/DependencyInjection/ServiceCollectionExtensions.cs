using AtomikSocialFlow.Application;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Diagnostics;
using AtomikSocialFlow.Infrastructure.Logging;
using AtomikSocialFlow.Infrastructure.Ocr;
using AtomikSocialFlow.Infrastructure.Persistence;
using AtomikSocialFlow.Infrastructure.VideoProbing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;

namespace AtomikSocialFlow.Infrastructure.DependencyInjection;

/// <summary>Wires every service this project owns into a <see cref="IServiceCollection" />.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="AppDataPaths" />, <see cref="IClock" />, <see cref="IFileSystem" />,
    /// <see cref="IMusicCatalog" />, <see cref="ISettingsStore" />, <see cref="IWorkflowStateStore" />,
    /// the composite <see cref="IVideoProbe" />, <see cref="IDiagnosticsCollector" />,
    /// <see cref="FixtureRecorder" />, and <see cref="IScreenTextRecognizer" /> (Windows' offline OCR —
    /// used today by TikTok's sound-search fallback, docs/tiktok-automation.md). Requires
    /// <see cref="IAdbClient" /> to already be registered
    /// (by the Infrastructure.Adb composition root) for the diagnostics/fixture services to resolve.
    /// Call <see cref="AddInfrastructureLogging" /> <em>before</em> this method so
    /// <see cref="IDiagnosticsCollector" />'s <c>adb-log.txt</c> is fed by the real Serilog pipeline
    /// instead of an unwired ring buffer.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, AppDataPaths? paths = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(paths ?? new AppDataPaths());
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddSingleton<IFileSystem, PhysicalFileSystem>();
        services.TryAddSingleton<RingBufferLogSink>();

        services.TryAddSingleton<IMusicCatalog>(sp => new JsonMusicCatalog(
            sp.GetRequiredService<AppDataPaths>().CatalogFilePath,
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<ILogger<JsonMusicCatalog>>()));

        services.TryAddSingleton<ISettingsStore>(sp => new JsonSettingsStore(
            sp.GetRequiredService<AppDataPaths>().SettingsFilePath,
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<ILogger<JsonSettingsStore>>()));

        services.TryAddSingleton<IWorkflowStateStore>(sp => new JsonWorkflowStateStore(
            sp.GetRequiredService<AppDataPaths>().WorkflowStateFilePath,
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<ILogger<JsonWorkflowStateStore>>()));

        services.TryAddSingleton<WindowsMediaVideoProbe>();
        services.TryAddSingleton<FfprobeVideoProbe>();
        services.TryAddSingleton<IVideoProbe>(sp => new CompositeVideoProbe(
            sp.GetRequiredService<WindowsMediaVideoProbe>(),
            sp.GetRequiredService<FfprobeVideoProbe>(),
            sp.GetRequiredService<ILogger<CompositeVideoProbe>>()));

        services.TryAddSingleton<IDiagnosticsCollector>(sp => new DiagnosticsBundleWriter(
            sp.GetRequiredService<AppDataPaths>(),
            sp.GetRequiredService<IAdbClient>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<IWorkflowStateStore>(),
            sp.GetRequiredService<RingBufferLogSink>(),
            sp.GetRequiredService<ILogger<DiagnosticsBundleWriter>>()));

        services.TryAddSingleton(sp => new FixtureRecorder(
            sp.GetRequiredService<IAdbClient>(),
            sp.GetRequiredService<ILogger<FixtureRecorder>>()));

        services.TryAddSingleton<IScreenTextRecognizer, WindowsOcrScreenTextRecognizer>();

        return services;
    }

    /// <summary>
    /// Registers the Serilog-backed logging pipeline (<see cref="LoggingSetup" />): a daily-rolling
    /// file sink under <paramref name="paths" />'s logs directory, and a <see cref="RingBufferLogSink" />
    /// singleton that <see cref="AddInfrastructure" />'s <see cref="IDiagnosticsCollector" />
    /// registration reads from. Call this before <see cref="AddInfrastructure" /> on the same
    /// <see cref="IServiceCollection" /> so both resolve the same ring buffer instance.
    /// </summary>
    public static IServiceCollection AddInfrastructureLogging(
        this IServiceCollection services, AppDataPaths paths, LogEventLevel minimumLevel)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(paths);

        var ringBufferSink = new RingBufferLogSink();
        services.TryAddSingleton(ringBufferSink);

        var serilogLogger = LoggingSetup.CreateSerilogLogger(paths, minimumLevel, ringBufferSink);
        services.AddLogging(builder => builder.AddSerilog(serilogLogger, dispose: true));

        return services;
    }
}
