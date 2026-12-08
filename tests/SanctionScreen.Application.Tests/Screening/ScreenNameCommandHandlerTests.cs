using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Options;
using SanctionScreen.Application.Screening;
using SanctionScreen.Application.Tests.Fakes;

namespace SanctionScreen.Application.Tests.Screening;

/// <summary>
/// Exercises <see cref="ScreenNameCommandHandler"/> — and, through it, the
/// real <see cref="NameScreeningEngine"/> and the real Phase 2
/// <c>SanctionScreen.Matching</c> engine underneath — against fake
/// repositories (no database; that's what SanctionScreen.Infrastructure.Tests
/// and the manual end-to-end verification cover).
/// </summary>
public sealed class ScreenNameCommandHandlerTests
{
    // محمد الرشيدي is the synthetic list's SYN-001 (data/sample/synthetic-list.csv),
    // a real Arabic-script primary name with several documented Latin
    // transliterations ("Mohammed Al-Rashidi", "Muhammad Al-Rashidi", ...).
    // "Mohamad Alrashidi" is a further plausible variant not in that exact
    // list, used here to prove the handler's screening pipeline actually
    // performs real Arabic-aware fuzzy matching, not just an exact lookup.
    private const long Syn001Id = 1;
    private const string Syn001PrimaryName = "محمد الرشيدي";

    [Fact]
    public async Task ScreenName_FindsAndRanksARealArabicTransliterationMatch()
    {
        var candidate = new CandidateMatch(Syn001Id, "SYNTHETIC", "SYN-001", "Person", Syn001PrimaryName, "SYN-SANCTIONS-A", null, null, null);
        var auditRepository = new FakeScreeningAuditRepository();
        ScreenNameCommandHandler handler = CreateHandler(
            candidates: new[] { candidate },
            details: new Dictionary<long, CandidateDetail>(),
            auditRepository: auditRepository);

        var command = new ScreenNameCommand("Mohamad Alrashidi", Threshold: 0.5, EntityType: null, DateOfBirth: null, Nationality: null, MaxResults: null);
        ScreeningResult result = await handler.HandleAsync(command, CancellationToken.None);

        ScreeningMatch match = Assert.Single(result.Matches);
        Assert.Equal(Syn001Id, match.EntityId);
        Assert.True(match.IsMatch);
        Assert.True(match.Score >= 0.5, $"Expected a score at or above 0.5, got {match.Score}");
        Assert.NotEmpty(match.Explanation);

        // One ScreeningAudit row per screening call, as required by the brief.
        var audit = Assert.Single(auditRepository.WrittenAudits);
        Assert.Equal(0.5, audit.ThresholdUsed);
        Assert.Equal(1, audit.ResultCount);
        Assert.Equal(match.Score, audit.TopScore);
    }

    [Fact]
    public async Task ScreenName_PrefersTheBestScoringAliasOverThePrimaryName()
    {
        // The candidate's primary name is something unrelated to the input;
        // only one of its aliases should actually score well. If the engine
        // only ever scored the primary name, this candidate would never
        // appear in the results.
        var candidate = new CandidateMatch(2, "SYNTHETIC", "SYN-999", "Person", "Zzz Completely Unrelated Name", null, null, null, null);
        var details = new Dictionary<long, CandidateDetail>
        {
            [2] = new CandidateDetail(new[] { "Khaled Ibrahim Nasser" }, Array.Empty<CandidateAttribute>()),
        };

        ScreenNameCommandHandler handler = CreateHandler(new[] { candidate }, details, new FakeScreeningAuditRepository());

        var command = new ScreenNameCommand("Khalid Ibrahim Nasser", Threshold: 0.5, null, null, null, null);
        ScreeningResult result = await handler.HandleAsync(command, CancellationToken.None);

        ScreeningMatch match = Assert.Single(result.Matches);
        Assert.Equal("Khaled Ibrahim Nasser", match.MatchedName);
    }

    [Fact]
    public async Task ScreenName_SecondarySignalBoostsScoreWhenDateOfBirthMatches()
    {
        var dob = new DateOnly(1978, 4, 2);
        var candidate = new CandidateMatch(Syn001Id, "SYNTHETIC", "SYN-001", "Person", Syn001PrimaryName, null, null, null, null);
        var details = new Dictionary<long, CandidateDetail>
        {
            [Syn001Id] = new CandidateDetail(Array.Empty<string>(), new[] { new CandidateAttribute(dob, "Fictiland") }),
        };

        ScreenNameCommandHandler withoutSignal = CreateHandler(new[] { candidate }, details, new FakeScreeningAuditRepository());
        ScreenNameCommandHandler withSignal = CreateHandler(new[] { candidate }, details, new FakeScreeningAuditRepository());

        var baseCommand = new ScreenNameCommand("Mohamad Alrashidi", 0.5, null, null, null, null);
        ScreeningResult without = await withoutSignal.HandleAsync(baseCommand, CancellationToken.None);

        var withDobCommand = baseCommand with { DateOfBirth = dob };
        ScreeningResult with = await withSignal.HandleAsync(withDobCommand, CancellationToken.None);

        Assert.True(with.Matches[0].Score > without.Matches[0].Score);
    }

