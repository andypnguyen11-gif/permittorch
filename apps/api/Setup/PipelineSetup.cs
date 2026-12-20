using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PermitTorch.Api.Domain.Scoring;
using PermitTorch.Api.Features.EarlyProjects;
using PermitTorch.Api.Features.PreSprinkler;
using PermitTorch.Api.Features.RoofLeads;
using PermitTorch.Api.Features.SocialLeads;
using PermitTorch.Api.Infrastructure.SocialLeads;
using PermitTorch.Api.Infrastructure.RoofLeads;
using PermitTorch.Api.Infrastructure;
using PermitTorch.Api.Infrastructure.Apify;
using PermitTorch.Api.Infrastructure.BusinessListings;
using PermitTorch.Api.Infrastructure.EarlyProjects;
using PermitTorch.Api.Infrastructure.PreSprinkler;
using PermitTorch.Api.Jobs;

namespace PermitTorch.Api.Setup;

public static class PipelineSetup
{
    /// <summary>
    /// WS1 (ws/pipeline) registers everything here: IPermitSourceProvider /
    /// ApifyPermitProvider, ScoringOptions (bound from the "Scoring" section
    /// of configuration), and the ingestion, source-health, and rescoring IHostedService jobs
    /// (skipped when configuration "Pipeline:Enabled" is false).
    /// WS0 ships it as an intentionally empty stub so Program.cs never changes.
    /// </summary>
    public static IServiceCollection AddPipelineServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient<ApifyClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.apify.com");
        });

        services.AddScoped<IPermitSourceProvider, ApifyPermitProvider>();

        services.Configure<ScoringOptions>(configuration.GetSection("Scoring"));
        services.AddSingleton(sp =>
            new ScoringEngine(sp.GetRequiredService<IOptions<ScoringOptions>>().Value));

        // The admin-only pre-sprinkler feed: its own Apify task, tables, scoring and jobs. Its
        // ingestion stays off until APIFY_PRESPRINKLER_TASK_ID is set.
        services.AddHttpClient(ApifyPreSprinklerLeadSource.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://api.apify.com");
        });
        services.AddScoped<IPreSprinklerLeadSource, ApifyPreSprinklerLeadSource>();
        services.Configure<PreSprinklerScoringOptions>(configuration.GetSection("PreSprinklerScoring"));
        services.AddSingleton(sp =>
            new PreSprinklerScoringEngine(sp.GetRequiredService<IOptions<PreSprinklerScoringOptions>>().Value));

        // The early-project feed (projects found before any fire-protection permit): its own Apify
        // task, tables, scoring and jobs. Its ingestion stays off until APIFY_EARLY_PROJECTS_TASK_ID is set.
        services.AddHttpClient(ApifyEarlyProjectSource.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://api.apify.com");
        });
        services.AddScoped<IEarlyProjectSource, ApifyEarlyProjectSource>();
        services.Configure<EarlyProjectScoringOptions>(configuration.GetSection("EarlyProjectScoring"));
        services.AddSingleton(sp =>
            new EarlyProjectScoringEngine(sp.GetRequiredService<IOptions<EarlyProjectScoringOptions>>().Value));

        // Roof leads (homes for roofers): three Apify tasks sharing one row shape, its own tables,
        // scoring and jobs. Its ingestion stays off until an APIFY_ROOFLEADS_*_TASK_ID is set.
        services.AddHttpClient(ApifyRoofLeadSource.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://api.apify.com");
        });
        services.AddScoped<IRoofLeadSource, ApifyRoofLeadSource>();
        services.Configure<RoofLeadScoringOptions>(configuration.GetSection("RoofLeadScoring"));
        services.AddSingleton(sp =>
            new RoofLeadScoringEngine(sp.GetRequiredService<IOptions<RoofLeadScoringOptions>>().Value));
        services.AddScoped<RoofLeadRescorer>();

        // Social leads: public posts that read as leads, one Apify task per trade, in its own table.
        // Its ingestion stays off until an APIFY_SOCIALLEADS_*_TASK_ID is set.
        services.AddHttpClient(ApifySocialLeadSource.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://api.apify.com");
        });
        services.AddScoped<ISocialLeadSource, ApifySocialLeadSource>();
        services.Configure<SocialLeadScoringOptions>(configuration.GetSection("SocialLeadScoring"));
        services.AddSingleton(sp =>
            new SocialLeadScoringEngine(sp.GetRequiredService<IOptions<SocialLeadScoringOptions>>().Value));

        // Business listings for company names on early projects. Off until GOOGLE_PLACES_API_KEY is set.
        services.AddHttpClient(GooglePlacesBusinessDirectory.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://places.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddScoped<IBusinessDirectory>(sp => new GooglePlacesBusinessDirectory(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(GooglePlacesBusinessDirectory.HttpClientName),
            sp.GetRequiredService<IConfiguration>()));
        services.AddSingleton(new BusinessLookupBudget(
            configuration.GetValue("BusinessListings:DailyLimit", BusinessLookupBudget.DefaultDailyLimit), TimeProvider.System));

        // Pipeline:Enabled=false keeps the API serving (and the pipeline services resolvable)
        // without any background ingestion, monitoring, or rescoring — e.g. for a read-only
        // replica or local development without Apify credentials.
        if (configuration.GetValue<bool?>("Pipeline:Enabled") ?? true)
        {
            services.AddHostedService<IngestionJob>();
            services.AddHostedService<SourceHealthMonitor>();
            services.AddHostedService<RescoringJob>();
            services.AddHostedService<PreSprinklerIngestionJob>();
            services.AddHostedService<PreSprinklerRescoringJob>();
            services.AddHostedService<EarlyProjectIngestionJob>();
            services.AddHostedService<EarlyProjectRescoringJob>();
            services.AddHostedService<RoofLeadIngestionJob>();
            services.AddHostedService<RoofLeadRescoringJob>();
            services.AddHostedService<SocialLeadIngestionJob>();
        }

        return services;
    }
}
