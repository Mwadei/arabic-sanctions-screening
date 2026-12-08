using SanctionScreen.Application.Abstractions;
using SanctionScreen.Matching;

namespace SanctionScreen.Application.Screening;

/// <summary>One ranked candidate above the screening threshold, with its full Phase 2 match explanation.</summary>
public sealed record ScreeningMatch(
    long EntityId,
    string SourceList,
    string SourceId,
    string EntityType,
    string MatchedName,
    double Score,
    bool IsMatch,
    IReadOnlyList<MatchExplanationEntry> Explanation);

/// <summary>Result of screening one name against the list.</summary>
public sealed record ScreeningResult(
    string QueryName,
    double ThresholdUsed,
    IReadOnlyList<ScreeningMatch> Matches,
    int DurationMs);

public sealed record ScreenNameCommand(
    string Name,
    double? Threshold,
    string? EntityType,
    DateOnly? DateOfBirth,
    string? Nationality,
    int? MaxResults) : ICommand<ScreeningResult>;

public sealed record ScreenBatchCommand(
    IReadOnlyList<string> Names,
    double? Threshold,
    string? EntityType,
    int? MaxResults) : ICommand<IReadOnlyList<ScreeningResult>>;
