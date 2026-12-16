using JobPilot.Infrastructure;
using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using JobPilot.Infrastructure.Discovery;
using JobPilot.Application.Discovery;
using JobPilot.Application.Discovery.Templates;
using JobPilot.Application.SearchProfiles;
using JobPilot.Domain.Jobs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using System.Data;
using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info = new OpenApiInfo
        {
            Title = "JobPilot API",
            Version = "v1",
            Description = "JSON API for JobPilot. Identity endpoints use the HTTP-only application cookie; state-changing API requests require the X-XSRF-TOKEN header."
        };
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            ["CookieAuth"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Cookie,
                Name = "JobPilot.Auth",
                Description = "HTTP-only ASP.NET Core Identity application cookie (JobPilot.Auth). Obtain the CSRF request token from GET /api/v1/security/csrf-token."
            }
        };
        foreach (var path in document.Paths.Where(p => p.Key.StartsWith("/api/v1/jobs", StringComparison.Ordinal)
            || p.Key.StartsWith("/api/v1/my-jobs", StringComparison.Ordinal)
            || p.Key.StartsWith("/api/v1/matching/", StringComparison.Ordinal)
            || p.Key.StartsWith("/api/v1/commute/", StringComparison.Ordinal)
            || p.Key.StartsWith("/api/v1/recommendations", StringComparison.Ordinal)))
        {
            if (path.Value.Operations == null) continue;
            foreach (var operation in path.Value.Operations.Values)
                operation.Security = [new OpenApiSecurityRequirement
                    { [new OpenApiSecuritySchemeReference("CookieAuth", document)] = [] }];
        }
        return Task.CompletedTask;
    });
    options.AddOperationTransformer((operation, context, _) =>
    {
        var path = context.Description.RelativePath;
        var method = context.Description.HttpMethod;
        if (path?.TrimStart('/').StartsWith("api/", StringComparison.OrdinalIgnoreCase) == true && method is not null && method is not ("GET" or "HEAD" or "OPTIONS" or "TRACE"))
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "X-XSRF-TOKEN",
                In = ParameterLocation.Header,
                Required = true,
                Description = "Request token from GET /api/v1/security/csrf-token.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }
        if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>().Any())
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("CookieAuth", context.Document)] = []
            });
        }
        return Task.CompletedTask;
    });
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-XSRF-TOKEN";
    options.Cookie.Name = "JobPilot.XSRF";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});
builder.Services.AddAuthorization();
builder.Services.AddSingleton(new SemaphoreSlim(1, 1));
builder.Services.AddJobPilotInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.Configure<IdentityOptions>(options => options.User.RequireUniqueEmail = true);
builder.Services.Configure<IdentityOptions>(options =>
{
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
});
builder.Services.AddScoped<AdminBootstrapService>();
builder.Services.AddScoped<AdminRecoveryService>();
builder.Services.AddScoped<SearchProfileStore>();
builder.Services.AddSingleton<DummyPasswordVerifier>();
builder.Services.AddOptions<InvitationOptions>().BindConfiguration("Invitations").Validate(options => options.DefaultExpiryDays is > 0 and <= 30, "Invitation expiry must be 1 to 30 days.").ValidateOnStart();
builder.Services.AddOptions<InvitationCapacityOptions>().BindConfiguration("InvitationCapacity").Validate(options => options.MaximumUsers is > 0 and <= 10, "MaximumUsers must be between 1 and 10.").ValidateOnStart();
var loginPermitLimit = builder.Configuration.GetValue("LoginRateLimit:PermitLimit", 20);
var loginWindowSeconds = builder.Configuration.GetValue("LoginRateLimit:WindowSeconds", 300);
if (loginPermitLimit <= 0 || loginWindowSeconds <= 0)
    throw new InvalidOperationException("LoginRateLimit values must be positive.");
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login-by-ip", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = loginPermitLimit,
            Window = TimeSpan.FromSeconds(loginWindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? (builder.Environment.IsDevelopment() ? ["http://localhost:5173"] : []);
if (allowedOrigins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || origin.Contains('*')))
    throw new InvalidOperationException("Cors:AllowedOrigins must contain explicit HTTP or HTTPS origins; wildcards are not allowed.");
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
{
    if (allowedOrigins.Length > 0)
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
}));

var app = builder.Build();

var bootstrapRequested = args.Contains("--bootstrap-admin", StringComparer.Ordinal);
var recoveryRequested = args.Contains("--recover-admin", StringComparer.Ordinal);
if (bootstrapRequested && recoveryRequested)
{
    Console.Error.WriteLine("Choose either --bootstrap-admin or --recover-admin.");
    Environment.ExitCode = 2;
    return;
}

if (bootstrapRequested)
{
    var email = args.SkipWhile(arg => arg != "--email").Skip(1).FirstOrDefault();
    if (Program.HasPasswordArgument(args) || string.IsNullOrWhiteSpace(email))
    {
        Console.Error.WriteLine("Usage: dotnet run --project backend/JobPilot.API -- --bootstrap-admin --email <admin-email>");
        Console.Error.WriteLine("The password and confirmation are entered interactively and must not be supplied as arguments.");
        Environment.ExitCode = 2;
        return;
    }

    Console.WriteLine("First Admin Bootstrap is protected by server and database access permissions.");
    Console.Write("Admin password (minimum 12 characters): ");
    var password = ReadSecret();
    Console.Write("Confirm Admin password: ");
    var confirmation = ReadSecret();
    await using var scope = app.Services.CreateAsyncScope();
    var result = await scope.ServiceProvider.GetRequiredService<AdminBootstrapService>()
        .CreateFirstAdminAsync(email, password, confirmation);
    (result.Succeeded ? Console.Out : Console.Error).WriteLine(result.Message);
    Environment.ExitCode = result.ExitCode;
    return;
}

if (recoveryRequested)
{
    if (Program.HasPasswordArgument(args))
    {
        Console.Error.WriteLine("Do not provide passwords as command-line arguments; enter them at the prompts.");
        Environment.ExitCode = 2;
        return;
    }

    Console.Write("Admin email: ");
    var email = Console.ReadLine();
    Console.Write("New Admin password (minimum 12 characters): ");
    var password = ReadSecret();
    Console.Write("Confirm new password: ");
    var confirmation = ReadSecret();
    await using var scope = app.Services.CreateAsyncScope();
    var result = await scope.ServiceProvider.GetRequiredService<AdminRecoveryService>()
        .ResetAdminPasswordAsync(email, password, confirmation);
    (result.Succeeded ? Console.Out : Console.Error).WriteLine(result.Message);
    Environment.ExitCode = result.ExitCode;
    return;
}

