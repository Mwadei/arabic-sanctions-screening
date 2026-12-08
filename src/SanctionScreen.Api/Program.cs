using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;
using SanctionScreen.Api.Auth;
using SanctionScreen.Api.Composition;
using SanctionScreen.Api.ErrorHandling;
using SanctionScreen.Api.HealthChecks;
using SanctionScreen.Api.RateLimiting;
using SanctionScreen.Api.Swagger;
using SanctionScreen.Infrastructure.Migrations;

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

string connectionString = builder.Configuration.GetConnectionString("SanctionScreen") ?? string.Empty;
builder.Services.AddSingleton(new SqlServerHealthCheck(connectionString));
builder.Services.AddHealthChecks().AddCheck<SqlServerHealthCheck>("database");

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

// Apply any migration not yet applied to the configured database on
// startup — the "proper trigger" docs/PLAN.md's Phase 3 entry deferred to
// Phase 4, replacing the "run this by hand" instructions there. Only
// attempted when a connection string is actually configured, so the app can
// still start (and GET /health correctly report the database as unreachable)
// in an environment where one simply hasn't been set yet.
if (!string.IsNullOrEmpty(connectionString))
{
    string migrationsDirectory = builder.Configuration["Database:MigrationsDirectory"]
        ?? RepoPaths.DefaultMigrationsDirectory(builder.Environment);

    var migrationRunner = new MigrationRunner(connectionString, migrationsDirectory);
    IReadOnlyList<string> applied = await migrationRunner.ApplyAsync();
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

app.UseRateLimiter();

app.UseMiddleware<ApiKeyAuthMiddleware>();

app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
