namespace SanctionScreen.Api.Composition;

/// <summary>
/// Resolves default filesystem locations the API needs but that aren't
/// naturally scoped to the project directory: the migrations folder and the
/// synthetic sample CSV both live at the repository root, two levels above
/// <c>src/SanctionScreen.Api</c> (its content root when run via
/// <c>dotnet run</c> from that directory, which is how this project is
/// normally run locally). Both are still fully overridable via configuration
/// ("Database:MigrationsDirectory", "ListImport:SyntheticCsvPath") for any
/// deployment shape where that assumption doesn't hold (e.g. the Docker
/// image, which copies the repo into its own layout).
/// </summary>
public static class RepoPaths
{
    public static string RepositoryRoot(IHostEnvironment environment)
        => Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", ".."));

    /// <summary>
    /// The default migrations folder for the configured <c>Database:Provider</c>
    /// ("SqlServer", the default, or "Postgres") — <c>database/migrations</c>
    /// or <c>database/migrations-postgres</c> respectively. Still fully
    /// overridable via <c>Database:MigrationsDirectory</c>, same as before
    /// this parameter was added.
    /// </summary>
    public static string DefaultMigrationsDirectory(IHostEnvironment environment, string provider)
        => string.Equals(provider, "Postgres", StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(RepositoryRoot(environment), "database", "migrations-postgres")
            : Path.Combine(RepositoryRoot(environment), "database", "migrations");

    public static string DefaultSyntheticCsvPath(IHostEnvironment environment)
        => Path.Combine(RepositoryRoot(environment), "data", "sample", "synthetic-list.csv");
}
