using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Options;
using SanctionScreen.Application.Screening;
using SanctionScreen.Application.Tests.Fakes;

namespace SanctionScreen.Application.Tests.Screening;

public sealed class ScreenBatchCommandHandlerTests
{
    [Fact]
    public async Task ScreenBatch_ScreensEveryNameAndWritesOneAuditRowEach()
    {
        var candidate = new CandidateMatch(1, "SYNTHETIC", "SYN-001", "Person", "محمد الرشيدي", null, null, null, null);
        var auditRepository = new FakeScreeningAuditRepository();
        ScreenBatchCommandHandler handler = CreateHandler(new[] { candidate }, auditRepository, maxBatchSize: 100);

        var command = new ScreenBatchCommand(new[] { "Mohamad Alrashidi", "Someone Entirely Unrelated" }, Threshold: 0.5, null, null);
        IReadOnlyList<ScreeningResult> results = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(2, results.Count);
        Assert.Equal("Mohamad Alrashidi", results[0].QueryName);
        Assert.Equal("Someone Entirely Unrelated", results[1].QueryName);
        Assert.Equal(2, auditRepository.WrittenAudits.Count);
    }

    [Fact]
    public async Task ScreenBatch_RejectsAnEmptyNameList()
    {
        ScreenBatchCommandHandler handler = CreateHandler(Array.Empty<CandidateMatch>(), new FakeScreeningAuditRepository(), maxBatchSize: 100);

        var command = new ScreenBatchCommand(Array.Empty<string>(), null, null, null);

        var exception = await Assert.ThrowsAsync<ScreeningValidationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Contains("names", exception.Errors.Keys);
    }

    [Fact]
    public async Task ScreenBatch_RejectsABatchLargerThanTheConfiguredMaximum()
    {
        ScreenBatchCommandHandler handler = CreateHandler(Array.Empty<CandidateMatch>(), new FakeScreeningAuditRepository(), maxBatchSize: 2);

        var command = new ScreenBatchCommand(new[] { "One", "Two", "Three" }, null, null, null);

        var exception = await Assert.ThrowsAsync<ScreeningValidationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Contains("names", exception.Errors.Keys);
    }

    private static ScreenBatchCommandHandler CreateHandler(
        IReadOnlyList<CandidateMatch> candidates, FakeScreeningAuditRepository auditRepository, int maxBatchSize)
    {
        var options = new ScreeningApiOptions { MaxBatchSize = maxBatchSize };
        var engine = new NameScreeningEngine(
            new FakeCandidateLookupRepository(candidates),
            new FakeCandidateDetailRepository(new Dictionary<long, CandidateDetail>()),
            auditRepository,
            options);

        return new ScreenBatchCommandHandler(engine, options);
    }
}
