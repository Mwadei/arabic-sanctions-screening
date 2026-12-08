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
        string connectionString = configuration.GetConnectionString("SanctionScreen") ?? string.Empty;

        var screeningOptions = new ScreeningApiOptions();
        configuration.GetSection(ScreeningApiOptions.SectionName).Bind(screeningOptions);
        services.AddSingleton(screeningOptions);

        var ofacOptions = new OfacImportOptions();
        configuration.GetSection(OfacImportOptions.SectionName).Bind(ofacOptions);

        string syntheticCsvPath = configuration["ListImport:SyntheticCsvPath"]
            ?? RepoPaths.DefaultSyntheticCsvPath(environment);

        // Repositories (Infrastructure implementations of Application's ports).
        services.AddScoped<ICandidateLookupRepository>(_ => new CandidateLookupRepository(connectionString));
        services.AddScoped<ICandidateDetailRepository>(_ => new CandidateDetailRepository(connectionString));
        services.AddScoped<IScreeningAuditRepository>(_ => new ScreeningAuditRepository(connectionString));
        services.AddScoped<IEntityRepository>(_ => new EntityRepository(connectionString));
        services.AddScoped<IListStatusRepository>(_ => new ListStatusRepository(connectionString));

        // A single shared HttpClient is enough here: ListImportService only
        // ever uses it to build a short-lived OfacSdnListSource per refresh
        // call, the same pattern docs/PLAN.md's manual-run instructions use.
        services.AddSingleton(new HttpClient());
        services.AddScoped<IListImportService>(sp => new ListImportService(
            connectionString, syntheticCsvPath, ofacOptions, sp.GetRequiredService<HttpClient>()));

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
}