// Phase 2G operator commands: run all scheduled discovery sources once, toggle a source, report
// aggregator listings. They run the same guarded, polite services the hosted scheduler uses.
var serpApiAccountRequested = args.Contains("--serpapi-account", StringComparer.Ordinal);
var runAllRequested = !serpApiAccountRequested && args.Contains("--discovery-run-all", StringComparer.Ordinal);
var sourceToggleRequested = args.Contains("--discovery-source", StringComparer.Ordinal);
var aggregatorReportRequested = args.Contains("--aggregator-report", StringComparer.Ordinal);
if (runAllRequested || sourceToggleRequested || aggregatorReportRequested)
{
    await using var opsScope = app.Services.CreateAsyncScope();
    var opsServices = opsScope.ServiceProvider;
    if (sourceToggleRequested)
    {
        Environment.ExitCode = await ToggleSourceAsync(opsServices.GetRequiredService<JobPilotDbContext>(), args);
        return;
    }
    if (aggregatorReportRequested)
    {
        Environment.ExitCode = await PrintAggregatorReportAsync(opsServices, CancellationToken.None);
        return;
    }

    var only = GetArgumentValue(args, "--sources")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    int? maxRequests = int.TryParse(GetArgumentValue(args, "--max-requests"), out var parsedMax) ? parsedMax : null;
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; cancel.Cancel(); };
    var outcomes = await opsServices.GetRequiredService<JobPilot.Infrastructure.Discovery.Scheduling.DiscoveryRunAllService>()
        .RunAllAsync(only, maxRequests, cancel.Token);
    foreach (var outcome in outcomes)
        Console.WriteLine($"{outcome.Code}: status={outcome.Status} {outcome.Message}");
    Environment.ExitCode = outcomes.Any(outcome => outcome.Status == nameof(DiscoveryRunStatus.Failed)) ? 2 : 0;
    return;
}

// Manual discovery/enrichment commands. They are smoke/operation tools, not part of the public API.
var googleJobsSmokeRequested = args.Contains("--google-jobs-smoke", StringComparer.Ordinal);
var googleJobsRunRequested = args.Contains("--google-jobs-run", StringComparer.Ordinal);
var deepSeekSmokeRequested = args.Contains("--deepseek-fetch-smoke", StringComparer.Ordinal);
var jobStreetEnrichRequested = args.Contains("--enrich-jobstreet", StringComparer.Ordinal);
var importJobStreetSampleRequested = args.Contains("--import-jobstreet-sample", StringComparer.Ordinal);
if (serpApiAccountRequested || googleJobsSmokeRequested || googleJobsRunRequested || deepSeekSmokeRequested || jobStreetEnrichRequested || importJobStreetSampleRequested)
{
    await using var cliScope = app.Services.CreateAsyncScope();
    var services = cliScope.ServiceProvider;
    var adapter = services.GetRequiredService<IGoogleJobsSourceAdapter>();
    var googleOptions = services.GetRequiredService<IOptions<GoogleJobsOptions>>().Value;

    if (importJobStreetSampleRequested)
    {
        var samplePath = GetArgumentValue(args, "--html");
        if (samplePath is null || !File.Exists(samplePath))
        {
            Console.Error.WriteLine("Usage: --import-jobstreet-sample --html <saved-jobstreet-list-page.html>");
            Environment.ExitCode = 2;
            return;
        }
        var importExitCode = await ImportJobStreetSampleAsync(services, samplePath, CancellationToken.None);
        Environment.ExitCode = importExitCode;
        return;
    }

    if (serpApiAccountRequested)
    {
        if (!adapter.IsOperational)
        {
            Console.Error.WriteLine(adapter.UnavailableReason);
            Environment.ExitCode = 2;
            return;
        }
        try { PrintQuota(await adapter.GetQuotaAsync(CancellationToken.None)); }
        catch (Exception error)
        {
            Console.Error.WriteLine(error is InvalidDataException ? "Invalid account response." : "Account quota unavailable.");
            Environment.ExitCode = 2;
        }
        return;
    }

    using var googleStop = new CancellationTokenSource();
    if (googleJobsSmokeRequested || googleJobsRunRequested)
        Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; googleStop.Cancel(); };

    if (googleJobsSmokeRequested)
    {
        var query = GetArgumentValue(args, "--query") ?? googleOptions.Keywords.FirstOrDefault() ?? "software engineer";
        var smokeSettings = new GoogleJobsRunSettings
        {
            Keywords = [query],
            Location = GetArgumentValue(args, "--location") ?? googleOptions.Location,
            Gl = googleOptions.Gl,
            Hl = googleOptions.Hl,
            MaxSearchesPerRun = Math.Min(1, googleOptions.MaxSearchesPerRun),
            PagesPerKeyword = 1,
            ConfiguredMonthlyQuota = googleOptions.MonthlyQuota,
            QuotaStopThresholdPercent = googleOptions.QuotaStopThresholdPercent
        };
        var exitCode = await RunGoogleJobsSmokeAsync(adapter, smokeSettings, googleStop.Token);
        Environment.ExitCode = exitCode;
        return;
    }

    if (googleJobsRunRequested)
    {
        var service = services.GetRequiredService<GoogleJobsDiscoveryService>();
        var runResult = await service.RunAsync(googleStop.Token);
        Console.WriteLine($"Google Jobs run: status={runResult.Status} discovered={runResult.JobsDiscovered} created={runResult.JobsCreated} updated={runResult.JobsUpdated} duplicates={runResult.DuplicatesDetected} skipped={runResult.JobsSkipped} errors={runResult.Errors} searchesUsed={runResult.SearchesUsed}");
        if (!string.IsNullOrWhiteSpace(runResult.ErrorSummary)) Console.WriteLine("errorSummary=" + runResult.ErrorSummary);
        if (runResult.Quota is not null) PrintQuota(runResult.Quota);
        Environment.ExitCode = runResult.Status == DiscoveryRunStatus.Failed ? 2 : 0;
        return;
    }

    if (deepSeekSmokeRequested)
    {
        var urlFile = GetArgumentValue(args, "--url-file");
        if (urlFile is null || !File.Exists(urlFile))
        {
            Console.Error.WriteLine("Usage: --deepseek-fetch-smoke --url-file <path-to-url-list> [--limit 3]");
            Environment.ExitCode = 2;
            return;
        }
        var limit = int.TryParse(GetArgumentValue(args, "--limit"), out var parsedLimit) ? Math.Clamp(parsedLimit, 1, 10) : 3;
        var exitCode = await RunDeepSeekFetchSmokeAsync(services.GetRequiredService<IJobDetailFetcher>(), urlFile, limit, CancellationToken.None);
        Environment.ExitCode = exitCode;
        return;
    }

    if (jobStreetEnrichRequested)
    {
        var settings = services.GetRequiredService<JobStreetEnrichmentSettings>();
        if (args.Contains("--force", StringComparer.Ordinal)) settings = settings with { Enabled = true };
        var limited = GetArgumentValue(args, "--limit");
        if (int.TryParse(limited, out var limitValue)) settings = settings with { MaxPerRun = Math.Clamp(limitValue, 1, 100) };
        var service = ActivatorUtilities.CreateInstance<JobStreetEnrichmentService>(services, settings);
        var enrichment = await service.RunAsync(CancellationToken.None);
        Console.WriteLine($"JobStreet enrichment: status={enrichment.Status} candidates={enrichment.Candidates} succeeded={enrichment.Succeeded} failed={enrichment.Failed} successRate={enrichment.SuccessRatePercent:0.#}% stoppedOnConsecutiveFailures={enrichment.StoppedOnConsecutiveFailures}");
        if (!string.IsNullOrWhiteSpace(enrichment.ErrorSummary)) Console.WriteLine("errorSummary=" + enrichment.ErrorSummary);
        Environment.ExitCode = enrichment.Status == DiscoveryRunStatus.Failed ? 2 : 0;
        return;
    }
}

