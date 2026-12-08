using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Entities;
using SanctionScreen.Application.Tests.Fakes;

namespace SanctionScreen.Application.Tests.Entities;

public sealed class GetEntityByIdQueryHandlerTests
{
    [Fact]
    public async Task GetById_ReturnsTheEntityWithItsAliases()
    {
        var entity = new EntityDetail(
            1, "SYNTHETIC", "SYN-001", "Person", "محمد الرشيدي", "SYN-SANCTIONS-A", null, null, null,
            new[] { new EntityAliasDetail(1, "Mohammed Al-Rashidi", "aka") },
            Array.Empty<EntityAttributeDetail>());

        var handler = new GetEntityByIdQueryHandler(new FakeEntityRepository(new Dictionary<long, EntityDetail> { [1] = entity }));

        EntityDetail? result = await handler.HandleAsync(new GetEntityByIdQuery(1), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("SYN-001", result!.SourceId);
        Assert.Single(result.Aliases);
    }

    [Fact]
    public async Task GetById_ReturnsNullWhenNotFound()
    {
        var handler = new GetEntityByIdQueryHandler(new FakeEntityRepository(new Dictionary<long, EntityDetail>()));

        EntityDetail? result = await handler.HandleAsync(new GetEntityByIdQuery(999), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetById_RejectsANonPositiveId()
    {
        var handler = new GetEntityByIdQueryHandler(new FakeEntityRepository(new Dictionary<long, EntityDetail>()));

        await Assert.ThrowsAsync<ScreeningValidationException>(() => handler.HandleAsync(new GetEntityByIdQuery(0), CancellationToken.None));
    }
}
