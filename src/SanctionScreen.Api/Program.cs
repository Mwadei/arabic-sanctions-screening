using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using SanctionScreen.Api.Auth;
using SanctionScreen.Api.Composition;
using SanctionScreen.Api.ErrorHandling;
using SanctionScreen.Api.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SanctionScreen.Api.RateLimiting;
using SanctionScreen.Api.Swagger;
using SanctionScreen.Infrastructure.Migrations;
using SanctionScreen.Infrastructure.Postgres.Migrations;

var builder = WebApplication.CreateBuilder(args);

// Structured JSON logging on the console, everywhere. Full names are never
// logged at Information level or above — see docs/DECISIONS.md and
// SanctionScreen.Application.NameHasher.
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();

builder.Services.AddControllers();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "SanctionScreen API",
        Version = "v1",
        Description = "Arabic-aware sanctions name screening. Try the screening endpoints against the synthetic sample list " +
                      "(data/sample/synthetic-list.csv) — the default example matches synthetic entity SYN-001.",
    });
    options.OperationFilter<ScreeningExamplesOperationFilter>();
});

builder.Services.Configure<ApiKeyOptions>(builder.Configuration.GetSection(ApiKeyOptions.SectionName));
builder.Services.Configure<RateLimitOptions>(builder.Configuration.GetSection(RateLimitOptions.SectionName));

builder.Services.AddSanctionScreenServices(builder.Configuration, builder.Environment);

// Registered as a factory, not a precomputed instance: the connection string
// (and, as of the dual-provider change, "Database:Provider") is read from
// IConfiguration (resolved from DI) only once something actually asks the
// container for the registered IHealthCheck, which happens after the host
// has fully built. Reading builder.Configuration directly into a local here
// instead would capture whatever was configured *before* builder.Build() runs
// — fine from a published appsettings.json/environment-variable/user-secrets
// value, but wrong for a WebApplicationFactory-based test host (see
// SanctionScreen.Api.IntegrationTests/ApiTestFixture.cs), whose
// ConfigureAppConfiguration override only takes effect as part of that same
// Build() call and so would never reach a value already captured before it.
//
// Registered against the IHealthCheck interface (not either concrete type)
// so the same "database" check name resolves to whichever provider is
// actually configured — SqlServerHealthCheck is untouched from before this
// change; PostgresHealthCheck is its direct PostgreSQL equivalent — see
// docs/DECISIONS.md.
builder.Services.AddSingleton<IHealthCheck>(sp =>
{
    var configuration = sp.GetRequiredService<IConfiguration>();
    string connectionString = configuration.GetConnectionString("SanctionScreen") ?? string.Empty;
    string provider = configuration["Database:Provider"] ?? "SqlServer";
    return string.Equals(provider, "Postgres", StringComparison.OrdinalIgnoreCase)
        ? new PostgresHealthCheck(connectionString)
        : new SqlServerHealthCheck(connectionString);
});
builder.Services.AddHealthChecks().AddCheck<IHealthCheck>("database");

var rateLimitOptions = builder.Configuration.GetSection(RateLimitOptions.SectionName).Get<RateLimitOptions>() ?? new RateLimitOptions();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        string partitionKey = httpContext.Request.Headers["X-Api-Key"].FirstOrDefault()
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = rateLimitOptions.PermitLimit,
            Window = TimeSpan.FromSeconds(rateLimitOptions.WindowSeconds),
            QueueLimit = rateLimitOptions.QueueLimit,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        });
    });
});

var app = builder.Build();

// Read only now, after Build(): app.Configuration is the fully-built
// configuration, so this reflects any override a test host applied via
// WebApplicationFactory's ConfigureAppConfiguration (see the comment on the
// SqlServerHealthCheck registration above for the full explanation — reading
// builder.Configuration into a local before Build() would have silently
// missed that override).
string connectionString = app.Configuration.GetConnectionString("SanctionScreen") ?? string.Empty;

// Apply any migration not yet applied to the configured database on
// startup — the "proper trigger" docs/PLAN.md's Phase 3 entry deferred to
// Phase 4, replacing the "run this by hand" instructions there. Only
// attempted when a connection string is actually configured, so the app can
// still start (and GET /health correctly report the database as unreachable)
// in an environment where one simply hasn't been set yet.
if (!string.IsNullOrEmpty(connectionString))
{
    string databaseProvider = app.Configuration["Database:Provider"] ?? "SqlServer";
    string migrationsDirectory = app.Configuration["Database:MigrationsDirectory"]
        ?? RepoPaths.DefaultMigrationsDirectory(builder.Environment, databaseProvider);

    IReadOnlyList<string> applied = string.Equals(databaseProvider, "Postgres", StringComparison.OrdinalIgnoreCase)
        ? await new PostgresMigrationRunner(connectionString, migrationsDirectory).ApplyAsync()
        : await new MigrationRunner(connectionString, migrationsDirectory).ApplyAsync();
    if (applied.Count > 0)
    {
        app.Logger.LogInformation("Applied {Count} database migration(s): {Migrations}", applied.Count, string.Join(", ", applied));
    }
}
else
{
    app.Logger.LogWarning("No connection string configured (ConnectionStrings:SanctionScreen) — skipping migrations at startup.");
}

app.UseScreeningExceptionHandling();

app.UseSwagger();
app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "SanctionScreen API v1"));

app.UseHttpsRedirection();

// Serves wwwroot/ (the static demo page) — UseDefaultFiles so "/" resolves
// to index.html. Placed ahead of the API-key middleware (which only ever
// inspects "/api/v1/*" paths anyway, so ordering here is about clarity, not
// correctness): the demo page itself, its script, and its stylesheet must be
// reachable with no API key at all, the same way Swagger UI already is.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRateLimiter();

app.UseMiddleware<ApiKeyAuthMiddleware>();

app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

// Development-only, same-origin convenience for wwwroot's static demo page:
// hands it the server's own configured API key so a developer can open the
// page and run a real screening call with zero manual setup (no config file
// to hand-edit, no key to copy out of user-secrets). Deliberately NOT under
// "/api/v1" (so ApiKeyAuthMiddleware never touches it) and deliberately
// gated to Development so this convenience can never ship in a
// production-configured deployment — see docs/DECISIONS.md for the full
// reasoning and why this is an accepted trade-off for a demo page, not a
// security boundary.
if (app.Environment.IsDevelopment())
{
    app.MapGet("/demo/config", (IOptions<ApiKeyOptions> apiKeyOptions) =>
        Results.Json(new { apiKey = apiKeyOptions.Value.ApiKey }));
}

app.Run();

/// <summary>
/// Exposes the compiler-generated top-level-statement <c>Program</c> class as
/// <c>public partial</c> so <c>SanctionScreen.Api.IntegrationTests</c> can use
/// <c>WebApplicationFactory&lt;Program&gt;</c> from a different assembly —
/// otherwise the generated class is internal and invisible outside this one.
/// </summary>
public partial class Program
{
}
