using JobPilot.Infrastructure.Identity;
using JobPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
}
