namespace SanctionScreen.Application.Abstractions;

public sealed record EntityAliasDetail(long Id, string AliasName, string AliasType);

public sealed record EntityAttributeDetail(DateOnly? DateOfBirth, string? Nationality, string? PlaceOfBirth);

public sealed record EntityDetail(
    long Id,
    string SourceList,
    string SourceId,
    string EntityType,
    string PrimaryName,
    string? Programs,
    string? Remarks,
    DateOnly? ListedDate,
    DateOnly? UpdatedDate,
    IReadOnlyList<EntityAliasDetail> Aliases,
    IReadOnlyList<EntityAttributeDetail> Attributes);

/// <summary>Full detail for one sanctions-list entity, including all of its aliases — see <c>usp_GetEntityDetail</c>.</summary>
public interface IEntityRepository
{
    Task<EntityDetail?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
}
