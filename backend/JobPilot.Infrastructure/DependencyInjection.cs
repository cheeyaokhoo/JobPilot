using JobPilot.Infrastructure.Identity;
using JobPilot.Application.Commute;
using JobPilot.Infrastructure.Companies;
using JobPilot.Infrastructure.Commute;
using JobPilot.Application.Matching;
using JobPilot.Application.Digests;
using JobPilot.Infrastructure.Digests;
using JobPilot.Infrastructure.Matching;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Infrastructure.Discovery.DirectSources;
using JobPilot.Infrastructure.Discovery.Scheduling;
using JobPilot.Application.Discovery.DirectSources;
using JobPilot.Application.Discovery.Scheduling;
using JobPilot.Infrastructure.Persistence;
using JobPilot.Application.Discovery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace JobPilot.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddJobPilotInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment)
    {
        var provider = configuration["Database:Provider"] ?? (isDevelopment ? "Sqlite" : "PostgreSQL");
        var connectionString = configuration.GetConnectionString("Default");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Default must be configured.");
        }

        var migrationsAssembly = provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase)
            ? "JobPilot.Migrations.Sqlite"
            : provider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase)
                ? "JobPilot.Migrations.PostgreSql"
                : throw new InvalidOperationException($"Unsupported database provider '{provider}'. Use Sqlite or PostgreSQL.");

        services.AddDbContext<JobPilotDbContext>(options =>
        {
            if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                options.UseSqlite(connectionString, sql => sql.MigrationsAssembly(migrationsAssembly));
            }
            else if (provider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase))
            {
                options.UseNpgsql(connectionString, postgres => postgres.MigrationsAssembly(migrationsAssembly));
            }
            else
            {
                throw new InvalidOperationException($"Unsupported database provider '{provider}'. Use Sqlite or PostgreSQL.");
            }
        });

        services.AddOptions<LifecycleOptions>().Bind(configuration.GetSection("Discovery:Lifecycle"))
            .Validate(value => value.IsValid(), "Lifecycle freshness days must be positive integers.")
            .ValidateOnStart();
        services.AddSingleton(provider => new JobLifecycle(provider.GetRequiredService<IOptions<LifecycleOptions>>().Value));
        services.AddSingleton(provider => new ApplicationLinks(provider.GetRequiredService<JobLifecycle>(),
            provider.GetRequiredService<IOptions<GoogleJobsOptions>>().Value.EffectiveExcludedApplicationDomains));
        services.AddSingleton(TimeProvider.System);
        var research = configuration.GetSection("CompanyResearch").Get<ResearchOptions>() ?? new();
        research.Validate();
        services.AddSingleton(research);
        services.AddSingleton<SourcePolicy>();
        services.AddSingleton<IResearchProvider, DeepSeekResearch>();
        services.AddSingleton<ResearchWorker>();
        services.AddHostedService(p => p.GetRequiredService<ResearchWorker>());
        services.AddHttpClient("company").RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddScoped<JobPilot.Application.Explorer.IJobExplorer, Explorer.JobExplorer>();
        services.AddScoped<PersonalJobs.PersonalJobStore>();
        services.AddDataProtection();
        services.Configure<MapsOptions>(configuration.GetSection("GoogleMaps"));
        services.AddHttpClient("commute-google").RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        // One scope per worker ticket. Validation observations never cross runs.
        services.AddSingleton<RuntimeIdentity>();
        services.AddScoped<ValidationDiagnostics>();
        services.AddScoped<IMaps, GoogleMaps>();
        services.AddSingleton<IOfficeResearch, OfflineOnlyResearch>();
        services.AddSingleton<CommuteBudget>();
        services.AddScoped<Workplaces>();
        services.AddScoped<Commutes>();
        services.AddSingleton<CommuteWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<CommuteWorker>());
        var digest = configuration.GetSection("DailyDigest").Get<DigestOptions>(o => o.ErrorOnUnknownConfiguration = true) ?? new();
        var matching = configuration.GetSection("Matching").Get<MatchingOptions>() ?? new();
        if (digest.SchedulerEnabled && (matching.BatchSize > 5 || matching.DailyPerUser > 40 ||
            matching.DailyGlobal > 400 || matching.DailyRequests > 80))
            throw new InvalidOperationException("Daily Digest requires the shared matching safety limits.");
        if (!matching.Valid()) throw new InvalidOperationException("Invalid Matching configuration.");
        services.AddSingleton(matching);
        services.AddSingleton<MatchingBudget>();
        services.AddScoped<MatchingStore>();
        services.AddSingleton<SemanticClient>();
        services.AddHttpClient("matching", c => c.Timeout = Timeout.InfiniteTimeSpan)
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddSingleton<MatchingWorker>();
        services.AddHostedService(p => p.GetRequiredService<MatchingWorker>());
        services.AddSingleton(digest);
        services.AddScoped<DigestStore>();
        services.AddSingleton<DigestWorker>();
        services.AddHostedService(p => p.GetRequiredService<DigestWorker>());
        services.AddScoped<JobDiscoveryRepository>();
        services.AddSingleton(provider => new DiscoveryExecution(provider.GetRequiredService<ISchedulerClock>(),
            TimeSpan.FromMinutes(Math.Max(10, provider.GetRequiredService<IOptions<DiscoverySchedulerOptions>>().Value.StaleRunMinutes))));
        services.Configure<ApplicationEvidenceOptions>(configuration.GetSection("Discovery:ApplicationLinks"));
        services.AddScoped<IJobDiscoveryRepository>(provider => provider.GetRequiredService<JobDiscoveryRepository>());
        services.AddScoped<IGoogleJobsDiscoveryRepository>(provider => provider.GetRequiredService<JobDiscoveryRepository>());
        services.AddScoped<GlobalJobDiscoveryService>();

        // SerpApi / DeepSeek credentials are bound by name only; the values stay in User Secrets
        // (development) or environment variables (production) and are never logged.
        services.Configure<SerpApiOptions>(configuration.GetSection("SerpApi"));
        services.Configure<GoogleJobsOptions>(configuration.GetSection("Discovery:GoogleJobs"));
        services.Configure<DeepSeekOptions>(configuration.GetSection("DeepSeek"));
        services.Configure<DeepSeekEnrichmentOptions>(configuration.GetSection("Discovery:DeepSeekEnrichment"));
        services.Configure<TemplateOptions>(configuration.GetSection("Discovery:Templates"));

        services.AddHttpClient("serpapi", client =>
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "JobPilot/0.1 (job discovery)"))
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient("deepseek", client =>
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "JobPilot/0.1 (detail enrichment)"));

        services.AddSingleton(provider =>
        {
            var google = provider.GetRequiredService<IOptions<GoogleJobsOptions>>().Value;
            return new GoogleJobsRunSettings
            {
                Keywords = google.Keywords ?? [],
                Location = google.Location,
                Gl = google.Gl,
                Hl = google.Hl,
                MaxSearchesPerRun = google.MaxSearchesPerRun,
                PagesPerKeyword = google.PagesPerKeyword,
                ConfiguredMonthlyQuota = google.MonthlyQuota,
                QuotaStopThresholdPercent = google.QuotaStopThresholdPercent,
                ExcludedApplicationDomains = google.EffectiveExcludedApplicationDomains
            };
        });
        services.AddSingleton(provider =>
        {
            var enrichment = provider.GetRequiredService<IOptions<DeepSeekEnrichmentOptions>>().Value;
            return new JobStreetEnrichmentSettings
            {
                Enabled = enrichment.Enabled,
                MaxPerRun = enrichment.MaxPerRun,
                MinimumDescriptionLength = enrichment.MinimumDescriptionLength,
                RecheckDays = enrichment.RecheckDays,
                MinimumDelaySeconds = enrichment.MinimumDelaySeconds,
                MaximumDelaySeconds = enrichment.MaximumDelaySeconds,
                MaxConsecutiveFailures = enrichment.MaxConsecutiveFailures,
                MinimumSuccessRatePercent = enrichment.MinimumSuccessRatePercent
            };
        });
        services.AddScoped<IGoogleJobsSourceAdapter, SerpApiGoogleJobsAdapter>();
        services.AddScoped<GoogleJobsDiscoveryService>();
        services.AddSingleton<IJobDetailFetcher, DeepSeekFetchClient>();
        services.AddSingleton<IJobDetailContentExtractor, TemplateDrivenJobDetailExtractor>();
        services.AddSingleton<IAsyncDelay, TaskAsyncDelay>();
        services.AddScoped<IJobStreetEnrichmentStore, JobStreetEnrichmentStore>();
        services.AddScoped<JobStreetEnrichmentService>();
        services.AddSingleton<IJobSourceAdapter>(new UnavailableJobSourceAdapter(
            "jobstreet", "Automated extraction is prohibited by JobStreet's current Terms; written permission or an approved feed is required."));
        AddDirectSourceCrawling(services, configuration);

        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();

        services
            .AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddEntityFrameworkStores<JobPilotDbContext>();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "JobPilot.Auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = isDevelopment
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            options.SlidingExpiration = true;
            options.LoginPath = "/api/v1/auth/login";
            options.AccessDeniedPath = "/api/v1/auth/forbidden";
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        return services;
    }

    /// <summary>
    /// Phase 2G: polite direct crawlers (Hiredly, Ricebowl/MauKerja), the disabled MYFutureJobs
    /// placeholder, and the hosted scheduler (idle unless Discovery:Scheduler:Enabled is true).
    /// </summary>
    private static void AddDirectSourceCrawling(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DirectCrawlOptions>(configuration.GetSection("Discovery:DirectSources"));
        services.Configure<DiscoverySchedulerOptions>(configuration.GetSection("Discovery:Scheduler"));
        services.PostConfigure<DiscoverySchedulerOptions>(options =>
        {
            if (options.Times.Length == 0) options.Times = ["12:00", "18:00"];
            if (options.Sources.Count == 0)
                options.Sources = new[] { "google_jobs", "hiredly", "ricebowl", "maukerja", "myfuturejobs" }
                    .Select(code => new ScheduledSourceOptions { Code = code, Enabled = code != "myfuturejobs" }).ToList();
        });

        services.AddHttpClient(PoliteHttpFetcher.HttpClientName, client => client.Timeout = TimeSpan.FromMinutes(3))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                UseCookies = false,
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5,
                AutomaticDecompression = System.Net.DecompressionMethods.All
            });
        services.AddHttpClient(PoliteHttpFetcher.SisterClientName, client => client.Timeout = TimeSpan.FromMinutes(3))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                UseCookies = false,
                AllowAutoRedirect = false,
                AutomaticDecompression = System.Net.DecompressionMethods.All
            });
        services.AddSingleton<IPoliteHttpFetcher>(provider => new PoliteHttpFetcher(
            provider.GetRequiredService<IHttpClientFactory>(), provider.GetRequiredService<IAsyncDelay>()));
        services.AddSingleton<DiscoveryTemplateLibrary>();

        foreach (var code in new[] { "hiredly", "ricebowl", "maukerja" })
        {
            services.AddSingleton<IDirectJobSourceAdapter>(provider => CreateDirectAdapter(provider, code));
        }
        services.AddSingleton<IJobSourceAdapter>(provider => provider.GetServices<IDirectJobSourceAdapter>().Single(adapter => adapter.SourceCode == "hiredly"));
        services.AddSingleton<IJobSourceAdapter>(provider => provider.GetServices<IDirectJobSourceAdapter>().Single(adapter => adapter.SourceCode == "ricebowl"));
        services.AddSingleton<IJobSourceAdapter>(provider => provider.GetServices<IDirectJobSourceAdapter>().Single(adapter => adapter.SourceCode == "maukerja"));
        services.AddSingleton<IJobSourceAdapter>(new UnavailableJobSourceAdapter(
            "myfuturejobs", "MYFutureJobs serves an Angular single-page app: list and detail URLs return the same empty shell and job data is loaded by browser-side calls to a separate JSON backend. Collection would need browser rendering or that undocumented API, so it is not implemented (Phase 2G probe)."));

        services.AddScoped<IDirectSourceDiscoveryRepository>(provider => provider.GetRequiredService<JobDiscoveryRepository>());
        services.AddScoped<IDiscoveryRunGuard>(provider => provider.GetRequiredService<JobDiscoveryRepository>());
        services.AddScoped(provider => new DirectSourceDiscoveryService(
            provider.GetRequiredService<IDirectSourceDiscoveryRepository>(),
            provider.GetRequiredService<IOptions<DirectCrawlOptions>>().Value.ToRunSettings(), provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<DiscoveryExecution>()));
        services.AddScoped<DiscoveryRunAllService>();
        services.AddSingleton<ISchedulerClock, SystemSchedulerClock>();
        services.AddHostedService<DiscoverySchedulerService>();
    }

    private static IDirectJobSourceAdapter CreateDirectAdapter(IServiceProvider provider, string code)
    {
        var crawl = provider.GetRequiredService<IOptions<DirectCrawlOptions>>().Value;
        var options = crawl.Sources.TryGetValue(code, out var configured) ? configured : new DirectSourceOptions();
        var fetcher = provider.GetRequiredService<IPoliteHttpFetcher>();
        var templates = provider.GetRequiredService<DiscoveryTemplateLibrary>();
        return code == "hiredly"
            ? new HiredlyAdapter(options, crawl.UserAgent, fetcher, templates)
            : new RicebowlMauKerjaAdapter(code, options, crawl.UserAgent, fetcher, templates);
    }
}
