namespace SanctionScreen.Infrastructure.Import;

/// <summary>
/// Something that can be read into a flat list of <see cref="ParsedEntity"/>
/// records: the synthetic sample CSV, or the real OFAC SDN list. Keeping this
/// as a narrow interface is what lets <see cref="ListImporter"/> stage and
/// merge either source with identical code.
/// </summary>
public interface IListSource
{
    /// <summary>The value stored in SourceList/ListImportRun.SourceList for everything this source produces.</summary>
    string SourceListName { get; }

    Task<IReadOnlyList<ParsedEntity>> ReadAsync(CancellationToken cancellationToken = default);
}
