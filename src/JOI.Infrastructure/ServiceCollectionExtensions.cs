using JOI.AI;
using JOI.Core.Contracts;
using JOI.Core.Personality;
using JOI.Data;
using JOI.Infrastructure.Logging;
using JOI.Infrastructure.Security;
using JOI.Infrastructure.Services;
using JOI.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JOI.Infrastructure;

/// <summary>Options for <see cref="ServiceCollectionExtensions.AddJoiServices"/>.</summary>
public sealed class JoiServicesOptions
{
    /// <summary>Override the data root (tests). Null = platform default.</summary>
    public string? RootDirectory { get; set; }

    /// <summary>Configure NIM connection (API key, model, base url).</summary>
    public Action<NimOptions>? ConfigureNim { get; set; }

    /// <summary>Route logs to a file inside the log directory.</summary>
    public bool EnableFileLogging { get; set; } = true;
}

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the full non-UI service graph (data, AI, memory, chat engine).</summary>
    public static IServiceCollection AddJoiServices(this IServiceCollection services, Action<JoiServicesOptions>? configure = null)
    {
        var options = new JoiServicesOptions();
        configure?.Invoke(options);

        // Paths + logging ------------------------------------------------------------
        var paths = new AppPaths(options.RootDirectory);
        paths.EnsureCreated();
        services.AddSingleton(paths);

        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            if (options.EnableFileLogging)
            {
                builder.AddFileLogging(paths.AppLogFile);
            }
        });

        // Database + stores ----------------------------------------------------------
        services.AddSingleton<JoiDatabase>(_ => new JoiDatabase(paths.DatabaseFile, paths.BackupDirectory));
        services.AddSingleton<IConversationStore, SqliteConversationStore>();
        services.AddSingleton<IMemoryStore, SqliteMemoryStore>();
        services.AddSingleton<ISettingsStore, SqliteSettingsStore>();
        services.AddSingleton<ISecretStore, SecretStore>();
        services.AddSingleton<ISummaryStore, SqliteSummaryStore>();

        // NVIDIA NIM -----------------------------------------------------------------
        var nim = new NimOptions();
        options.ConfigureNim?.Invoke(nim);
        services.AddSingleton(nim);
        services.AddSingleton<NimChatClient>();
        services.AddSingleton<ChatRequestBuilder>();

        // Personality ----------------------------------------------------------------
        services.AddSingleton<PersonalityPromptBuilder>();

        // Memory pipeline ------------------------------------------------------------
        services.AddSingleton<IMemoryPipeline, MemoryPipeline>();
        services.AddSingleton<ConversationSummarizer>();

        // Chat engine ----------------------------------------------------------------
        services.AddSingleton<IChatEngine, ChatEngine>();

        return services;
    }

    /// <summary>Builds the provider after <see cref="AddJoiServices"/>.</summary>
    public static ServiceProvider BuildJoiProvider(this IServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false });
}