await using (var scope = app.Services.CreateAsyncScope())
{
    await RoleProvisioner.EnsureRolesAsync(scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>());
}

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseRouting();
app.UseCors("Frontend");
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    // Cookie renewal may replace cache headers. Register first so this runs last.
    if (context.Request.Path.StartsWithSegments("/api/v1/commute") ||
        context.Request.Path.StartsWithSegments("/api/v1/matching") ||
        context.Request.Path.StartsWithSegments("/api/v1/recommendations"))
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            return Task.CompletedTask;
        });
    await next();
});
app.UseAuthentication();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/v1/jobs") || context.Request.Path.StartsWithSegments("/api/v1/my-jobs"))
        context.Response.Headers.CacheControl = "private, no-store";
    try
    {
        await next();
    }
    catch (BadHttpRequestException ex) when (ex.StatusCode == 400 && !context.Response.HasStarted &&
        (context.Request.Path.StartsWithSegments("/api/v1/commute") || context.Request.Path.StartsWithSegments("/api/v1/my-jobs") || context.Request.Path.StartsWithSegments("/api/v1/recommendations")))
    {
        await Results.ValidationProblem(new Dictionary<string, string[]>
            { ["request"] = ["Invalid request body or query parameters."] }).ExecuteAsync(context);
    }
});
app.UseAuthorization();
app.Use(async (context, next) =>
{
    var isApiRequest = context.Request.Path.StartsWithSegments("/api");
    var isStateChanging = context.Request.Method is not ("GET" or "HEAD" or "OPTIONS" or "TRACE");

    if (isApiRequest && isStateChanging &&
        !await context.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(context))
    {
        await Results.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Invalid anti-forgery token",
            detail: "Request a token from /api/v1/security/csrf-token and send it in the X-XSRF-TOKEN header.").ExecuteAsync(context);
        return;
    }

    await next();
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "JobPilot API v1"));
}

app.MapExplorer();
app.MapPersonalJobs();
app.MapMatching();
app.MapCommute();
var platform = app.MapGroup("/api/v1").WithTags("Platform");
var searchProfile = app.MapGroup("/api/v1/search-profile").WithTags("Search Profile").RequireAuthorization();
searchProfile.MapGet("", async (System.Security.Claims.ClaimsPrincipal principal, UserManager<ApplicationUser> users, SearchProfileStore store, CancellationToken cancellationToken) =>
{
    var userId = users.GetUserId(principal)!;
    var profile = await store.GetAsync(userId, cancellationToken);
    return profile is null
        ? Results.Problem(statusCode: 404, title: "Search profile not found.", extensions: new Dictionary<string, object?> { ["code"] = "SEARCH_PROFILE_NOT_FOUND" })
        : Results.Ok(SearchProfileApi.ToSearchProfileResponse(profile));
}).WithName("GetSearchProfile").WithSummary("Get the authenticated user's Search Profile").Produces<SearchProfileResponse>().ProducesProblem(401).ProducesProblem(404);
searchProfile.MapPut("", async (SearchProfileRequest? request, System.Security.Claims.ClaimsPrincipal principal, UserManager<ApplicationUser> users, SearchProfileStore store, CancellationToken cancellationToken) =>
{
    if (request is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["A Search Profile request body is required."] });
    var errors = SearchProfileApi.ValidateSearchProfile(request);
    if (errors.Count > 0) return Results.ValidationProblem(errors);
    try
    {
        var (profile, created) = await store.ReplaceAsync(users.GetUserId(principal)!, request, cancellationToken);
        var response = SearchProfileApi.ToSearchProfileResponse(profile);
        return created ? Results.Created("/api/v1/search-profile", response) : Results.Ok(response);
    }
    // Only genuine save races are conflicts. Any other failure propagates to UseExceptionHandler as a generic 500.
    catch (SearchProfileConflictException)
    {
        return Results.Problem(statusCode: 409, title: "A Search Profile conflict occurred.", extensions: new Dictionary<string, object?> { ["code"] = "SEARCH_PROFILE_CONFLICT" });
    }
}).WithName("ReplaceSearchProfile").WithSummary("Create or fully replace the authenticated user's Search Profile").WithDescription("Requires authentication and X-XSRF-TOKEN. Omitted child entries are removed; empty collections impose no future matching restriction.").Produces<SearchProfileResponse>(200).Produces<SearchProfileResponse>(201).ProducesValidationProblem().ProducesProblem(401).ProducesProblem(409);

