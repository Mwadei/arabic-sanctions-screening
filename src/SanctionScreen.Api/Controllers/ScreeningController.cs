using Microsoft.AspNetCore.Mvc;
using SanctionScreen.Api.Contracts;
using SanctionScreen.Application;
using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Screening;

namespace SanctionScreen.Api.Controllers;

[ApiController]
[Route("api/v1/screening")]
public sealed class ScreeningController : ControllerBase
{
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<ScreeningController> _logger;

    public ScreeningController(IDispatcher dispatcher, ILogger<ScreeningController> logger)
    {
        _dispatcher = dispatcher;
        _logger = logger;
    }

    /// <summary>Screens one name against the sanctions list and returns every ranked match above threshold, with its Phase 2 explanation.</summary>
    [HttpPost("name")]
    [ProducesResponseType(typeof(ScreeningResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ScreeningResult>> ScreenName([FromBody] ScreenNameRequest request, CancellationToken cancellationToken)
    {
        // Privacy rule (docs/DECISIONS.md): the full name is never written to
        // the Information-level log stream — only a hash and its length. It
        // is still logged in full at Debug for local troubleshooting, and
        // stored in full in the ScreeningAudit database row, which serves a
        // different purpose (compliance replay, not an operational log).
        _logger.LogDebug("Screening request received for full name: {Name}", request.Name);

        var command = new ScreenNameCommand(
            request.Name, request.Threshold, request.EntityType, request.DateOfBirth, request.Nationality, request.MaxResults);

        ScreeningResult result = await _dispatcher.SendAsync(command, cancellationToken);

        _logger.LogInformation(
            "Screening completed: name hash {NameHash} ({NameLength} chars), {ResultCount} result(s) above threshold {Threshold} in {DurationMs} ms",
            NameHasher.HashForLogging(request.Name), request.Name.Length, result.Matches.Count, result.ThresholdUsed, result.DurationMs);

        return Ok(result);
    }

    /// <summary>Screens a list of names, one at a time, capped at the server's configured maximum batch size.</summary>
    [HttpPost("batch")]
    [ProducesResponseType(typeof(IReadOnlyList<ScreeningResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ScreeningResult>>> ScreenBatch([FromBody] ScreenBatchRequest request, CancellationToken cancellationToken)
    {
        var command = new ScreenBatchCommand(request.Names, request.Threshold, request.EntityType, request.MaxResults);
        IReadOnlyList<ScreeningResult> results = await _dispatcher.SendAsync(command, cancellationToken);

        _logger.LogInformation("Batch screening completed: {NameCount} name(s) screened", results.Count);

        return Ok(results);
    }
}
