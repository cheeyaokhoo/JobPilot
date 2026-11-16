using JobPilot.Infrastructure;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info = new OpenApiInfo
        {
            Title = "JobPilot API",
            Version = "v1",
            Description = "JSON API for JobPilot. Cookie authentication and anti-forgery conventions are prepared for future protected endpoints."
        };
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            ["CookieAuth"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Cookie,
                Name = "JobPilot.Auth",
                Description = "HTTP-only ASP.NET Core Identity application cookie. Protected endpoints will declare this requirement when implemented."
            }
        };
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
builder.Services.AddJobPilotInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseAuthentication();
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

var platform = app.MapGroup("/api/v1").WithTags("Platform");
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

app.Run();

public partial class Program;