platform.MapGet("/health", () => Results.Ok(new { status = "ok" }))
    .WithName("GetHealth")
    .WithSummary("Check API availability")
    .WithDescription("Returns a minimal liveness response. It does not verify database connectivity.")
    .Produces(StatusCodes.Status200OK);

var security = app.MapGroup("/api/v1/security").WithTags("Security");
security.MapGet("/csrf-token", (HttpContext context, IAntiforgery antiforgery) =>
    {
        var tokens = antiforgery.GetAndStoreTokens(context);
        return Results.Ok(new { requestToken = tokens.RequestToken });
    })
    .WithName("GetCsrfToken")
    .WithSummary("Get an anti-forgery request token")
    .WithDescription("Stores an anti-forgery cookie and returns the request token. Send the token in X-XSRF-TOKEN for state-changing API requests.")
    .Produces(StatusCodes.Status200OK);

var auth = app.MapGroup("/api/v1/auth").WithTags("Authentication");
auth.MapPost("/register", async (RegisterRequest request, JobPilotDbContext db, UserManager<ApplicationUser> users, SemaphoreSlim sqliteRedemptionGate, IOptions<InvitationCapacityOptions> capacity, HttpContext context) =>
        await RegisterAsync(request, db, users, sqliteRedemptionGate, capacity, context.RequestAborted))
    .WithName("RegisterWithInvitation").WithSummary("Register with an invitation")
    .WithDescription("Creates a User account and consumes a valid invitation exactly once. Requires the X-XSRF-TOKEN header.")
    .Produces(StatusCodes.Status201Created).ProducesValidationProblem().Produces(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status500InternalServerError);

auth.MapPost("/login", async (LoginRequest request, SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, DummyPasswordVerifier dummyPasswordVerifier) =>
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            return Results.Problem(statusCode: 401, title: "Invalid email or password.");
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            dummyPasswordVerifier.Verify(request.Password);
            return Results.Problem(statusCode: 401, title: "Invalid email or password.");
        }
        var isAdmin = await users.IsInRoleAsync(user, RoleNames.Admin);
        var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: !isAdmin);
        if (!result.Succeeded) return Results.Problem(statusCode: 401, title: "Invalid email or password.");
        await signIn.SignInAsync(user, isPersistent: false);
        return Results.NoContent();
    })
    .RequireRateLimiting("login-by-ip").WithName("Login").WithSummary("Sign in with email and password")
    .WithDescription("Sets the HTTP-only Identity cookie. Requires the X-XSRF-TOKEN header. Limited to 20 attempts per client IP every five minutes.")
    .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status429TooManyRequests);

auth.MapPost("/logout", async (SignInManager<ApplicationUser> signIn) =>
    {
        await signIn.SignOutAsync();
        return Results.NoContent();
    })
    .RequireAuthorization().WithName("Logout").WithSummary("Sign out the current user")
    .WithDescription("Invalidates the Identity cookie. Requires authentication and the X-XSRF-TOKEN header.")
    .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status401Unauthorized);

auth.MapGet("/me", async (System.Security.Claims.ClaimsPrincipal principal, UserManager<ApplicationUser> users) =>
    {
        var user = await users.GetUserAsync(principal);
        if (user is null) return Results.Unauthorized();
        return Results.Ok(new { id = user.Id, email = user.Email, roles = await users.GetRolesAsync(user) });
    })
    .RequireAuthorization().WithName("GetCurrentUser").WithSummary("Get the authenticated user's identity and roles")
    .Produces(StatusCodes.Status200OK).Produces(StatusCodes.Status401Unauthorized);

var invitations = app.MapGroup("/api/v1/invitations").WithTags("Invitations").RequireAuthorization(policy => policy.RequireRole(RoleNames.Admin));
invitations.MapGet("", async (int? page, int? pageSize, JobPilotDbContext db) =>
{
    var currentPage = Math.Max(1, page ?? 1);
    var currentPageSize = Math.Clamp(pageSize ?? 25, 1, 100);
    var skip = (int)Math.Min((long)(currentPage - 1) * currentPageSize, int.MaxValue);
    var now = DateTimeOffset.UtcNow;
    var totalCount = await db.Invitations.CountAsync();
    var rows = await (from invitation in db.Invitations
                      join redeemer in db.Users on invitation.RedeemedByUserId equals redeemer.Id into redeemers
                      from redeemer in redeemers.DefaultIfEmpty()
                      orderby invitation.CreatedAt descending, invitation.Id descending
                      select new InvitationProjection(invitation.Id, invitation.CreatedByUserId, invitation.CreatedAt,
                          invitation.ExpiresAt, invitation.RedeemedAt, invitation.RedeemedByUserId,
                          redeemer == null ? null : redeemer.Email, invitation.IsRevoked, invitation.RevokedAt))
        .Skip(skip).Take(currentPageSize).ToListAsync();
    return Results.Ok(new InvitationPage(rows.Select(row => ToInvitationDetails(row, now)).ToArray(), currentPage, currentPageSize, totalCount));
})
    .WithName("ListInvitations").WithSummary("List invitations without secret codes")
    .WithDescription("Admin only. Returns paginated invitation metadata and lifecycle status; plaintext codes and verifiers are never returned.")
    .Produces<InvitationPage>(StatusCodes.Status200OK).Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status403Forbidden);
invitations.MapGet("/{id:long}", async (long id, JobPilotDbContext db) =>
{
    var now = DateTimeOffset.UtcNow;
    var row = await (from invitation in db.Invitations
                     join redeemer in db.Users on invitation.RedeemedByUserId equals redeemer.Id into redeemers
                     from redeemer in redeemers.DefaultIfEmpty()
                     where invitation.Id == id
                     select new InvitationProjection(invitation.Id, invitation.CreatedByUserId, invitation.CreatedAt,
                         invitation.ExpiresAt, invitation.RedeemedAt, invitation.RedeemedByUserId,
                         redeemer == null ? null : redeemer.Email, invitation.IsRevoked, invitation.RevokedAt))
        .SingleOrDefaultAsync();
    return row is null ? Results.NotFound() : Results.Ok(ToInvitationDetails(row, now));
})
    .WithName("GetInvitation").WithSummary("Get invitation metadata without secret codes")
    .WithDescription("Admin only. Returns derived status and relevant timestamps/user information; codes and verifiers are never returned.")
    .Produces<InvitationDetails>(StatusCodes.Status200OK).Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound);
