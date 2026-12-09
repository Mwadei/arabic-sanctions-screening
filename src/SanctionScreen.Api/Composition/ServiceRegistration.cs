using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Entities;
using SanctionScreen.Application.Lists;
using SanctionScreen.Application.Options;
using SanctionScreen.Application.Screening;
using SanctionScreen.Infrastructure.Import;
using SanctionScreen.Infrastructure.Repositories;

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
        // Each factory below resolves the connection string from IConfiguration
        // *inside* the delegate — i.e. lazily, the first time DI actually
        // creates the scoped instance — rather than closing over a value read
        // once up front. This matters: AddSanctionScreenServices runs from
        // Program.cs before builder.Build() is called, while a test host
        // (WebApplicationFactory's ConfigureAppConfiguration, used by
        // SanctionScreen.Api.IntegrationTests to point at its isolated
        // Testcontainers database) only takes effect as part of that Build()
        // call. A connection string captured here as a plain local would
        // therefore always be the pre-override value — on this machine that
        // silently happened to be a real, working connection string from
        // user-secrets (so it went unnoticed locally), but in CI, with no
        // user-secrets present, it was the empty appsettings.json placeholder,
        // which fails outright. Resolving IConfiguration from the request-time
        // service provider instead means every repository gets whatever
        // connection string is in the final, fully-built configuration — see
        // docs/DECISIONS.md.
        services.AddScoped<ICandidateLookupRepository>(sp => new CandidateLookupRepository(ResolveConnectionString(sp)));
        services.AddScoped<ICandidateDetailRepository>(sp => new CandidateDetailRepository(ResolveConnectionString(sp)));
        services.AddScoped<IScreeningAuditRepository>(sp => new ScreeningAuditRepository(ResolveConnectionString(sp)));
        services.AddScoped<IEntityRepository>(sp => new EntityRepository(ResolveConnectionString(sp)));
        services.AddScoped<IListStatusRepository>(sp => new ListStatusRepository(ResolveConnectionString(sp)));

        // A single shared HttpClient is enough here: ListImportService only
        // ever uses it to build a short-lived OfacSdnListSource per refresh
        // call, the same pattern docs/PLAN.md's manual-run instructions use.
        services.AddSingleton(new HttpClient());
        services.AddScoped<IListImportService>(sp => new ListImportService(
            ResolveConnectionString(sp), syntheticCsvPath, ofacOptions, sp.GetRequiredService<HttpClient>()));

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
}
