using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Entities;
using SanctionScreen.Application.Lists;
using SanctionScreen.Application.Options;
using SanctionScreen.Application.Screening;
using SanctionScreen.Infrastructure.Import;
using SqlServerRepos = SanctionScreen.Infrastructure.Repositories;
using PostgresRepos = SanctionScreen.Infrastructure.Postgres.Repositories;
using PostgresImport = SanctionScreen.Infrastructure.Postgres.Import;

namespace SanctionScreen.Api.Composition;

/// <summary>
/// The whole composition root for Application + Infrastructure, in one place
/// in the Api project. Every registration here is explicit (no assembly
/// scanning package, no reflection beyond what <see cref="Dispatcher"/>
/// itself already does) — see docs/DECISIONS.md for why: it keeps both
/// Application and Infrastructure free of any dependency-injection NuGet
/// package, since only this Web SDK project needs one, and it already has it
/// as part of the ASP.NET Core shared framework.
/// </summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddSanctionScreenServices(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var screeningOptions = new ScreeningApiOptions();
        configuration.GetSection(ScreeningApiOptions.SectionName).Bind(screeningOptions);
        services.AddSingleton(screeningOptions);

        var ofacOptions = new OfacImportOptions();
        configuration.GetSection(OfacImportOptions.SectionName).Bind(ofacOptions);

        string syntheticCsvPath = configuration["ListImport:SyntheticCsvPath"]
            ?? RepoPaths.DefaultSyntheticCsvPath(environment);

        // Repositories (Infrastructure implementations of Application's ports).
        //
        // Each factory below resolves the connection string — AND, as of the
        // dual-provider change, the "Database:Provider" switch — from
        // IConfiguration *inside* the delegate — i.e. lazily, the first time
        // DI actually creates the scoped instance — rather than closing over
        // a value read once up front. This matters: AddSanctionScreenServices
        // runs from Program.cs before builder.Build() is called, while a
        // test host (WebApplicationFactory's ConfigureAppConfiguration, used
        // by SanctionScreen.Api.IntegrationTests to point at its isolated
        // Testcontainers database) only takes effect as part of that Build()
        // call. A connection string (or provider name) captured here as a
        // plain local would therefore always be the pre-override value — on
        // this machine that silently happened to be a real, working
        // connection string from user-secrets (so it went unnoticed
        // locally), but in CI, with no user-secrets present, it was the empty
        // appsettings.json placeholder, which fails outright. Resolving
        // IConfiguration from the request-time service provider instead means
        // every repository gets whatever connection string and provider is
        // in the final, fully-built configuration — see docs/DECISIONS.md.
        //
        // "Database:Provider" ("SqlServer", the default when unset, or
        // "Postgres") picks which concrete Infrastructure project's
        // repositories/importer get constructed; both implement the exact
        // same SanctionScreen.Application.Abstractions interfaces, so nothing
        // above or below this switch needs to know or care which one is
        // actually running — see docs/DECISIONS.md "Dual-provider data
        // access" entry.
        services.AddScoped<ICandidateLookupRepository>(sp => IsPostgres(sp)
            ? new PostgresRepos.CandidateLookupRepository(ResolveConnectionString(sp))
            : new SqlServerRepos.CandidateLookupRepository(ResolveConnectionString(sp)));
        services.AddScoped<ICandidateDetailRepository>(sp => IsPostgres(sp)
            ? new PostgresRepos.CandidateDetailRepository(ResolveConnectionString(sp))
            : new SqlServerRepos.CandidateDetailRepository(ResolveConnectionString(sp)));
        services.AddScoped<IScreeningAuditRepository>(sp => IsPostgres(sp)
            ? new PostgresRepos.ScreeningAuditRepository(ResolveConnectionString(sp))
            : new SqlServerRepos.ScreeningAuditRepository(ResolveConnectionString(sp)));
        services.AddScoped<IEntityRepository>(sp => IsPostgres(sp)
            ? new PostgresRepos.EntityRepository(ResolveConnectionString(sp))
            : new SqlServerRepos.EntityRepository(ResolveConnectionString(sp)));
        services.AddScoped<IListStatusRepository>(sp => IsPostgres(sp)
            ? new PostgresRepos.ListStatusRepository(ResolveConnectionString(sp))
            : new SqlServerRepos.ListStatusRepository(ResolveConnectionString(sp)));

        // A single shared HttpClient is enough here: ListImportService only
        // ever uses it to build a short-lived OfacSdnListSource per refresh
        // call, the same pattern docs/PLAN.md's manual-run instructions use.
        // The same OfacImportOptions/syntheticCsvPath feed both providers'
        // import service — only the destination database differs.
        services.AddSingleton(new HttpClient());
        services.AddScoped<IListImportService>(sp => IsPostgres(sp)
            ? new PostgresImport.PostgresListImportService(ResolveConnectionString(sp), syntheticCsvPath, ofacOptions, sp.GetRequiredService<HttpClient>())
            : new ListImportService(ResolveConnectionString(sp), syntheticCsvPath, ofacOptions, sp.GetRequiredService<HttpClient>()));

        // CQRS plumbing. Dispatcher must be Scoped, not Singleton: it takes
        // a plain IServiceProvider and resolves handlers from it on every
        // call, and a Singleton only ever receives the root provider, which
        // cannot resolve the Scoped handlers/repositories below (ASP.NET
        // Core's scope validation catches this at runtime with "Cannot
        // resolve scoped service from root provider" — found during this
        // phase's manual verification, see docs/DECISIONS.md).
        services.AddScoped<IDispatcher, Dispatcher>();
        services.AddScoped<NameScreeningEngine>();
        services.AddScoped<ICommandHandler<ScreenNameCommand, ScreeningResult>, ScreenNameCommandHandler>();
        services.AddScoped<ICommandHandler<ScreenBatchCommand, IReadOnlyList<ScreeningResult>>, ScreenBatchCommandHandler>();
        services.AddScoped<IQueryHandler<GetEntityByIdQuery, EntityDetail?>, GetEntityByIdQueryHandler>();
        services.AddScoped<IQueryHandler<GetListStatusQuery, IReadOnlyList<ListStatusEntry>>, GetListStatusQueryHandler>();
        services.AddScoped<ICommandHandler<RefreshListsCommand, ImportSummary>, RefreshListsCommandHandler>();

        return services;
    }

    /// <summary>
    /// Reads <c>ConnectionStrings:SanctionScreen</c> from the request-time
    /// <see cref="IConfiguration"/> (resolved from DI, after the host has
    /// fully built) rather than a value captured during service registration
    /// (resolved before the host builds) — see the long comment above this
    /// method's call sites for why that distinction is the whole fix.
    /// </summary>
    private static string ResolveConnectionString(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<IConfiguration>().GetConnectionString("SanctionScreen") ?? string.Empty;

    /// <summary>
    /// Reads <c>Database:Provider</c> the same lazy, request-time way as
    /// <see cref="ResolveConnectionString"/> — "SqlServer" (the default when
    /// the key is unset, so nothing changes for anyone not setting it) or
    /// "Postgres".
    /// </summary>
    private static bool IsPostgres(IServiceProvider serviceProvider) =>
        string.Equals(
            serviceProvider.GetRequiredService<IConfiguration>()["Database:Provider"] ?? "SqlServer",
            "Postgres",
            StringComparison.OrdinalIgnoreCase);
}