invitations.MapGet("/capacity", async (JobPilotDbContext db, IOptions<InvitationCapacityOptions> capacity) => Results.Ok(await GetInvitationCapacityAsync(db, capacity.Value.MaximumUsers, DateTimeOffset.UtcNow)))
    .WithName("GetInvitationCapacity").WithSummary("Get user capacity and active invitation reservations")
    .WithDescription("Admin only. Reserved invitations are unused, unrevoked, and unexpired.")
    .Produces<InvitationCapacity>(StatusCodes.Status200OK).Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status403Forbidden);
invitations.MapPost("", async (InviteRequest? request, HttpContext context, JobPilotDbContext db, IOptions<InvitationOptions> options, IOptions<InvitationCapacityOptions> capacity, SemaphoreSlim capacityGate) =>
        await CreateInvitationAsync(request, context, db, options.Value, capacity.Value, capacityGate))
    .WithName("CreateInvitation").WithSummary("Issue a single-use invitation")
    .WithDescription("Admin only. The plaintext code is returned once. Requires authentication, Admin role, and X-XSRF-TOKEN.")
    .Produces(StatusCodes.Status201Created).ProducesValidationProblem().Produces(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status409Conflict);

invitations.MapDelete("/{id:long}", async (long id, JobPilotDbContext db) =>
    {
        var now = DateTimeOffset.UtcNow;
        // Atomic state and expiry predicates prevent revocation from racing redemption.
        // A single translated UPDATE keeps provider value conversions (SQLite stores timestamps as UTC ticks).
        var updated = await db.Invitations
            .Where(item => item.Id == id && !item.IsRevoked && item.RedeemedAt == null && item.ExpiresAt > now)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.IsRevoked, true).SetProperty(item => item.RevokedAt, now));
        return updated == 1 ? Results.NoContent() : Results.NotFound();
    })
    .WithName("RevokeInvitation").WithSummary("Revoke an unused invitation")
    .WithDescription("Admin only. Requires authentication, Admin role, and X-XSRF-TOKEN.")
    .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status401Unauthorized).Produces(StatusCodes.Status403Forbidden).Produces(StatusCodes.Status404NotFound);

static async Task<IResult> CreateInvitationAsync(InviteRequest? request, HttpContext context, JobPilotDbContext db, InvitationOptions options, InvitationCapacityOptions capacity, SemaphoreSlim capacityGate)
{
    var days = request?.ExpiryDays ?? options.DefaultExpiryDays;
    if (days is < 1 or > 30) return Results.ValidationProblem(new Dictionary<string, string[]> { ["expiryDays"] = ["Expiry must be between 1 and 30 days."] });
    var issuerId = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    if (issuerId is null) return Results.Unauthorized();
    var sqliteLock = db.Database.IsSqlite();
    if (sqliteLock) await capacityGate.WaitAsync(context.RequestAborted);
    try
    {
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, context.RequestAborted);
        var summary = await GetInvitationCapacityAsync(db, capacity.MaximumUsers, now);
        if (summary.RemainingSlots <= 0)
            return Results.Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "User capacity has been reached." });
        var code = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var invitation = new Invitation { CodeHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))), CreatedByUserId = issuerId, CreatedAt = now, ExpiresAt = now.AddDays(days) };
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(context.RequestAborted);
        await transaction.CommitAsync(context.RequestAborted);
        return Results.Created($"/api/v1/invitations/{invitation.Id}", new { id = invitation.Id, code, expiresAt = invitation.ExpiresAt });
    }
    finally { if (sqliteLock) capacityGate.Release(); }
}
static InvitationDetails ToInvitationDetails(InvitationProjection row, DateTimeOffset now)
{
    var status = row.RedeemedAt is not null ? "redeemed" : row.IsRevoked ? "revoked" : row.ExpiresAt <= now ? "expired" : "unused";
    return new InvitationDetails(row.Id, status, row.CreatedAt, row.ExpiresAt, row.RedeemedAt,
        row.CreatedByUserId, row.RedeemedByUserId, row.RedeemedByEmail, row.RevokedAt);
}
static async Task<InvitationCapacity> GetInvitationCapacityAsync(JobPilotDbContext db, int maximumUsers, DateTimeOffset now)
{
    var activeUsers = await (from user in db.Users
                             join userRole in db.UserRoles on user.Id equals userRole.UserId
                             join role in db.Roles on userRole.RoleId equals role.Id
                             where role.Name == RoleNames.User
                             select user.Id).CountAsync();
    var candidateExpirations = await db.Invitations.Where(item => !item.IsRevoked && item.RedeemedAt == null).Select(item => item.ExpiresAt).ToArrayAsync();
    var reservedInvitations = candidateExpirations.Count(expiresAt => expiresAt > now);
    return new InvitationCapacity(maximumUsers, activeUsers, reservedInvitations, maximumUsers - activeUsers - reservedInvitations);
}

app.Run();

static string? GetArgumentValue(IReadOnlyList<string> arguments, string name)
{
    for (var index = 0; index < arguments.Count - 1; index++)
        if (arguments[index].Equals(name, StringComparison.OrdinalIgnoreCase)) return arguments[index + 1];
    return null;
}

static async Task<int> ToggleSourceAsync(JobPilotDbContext db, IReadOnlyList<string> arguments)
{
    var code = GetArgumentValue(arguments, "--code");
    var enable = arguments.Contains("--enable", StringComparer.Ordinal);
    var disable = arguments.Contains("--disable", StringComparer.Ordinal);
    if (string.IsNullOrWhiteSpace(code) || (enable && disable))
    {
        Console.Error.WriteLine("Usage: --discovery-source --code <source-code> [--enable | --disable]");
        return 2;
    }
    var source = await db.JobSources.SingleOrDefaultAsync(item => item.Code == code);
    if (source is null)
    {
        Console.Error.WriteLine($"JobSource '{code}' does not exist.");
        return 2;
    }
    if (enable || disable)
    {
        source.IsEnabled = enable;
        source.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }
    Console.WriteLine($"{source.Code}: IsEnabled={source.IsEnabled}");
    return 0;
}

// Read-only counts. Never print navigation URLs or query strings.
static async Task<int> PrintAggregatorReportAsync(IServiceProvider services, CancellationToken cancellationToken)
{
    Console.WriteLine(await ApplicationLinkReport.ReadAsync(services.GetRequiredService<JobPilotDbContext>(),
        services.GetRequiredService<ApplicationLinks>(), services.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken));
    return 0;
}

