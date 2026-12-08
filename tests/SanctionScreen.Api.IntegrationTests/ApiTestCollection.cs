namespace SanctionScreen.Api.IntegrationTests;

/// <summary>
/// Ties every test class in this assembly to one shared <see cref="ApiTestFixture"/>
/// instance — one SQL Server container, one imported synthetic list, one
/// running API — rather than each test class paying for its own container
/// startup. xUnit runs test classes within the same collection sequentially
/// against each other (only different collections run in parallel), which is
/// exactly what sharing one mutable fixture like this needs.
/// </summary>
[CollectionDefinition("Api collection")]
public sealed class ApiTestCollection : ICollectionFixture<ApiTestFixture>
{
}
