using Microsoft.Extensions.DependencyInjection;

namespace AtomikSocialFlow.Application;

/// <summary>DI registration for the Application layer: the workflow engine and every use case.
/// Callers must separately register the ports (<see cref="IDeviceService" />,
/// <see cref="IPlatformAutomationRegistry" />, etc.) from the appropriate infrastructure project.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers <see cref="PrepareShortWorkflow" />, <see cref="PrepareBatchWorkflow" />,
    /// every use case, and <see cref="RetryPolicy" />.</summary>
    public static IServiceCollection AddApplicationCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Singleton, deliberately: the app runs one "Prepare" at a time, and the same instance must be the one
        // the UI's WorkflowViewModel subscribes to and the one PrepareBatchWorkflow (docs/plan/09 §5.1/§5.2)
        // drives sequentially across the platforms of a batch. A transient here gave the batch a private copy
        // whose progress the UI would never see.
        services.AddSingleton<PrepareShortWorkflow>();
        services.AddSingleton<PrepareBatchWorkflow>();
        services.AddTransient<ConnectDeviceUseCase>();
        services.AddTransient<SelectVideoUseCase>();
        services.AddTransient<TransferVideoUseCase>();
        services.AddTransient<SelectMusicUseCase>();
        services.AddTransient<ConfigureAudioUseCase>();
        services.AddTransient<SetMetadataUseCase>();
        services.AddTransient<CancelWorkflowUseCase>();
        services.AddTransient<ResumeWorkflowUseCase>();
        services.AddTransient<RetryPolicy>();

        return services;
    }
}