static void PrintQuota(SerpApiQuota quota) =>
    Console.WriteLine($"SerpApi quota: monthly={quota.SearchesPerMonth?.ToString() ?? "unknown"} totalLeft={quota.TotalSearchesLeft?.ToString() ?? "unknown"} planLeft={quota.PlanSearchesLeft?.ToString() ?? "unknown"} usedThisMonth={quota.ThisMonthUsage?.ToString() ?? "unknown"} lastHour={quota.LastHourSearches?.ToString() ?? "unknown"}");

static async Task<int> RunGoogleJobsSmokeAsync(IGoogleJobsSourceAdapter adapter, GoogleJobsRunSettings settings, CancellationToken cancellationToken)
{
    if (!adapter.IsOperational)
    {
        Console.Error.WriteLine(adapter.UnavailableReason);
        return 2;
    }

    Console.WriteLine($"Google Jobs smoke: query='{settings.Keywords.FirstOrDefault()}' location='{settings.Location}' maxSearches=1");

    var jobs = 0;
    var links = 0;
    var sourceCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    var fieldHits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    try
    {
        await foreach (var job in adapter.DiscoverAsync(settings, cancellationToken))
        {
            jobs++;
            links += job.ApplicationLinks.Count;
            foreach (var link in job.ApplicationLinks)
                sourceCounts[link.SourceCode] = sourceCounts.GetValueOrDefault(link.SourceCode) + 1;
            void Hit(string field, bool present) => fieldHits[field] = fieldHits.GetValueOrDefault(field) + (present ? 1 : 0);
            Hit("title", !string.IsNullOrWhiteSpace(job.Title));
            Hit("company", !string.IsNullOrWhiteSpace(job.CompanyName));
            Hit("location", !string.IsNullOrWhiteSpace(job.Location));
            Hit("description", !string.IsNullOrWhiteSpace(job.Description));
            Hit("salary", !string.IsNullOrWhiteSpace(job.SalaryText));
            Hit("employmentType", !string.IsNullOrWhiteSpace(job.EmploymentType));
            Hit("postedAt", !string.IsNullOrWhiteSpace(job.PostedText));
            Hit("applyLinks", job.ApplicationLinks.Count > 0);
        }
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine(exception is SourceBlockedException or InvalidDataException
            ? exception.Message : "Google Jobs smoke failed during account verification or search.");
        return 2;
    }

    Console.WriteLine($"jobs={jobs} applicationLinks={links} searchesUsed={adapter.SearchesUsed}");
    Console.WriteLine("sourceDistribution=" + string.Join(", ", sourceCounts.OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key}:{pair.Value}")));
    if (jobs > 0)
        Console.WriteLine("fieldCompleteness=" + string.Join(", ", fieldHits.Select(pair => $"{pair.Key}:{pair.Value * 100 / jobs}%")));
    if (adapter.BudgetStopReason is { } stop) Console.WriteLine(stop);

    return 0;
}

static async Task<int> RunDeepSeekFetchSmokeAsync(IJobDetailFetcher fetcher, string urlFile, int limit, CancellationToken cancellationToken)
{
    var urls = File.ReadAllLines(urlFile).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')).Take(limit).ToArray();
    if (urls.Length == 0)
    {
        Console.Error.WriteLine("No URLs in " + urlFile);
        return 2;
    }

    var successes = 0;
    foreach (var url in urls)
    {
        var result = await fetcher.FetchAsync(url, cancellationToken);
        var reason = result.Reason is null ? "" : " reason=" + SecretRedaction.Redact(result.Reason, null);
        Console.WriteLine($"deepseek fetch: status={result.Status} title='{result.PageTitle ?? ""}' contentLength={result.Markdown?.Length ?? 0}{reason}");
        if (result.Status == JobDetailFetchStatus.Success) successes++;
        await Task.Delay(TimeSpan.FromSeconds(Random.Shared.Next(3, 7)), cancellationToken);
    }
    Console.WriteLine($"summary: attempted={urls.Length} succeeded={successes} successRate={successes * 100d / urls.Length:0.#}%");
    return successes > 0 ? 0 : 2;
}

static async Task<int> ImportJobStreetSampleAsync(IServiceProvider services, string htmlPath, CancellationToken cancellationToken)
{
    await using var scope = services.CreateAsyncScope();
    var scoped = scope.ServiceProvider;
    var db = scoped.GetRequiredService<JobPilotDbContext>();
    var source = await db.JobSources.SingleOrDefaultAsync(item => item.Code == "jobstreet");
    if (source is null)
    {
        Console.Error.WriteLine("The 'jobstreet' JobSource row is missing; apply the latest migrations.");
        return 2;
    }

    var templateDirectory = Path.Combine(AppContext.BaseDirectory, "Discovery", "Templates");
    var catalog = TemplateCatalog.LoadFromDirectory(templateDirectory);
    if (!catalog.TryGetValue("jobstreet.list.v1", out var template))
    {
        Console.Error.WriteLine("jobstreet.list.v1 template is missing from " + templateDirectory);
        return 2;
    }

    var extractor = new TemplateDrivenExtractor(template);
    var extracted = extractor.ExtractListings(await File.ReadAllTextAsync(htmlPath, cancellationToken));
    var health = extractor.LastListingHealth;
    Console.WriteLine($"template: cards={extracted.Count} healthy={health.IsHealthy} requiredFieldSuccessRate={health.RequiredFieldSuccessRate * 100:0.#}% missing={string.Join(',', health.MissingFieldNames)}");

    var rawListings = extracted
        .Select(MapSampleListing)
        .Where(listing => !string.IsNullOrWhiteSpace(listing.Title) && !string.IsNullOrWhiteSpace(listing.CompanyName) && !string.IsNullOrWhiteSpace(listing.Url))
        .ToList();
    var repository = scoped.GetRequiredService<IJobDiscoveryRepository>();
    var result = await repository.RunSourceAsync(source, new OfflineSampleListingAdapter(rawListings), cancellationToken);
    Console.WriteLine($"jobstreet sample import: discovered={result.Discovered} created={result.Created} updated={result.Updated} duplicates={result.DuplicatesDetected} skipped={result.Skipped} errors={result.Errors} status={result.Status}");
    return result.Errors == 0 ? 0 : 2;
}

static RawJobListing MapSampleListing(ExtractedListing listing)
{
    DateTimeOffset? publishedAt = null;
    var postedAt = listing.Get("postedAt");
    if (DateTimeOffset.TryParse(postedAt, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
        publishedAt = parsed;
    return new RawJobListing
    {
        Title = listing.Get("title") ?? "",
        CompanyName = listing.Get("companyName") ?? "",
        Url = listing.Url,
        ExternalJobId = listing.Get("externalId"),
        Location = listing.Get("location"),
        DescriptionHtml = listing.Get("description"),
        SalaryText = listing.Get("salaryText"),
        EmploymentType = listing.Get("employmentType"),
        SourceStatus = "Active",
        PublishedAt = publishedAt
    };
}

static async Task<IResult> RegisterAsync(RegisterRequest request, JobPilotDbContext db, UserManager<ApplicationUser> users, SemaphoreSlim sqliteRedemptionGate, IOptions<InvitationCapacityOptions> capacity, CancellationToken cancellationToken)
{
    var email = request.Email?.Trim();
    if (string.IsNullOrWhiteSpace(email) || email.Length > 256 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email) ||
        string.IsNullOrWhiteSpace(request.Password) || request.Password.Length > 128 || string.IsNullOrWhiteSpace(request.InvitationCode))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["Email, password, and invitation code are required and must be valid."] });

    var useSqliteGate = db.Database.IsSqlite();
    if (useSqliteGate) await sqliteRedemptionGate.WaitAsync(cancellationToken);
    try
    {
        var now = DateTimeOffset.UtcNow;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.InvitationCode)));
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var invitation = await db.Invitations.SingleOrDefaultAsync(item => item.CodeHash == hash && !item.IsRevoked && item.RedeemedAt == null);
        if (invitation is null || invitation.ExpiresAt <= now)
        {
            await transaction.RollbackAsync();
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["invitationCode"] = ["Invitation code is invalid or unavailable."] });
        }

        var occupancy = await GetInvitationCapacityAsync(db, capacity.Value.MaximumUsers, now);
        if (occupancy.ActiveUsers + occupancy.ReservedInvitations > capacity.Value.MaximumUsers)
        {
            await transaction.RollbackAsync();
            return Results.Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "User capacity has been reached." });
        }
        var user = new ApplicationUser { UserName = email, Email = email };
        var created = await users.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            await transaction.RollbackAsync();
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["account"] = ["The account details are invalid or unavailable."] });
        }

        var roleResult = await users.AddToRoleAsync(user, RoleNames.User);
        if (!roleResult.Succeeded)
        {
            await transaction.RollbackAsync();
            return Results.Problem(statusCode: 500, title: "Registration could not be completed.");
        }

        var consumedAt = DateTimeOffset.UtcNow;
        if (invitation.ExpiresAt <= consumedAt)
        {
            await transaction.RollbackAsync();
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["invitationCode"] = ["Invitation code is invalid or unavailable."] });
        }
        var consumed = await db.Invitations.Where(item => item.Id == invitation.Id && !item.IsRevoked && item.RedeemedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.RedeemedAt, consumedAt).SetProperty(item => item.RedeemedByUserId, user.Id));
        if (consumed != 1)
        {
            await transaction.RollbackAsync();
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["invitationCode"] = ["Invitation code is invalid or unavailable."] });
        }

        await transaction.CommitAsync();
        return Results.Created("/api/v1/auth/me", new { email = user.Email });
    }
    finally
    {
        if (useSqliteGate) sqliteRedemptionGate.Release();
    }
}