    [Fact]
    public async Task ScreenName_FiltersCandidatesByEntityType()
    {
        var person = new CandidateMatch(1, "SYNTHETIC", "SYN-001", "Person", Syn001PrimaryName, null, null, null, null);
        var vessel = new CandidateMatch(2, "SYNTHETIC", "SYN-100", "Vessel", Syn001PrimaryName, null, null, null, null);

        ScreenNameCommandHandler handler = CreateHandler(new[] { person, vessel }, new Dictionary<long, CandidateDetail>(), new FakeScreeningAuditRepository());

        var command = new ScreenNameCommand("Mohamad Alrashidi", 0.5, "Vessel", null, null, null);
        ScreeningResult result = await handler.HandleAsync(command, CancellationToken.None);

        ScreeningMatch match = Assert.Single(result.Matches);
        Assert.Equal("Vessel", match.EntityType);
    }

    [Fact]
    public async Task ScreenName_CapsResultsAtMaxResults()
    {
        var candidates = Enumerable.Range(1, 5)
            .Select(i => new CandidateMatch(i, "SYNTHETIC", $"SYN-{i:000}", "Person", Syn001PrimaryName, null, null, null, null))
            .ToList();

        ScreenNameCommandHandler handler = CreateHandler(candidates, new Dictionary<long, CandidateDetail>(), new FakeScreeningAuditRepository());

        var command = new ScreenNameCommand("Mohamad Alrashidi", 0.5, null, null, null, MaxResults: 2);
        ScreeningResult result = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(2, result.Matches.Count);
    }

    [Fact]
    public async Task ScreenName_NoCandidatesStillWritesAnAuditRowWithZeroResults()
    {
        var auditRepository = new FakeScreeningAuditRepository();
        ScreenNameCommandHandler handler = CreateHandler(Array.Empty<CandidateMatch>(), new Dictionary<long, CandidateDetail>(), auditRepository);

        var command = new ScreenNameCommand("Someone Entirely Unlisted", null, null, null, null, null);
        ScreeningResult result = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Empty(result.Matches);
        var audit = Assert.Single(auditRepository.WrittenAudits);
        Assert.Equal(0, audit.ResultCount);
        Assert.Null(audit.TopScore);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task ScreenName_RejectsAnEmptyName(string? name)
    {
        ScreenNameCommandHandler handler = CreateHandler(Array.Empty<CandidateMatch>(), new Dictionary<long, CandidateDetail>(), new FakeScreeningAuditRepository());

        var command = new ScreenNameCommand(name!, null, null, null, null, null);

        var exception = await Assert.ThrowsAsync<ScreeningValidationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Contains("name", exception.Errors.Keys);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public async Task ScreenName_RejectsAThresholdOutsideZeroToOne(double threshold)
    {
        ScreenNameCommandHandler handler = CreateHandler(Array.Empty<CandidateMatch>(), new Dictionary<long, CandidateDetail>(), new FakeScreeningAuditRepository());

        var command = new ScreenNameCommand("Some Name", threshold, null, null, null, null);

        var exception = await Assert.ThrowsAsync<ScreeningValidationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Contains("threshold", exception.Errors.Keys);
    }

    [Fact]
    public async Task ScreenName_RejectsAnUnrecognizedEntityType()
    {
        ScreenNameCommandHandler handler = CreateHandler(Array.Empty<CandidateMatch>(), new Dictionary<long, CandidateDetail>(), new FakeScreeningAuditRepository());

        var command = new ScreenNameCommand("Some Name", null, "NotARealType", null, null, null);

        var exception = await Assert.ThrowsAsync<ScreeningValidationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Contains("entityType", exception.Errors.Keys);
    }

    [Fact]
    public async Task ScreenName_RejectsANonPositiveMaxResults()
    {
        ScreenNameCommandHandler handler = CreateHandler(Array.Empty<CandidateMatch>(), new Dictionary<long, CandidateDetail>(), new FakeScreeningAuditRepository());

        var command = new ScreenNameCommand("Some Name", null, null, null, null, MaxResults: 0);

        var exception = await Assert.ThrowsAsync<ScreeningValidationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Contains("maxResults", exception.Errors.Keys);
    }

    private static ScreenNameCommandHandler CreateHandler(
        IReadOnlyList<CandidateMatch> candidates,
        IReadOnlyDictionary<long, CandidateDetail> details,
        FakeScreeningAuditRepository auditRepository)
    {
        var engine = new NameScreeningEngine(
            new FakeCandidateLookupRepository(candidates),
            new FakeCandidateDetailRepository(details),
            auditRepository,
            new ScreeningApiOptions());

        return new ScreenNameCommandHandler(engine);
    }
}
