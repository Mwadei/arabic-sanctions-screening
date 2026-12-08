using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Options;
using SanctionScreen.Domain.Entities;
using SanctionScreen.Matching;

namespace SanctionScreen.Application.Screening;

/// <summary>
/// The actual screening pipeline, shared by <see cref="ScreenNameCommandHandler"/>
/// and <see cref="ScreenBatchCommandHandler"/> so "screen a batch" is simply
/// "screen one name, repeated" rather than a second copy of this logic:
/// validate input, find candidates via the phonetic-key index, fetch each
/// candidate's aliases/attributes, score the input against the primary name
/// and every alias with <see cref="NameMatchEngine"/> (keeping whichever
/// spelling scores best), rank and cap the results, and write one
/// <see cref="IScreeningAuditRepository"/> row for the call.
/// </summary>
public sealed class NameScreeningEngine
{
    private readonly ICandidateLookupRepository _candidateLookupRepository;
    private readonly ICandidateDetailRepository _candidateDetailRepository;
    private readonly IScreeningAuditRepository _auditRepository;
    private readonly ScreeningApiOptions _options;

    public NameScreeningEngine(
        ICandidateLookupRepository candidateLookupRepository,
        ICandidateDetailRepository candidateDetailRepository,
        IScreeningAuditRepository auditRepository,
        ScreeningApiOptions options)
    {
        _candidateLookupRepository = candidateLookupRepository;
        _candidateDetailRepository = candidateDetailRepository;
        _auditRepository = auditRepository;
        _options = options;
    }

    public async Task<ScreeningResult> ScreenAsync(
        string name,
        double? threshold,
        string? entityType,
        DateOnly? dateOfBirth,
        string? nationality,
        int? maxResults,
        CancellationToken cancellationToken)
    {
        ValidateName(name);
        double effectiveThreshold = ValidateThreshold(threshold) ?? _options.DefaultThreshold;
        int effectiveMaxResults = ValidateMaxResults(maxResults) ?? _options.DefaultMaxResults;
        ValidateEntityType(entityType);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        IReadOnlyList<CandidateMatch> candidates = await FindCandidatesAsync(name, cancellationToken);

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            candidates = candidates
                .Where(c => string.Equals(c.EntityType, entityType, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        IReadOnlyDictionary<long, CandidateDetail> details = candidates.Count == 0
            ? new Dictionary<long, CandidateDetail>()
            : await _candidateDetailRepository.GetDetailsAsync(candidates.Select(c => c.Id), cancellationToken);

        var scoringOptions = new ScoringOptions { MatchThreshold = effectiveThreshold };
        var matches = new List<ScreeningMatch>();

        foreach (CandidateMatch candidate in candidates)
        {
            details.TryGetValue(candidate.Id, out CandidateDetail? detail);
            int secondarySignalMatches = CountSecondarySignals(dateOfBirth, nationality, detail);

            MatchResult best = ScoreBestSpelling(name, candidate, detail, scoringOptions, secondarySignalMatches);
            if (best.IsMatch)
            {
                matches.Add(new ScreeningMatch(
                    candidate.Id, candidate.SourceList, candidate.SourceId, candidate.EntityType,
                    best.MatchedName, best.Score, best.IsMatch, best.Explanation));
            }
        }

        List<ScreeningMatch> ranked = matches
            .OrderByDescending(m => m.Score)
            .Take(effectiveMaxResults)
            .ToList();

        stopwatch.Stop();
        int durationMs = (int)stopwatch.ElapsedMilliseconds;
        double? topScore = ranked.Count > 0 ? ranked[0].Score : null;

        await _auditRepository.WriteAsync(name, effectiveThreshold, ranked.Count, topScore, durationMs, cancellationToken);

        return new ScreeningResult(name, effectiveThreshold, ranked, durationMs);
    }

    private async Task<IReadOnlyList<CandidateMatch>> FindCandidatesAsync(string name, CancellationToken cancellationToken)
    {
        NormalizedName normalized = NormalizedNameBuilder.Build(name);

        List<string> phoneticKeys = normalized.Tokens
            .SelectMany(token => token.Spellings)
            .Select(PhoneticKeyGenerator.GenerateKey)
            .Where(key => key.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (phoneticKeys.Count == 0)
        {
            return Array.Empty<CandidateMatch>();
        }

        return await _candidateLookupRepository.GetCandidatesAsync(phoneticKeys, _options.MaxCandidatePoolSize, cancellationToken);
    }

    private static MatchResult ScoreBestSpelling(
        string inputName, CandidateMatch candidate, CandidateDetail? detail, ScoringOptions scoringOptions, int secondarySignalMatches)
    {
        MatchResult best = NameMatchEngine.Match(inputName, candidate.PrimaryName, scoringOptions, secondarySignalMatches);

        if (detail is not null)
        {
            foreach (string aliasName in detail.AliasNames)
            {
                MatchResult candidateResult = NameMatchEngine.Match(inputName, aliasName, scoringOptions, secondarySignalMatches);
                if (candidateResult.Score > best.Score)
                {
                    best = candidateResult;
                }
            }
        }

        return best;
    }

    private static int CountSecondarySignals(DateOnly? dateOfBirth, string? nationality, CandidateDetail? detail)
    {
        if (detail is null || detail.Attributes.Count == 0)
        {
            return 0;
        }

        int count = 0;

        if (dateOfBirth is not null && detail.Attributes.Any(a => a.DateOfBirth == dateOfBirth))
        {
            count++;
        }

        if (!string.IsNullOrWhiteSpace(nationality)
            && detail.Attributes.Any(a => string.Equals(a.Nationality?.Trim(), nationality.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            count++;
        }

        return count;
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ScreeningValidationException("name", "Name is required and cannot be empty.");
        }
    }

    private static double? ValidateThreshold(double? threshold)
    {
        if (threshold is null)
        {
            return null;
        }

        if (threshold.Value is < 0.0 or > 1.0)
        {
            throw new ScreeningValidationException("threshold", "Threshold must be between 0 and 1.");
        }

        return threshold;
    }

    private static int? ValidateMaxResults(int? maxResults)
    {
        if (maxResults is null)
        {
            return null;
        }

        if (maxResults.Value <= 0)
        {
            throw new ScreeningValidationException("maxResults", "maxResults must be a positive integer.");
        }

        return maxResults;
    }

    private static void ValidateEntityType(string? entityType)
    {
        if (string.IsNullOrWhiteSpace(entityType))
        {
            return;
        }

        if (!Enum.TryParse<EntityKind>(entityType, ignoreCase: true, out _))
        {
            throw new ScreeningValidationException(
                "entityType", $"'{entityType}' is not a recognized entity type (expected Person, Company, Vessel, Aircraft, or Unknown).");
        }
    }
}