static string ReadSecret()
{
    var value = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace && value.Length > 0) value.Length--;
        else if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
    }
    Console.WriteLine();
    return value.ToString();
}

public sealed class InvitationOptions
{
    public int DefaultExpiryDays { get; set; } = 7;
}
public sealed class InvitationCapacityOptions
{
    public int MaximumUsers { get; set; } = 10;
}

public sealed record RegisterRequest(string Email, string Password, string InvitationCode);
public sealed record LoginRequest(string Email, string Password);
public sealed record InviteRequest(int? ExpiryDays);
public sealed record InvitationCapacity(int MaxUsers, int ActiveUsers, int ReservedInvitations, int RemainingSlots);
public sealed record InvitationPage(IReadOnlyList<InvitationDetails> Items, int Page, int PageSize, int TotalCount);
public sealed record InvitationDetails(long Id, string Status, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? RedeemedAt, string CreatedByUserId, string? RedeemedByUserId, string? RedeemedByEmail, DateTimeOffset? RevokedAt);
public sealed record InvitationProjection(long Id, string CreatedByUserId, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? RedeemedAt, string? RedeemedByUserId, string? RedeemedByEmail, bool IsRevoked, DateTimeOffset? RevokedAt);

public static class SearchProfileApi
{
public static SearchProfileResponse ToSearchProfileResponse(JobPilot.Domain.SearchProfiles.SearchProfile profile) => new(
    profile.Id, profile.IsEnabled, profile.MinimumSalary, profile.MaximumSalary, profile.SalaryCurrency, profile.SalaryPeriod,
    profile.HighestEducation, profile.FieldOfStudy, profile.YearsOfExperience,
    // Timestamps are stored as UTC; SQLite reads them back with an unspecified kind, so mark them UTC for JSON ("Z").
    DateTime.SpecifyKind(profile.CreatedAt, DateTimeKind.Utc), DateTime.SpecifyKind(profile.UpdatedAt, DateTimeKind.Utc),
    profile.Keywords.Select(x => new SearchKeywordResponse(x.Keyword, x.Type)).ToArray(),
    profile.Locations.Select(x => new SearchLocationResponse(x.CountryCode, x.State, x.City)).ToArray(),
    profile.Skills.Select(x => x.SkillName).ToArray(), profile.EmploymentTypes.Select(x => x.Type).ToArray(), profile.WorkArrangements.Select(x => x.Type).ToArray());

public static Dictionary<string, string[]> ValidateSearchProfile(SearchProfileRequest? request)
{
    var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    void Add(string field, string message) { if (!errors.TryGetValue(field, out var list)) errors[field] = list = []; list.Add(message); }
    if (request is null)
    {
        Add("request", "A Search Profile request body is required.");
        return errors.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.Ordinal);
    }
    var prefs = request.JobPreferences;
    var background = request.ProfessionalBackground;
    if (prefs is null) Add("jobPreferences", "Job preferences are required.");
    if (background is null) Add("professionalBackground", "Professional background is required.");
    if (prefs is not null)
    {
        ValidateSalary(prefs.MinimumSalary, "jobPreferences.minimumSalary", Add);
        ValidateSalary(prefs.MaximumSalary, "jobPreferences.maximumSalary", Add);
        if (prefs.MinimumSalary.HasValue && prefs.MaximumSalary.HasValue && prefs.MinimumSalary > prefs.MaximumSalary) Add("jobPreferences.maximumSalary", "Maximum salary must be at least minimum salary.");
        var currency = prefs.SalaryCurrency ?? "MYR";
        if (!System.Text.RegularExpressions.Regex.IsMatch(currency, "^[A-Za-z]{3}$")) Add("jobPreferences.salaryCurrency", "Currency must be three letters.");
        if (prefs.SalaryPeriod.HasValue && !Enum.IsDefined(prefs.SalaryPeriod.Value)) Add("jobPreferences.salaryPeriod", "Salary period is invalid.");
        foreach (var value in prefs.EmploymentTypes ?? []) if (!Enum.IsDefined(value)) Add("jobPreferences.employmentTypes", "Employment type is invalid.");
        foreach (var value in prefs.WorkArrangements ?? []) if (!Enum.IsDefined(value)) Add("jobPreferences.workArrangements", "Work arrangement is invalid.");
    }
    if (background is not null)
    {
        if (background.HighestEducation.HasValue && !Enum.IsDefined(background.HighestEducation.Value)) Add("professionalBackground.highestEducation", "Education value is invalid.");
        if (background.FieldOfStudy?.Length > 120) Add("professionalBackground.fieldOfStudy", "Field of study cannot exceed 120 characters.");
        if (background.YearsOfExperience is < 0 or > MaximumYearsOfExperience) Add("professionalBackground.yearsOfExperience", "Experience must be between 0 and 60.");
        else if (background.YearsOfExperience is { } years && !HasAtMostDecimalPlaces(years, 1)) Add("professionalBackground.yearsOfExperience", "Experience can have at most 1 decimal place.");
        var skills = (background.Skills ?? []).Select(x => x?.Trim() ?? "").ToArray();
        if (skills.Any(string.IsNullOrWhiteSpace)) Add("professionalBackground.skills", "Skills cannot be empty.");
        if (skills.Any(x => x.Length > 80)) Add("professionalBackground.skills", "Skills cannot exceed 80 characters.");
        if (skills.Where(x => x.Length > 0).GroupBy(x => x, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) Add("professionalBackground.skills", "Skills must be unique.");
    }
    if (request.Keywords?.Any(x => x is null) == true) Add("keywords", "Keywords cannot contain null entries.");
    var keywords = (request.Keywords ?? []).Where(x => x is not null).Select(x => (Keyword: x.Keyword?.Trim() ?? "", x.Type)).ToArray();
    if (keywords.Any(x => x.Keyword.Length == 0 || x.Keyword.Length > 100 || !Enum.IsDefined(x.Type))) Add("keywords", "Keywords must be 1 to 100 characters and use a valid type.");
    if (keywords.Where(x => x.Keyword.Length > 0).GroupBy(x => x.Keyword, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) Add("keywords", "Keywords must be unique across Include and Exclude.");
    if (request.Locations?.Any(x => x is null) == true) Add("locations", "Locations cannot contain null entries.");
    var locations = (request.Locations ?? []).Where(x => x is not null).Select(x => (Country: x.CountryCode?.Trim().ToUpperInvariant() ?? "", State: x.State?.Trim() ?? "", City: x.City?.Trim() ?? "")).ToArray();
    if (locations.Any(x => !IsIsoCountryCode(x.Country) || (x.State.Length == 0 && x.City.Length == 0) || x.State.Length > 120 || x.City.Length > 120)) Add("locations", "Each location needs a valid ISO alpha-2 country code and a state or city within field limits.");
    if (locations.GroupBy(x => $"{x.Country}|{x.State}|{x.City}", StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) Add("locations", "Locations must be unique.");
    if (prefs?.EmploymentTypes?.GroupBy(x => x).Any(g => g.Count() > 1) == true) Add("jobPreferences.employmentTypes", "Employment types must be unique.");
    if (prefs?.WorkArrangements?.GroupBy(x => x).Any(g => g.Count() > 1) == true) Add("jobPreferences.workArrangements", "Work arrangements must be unique.");
    return errors.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.Ordinal);
}

// Matches the database columns: salary decimal(12,2), experience decimal(4,1). SQLite stores decimals as TEXT and
// does not enforce precision, and PostgreSQL silently rounds extra decimal places, so the API must reject them.
public const decimal MaximumSalary = 9_999_999_999.99m;
public const decimal MaximumYearsOfExperience = 60m;

private static void ValidateSalary(decimal? salary, string field, Action<string, string> add)
{
    if (salary is not { } value) return;
    if (value < 0) add(field, "Salary cannot be negative.");
    else if (value > MaximumSalary) add(field, "Salary cannot exceed 9,999,999,999.99.");
    else if (!HasAtMostDecimalPlaces(value, 2)) add(field, "Salary can have at most 2 decimal places.");
}

// Compares numerically, so trailing zeros such as 5000.000 are accepted as 5000.
private static bool HasAtMostDecimalPlaces(decimal value, int places) => decimal.Round(value, places) == value;

private static bool IsIsoCountryCode(string value)
{
    if (!System.Text.RegularExpressions.Regex.IsMatch(value, "^[A-Z]{2}$")) return false;
    try { _ = new System.Globalization.RegionInfo(value); return true; }
    catch (ArgumentException) { return false; }
}
}

public partial class Program
{
    public static bool HasPasswordArgument(IEnumerable<string> arguments) =>
        arguments.Any(argument => argument.StartsWith("--password", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Development-only adapter that replays listings extracted from a user-saved page. It feeds the
/// normal discovery persistence pipeline without any network access and is not registered in DI.
/// </summary>
public sealed class OfflineSampleListingAdapter(IReadOnlyList<RawJobListing> listings) : IJobSourceAdapter
{
    public string SourceCode => "jobstreet";
    public bool IsOperational => true;
    public string? UnavailableReason => null;

    public async IAsyncEnumerable<RawJobListing> DiscoverAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var listing in listings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return listing;
            await Task.Yield();
        }
    }
}
