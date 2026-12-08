using Microsoft.AspNetCore.Mvc;
using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Lists;

namespace SanctionScreen.Api.Controllers;

[ApiController]
[Route("api/v1/lists")]
public sealed class ListsController : ControllerBase
{
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<ListsController> _logger;

    public ListsController(IDispatcher dispatcher, ILogger<ListsController> logger)
    {
        _dispatcher = dispatcher;
        _logger = logger;
    }

    /// <summary>Last import run per source list: when it ran, whether it succeeded, and how many records it loaded.</summary>
    [HttpGet("status")]
    [ProducesResponseType(typeof(IReadOnlyList<ListStatusEntry>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ListStatusEntry>>> GetStatus(CancellationToken cancellationToken)
    {
        IReadOnlyList<ListStatusEntry> result = await _dispatcher.SendAsync(new GetListStatusQuery(), cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Admin-only: re-runs the list importer. <paramref name="source"/> is
    /// "synthetic" (default — no internet required) or "ofac" (downloads the
    /// real, much larger OFAC SDN list). Requires both a valid X-Api-Key and
    /// a valid X-Admin-Api-Key header — enforced by <c>ApiKeyAuthMiddleware</c>,
    /// not this controller, which stays thin.
    /// </summary>
    [HttpPost("refresh")]
    [ProducesResponseType(typeof(ImportSummary), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ImportSummary>> Refresh([FromQuery] string? source, CancellationToken cancellationToken)
    {
        _logger.LogInformation("List refresh requested for source {Source}", source ?? "synthetic");

        ImportSummary result = await _dispatcher.SendAsync(new RefreshListsCommand(source), cancellationToken);

        _logger.LogInformation(
            "List refresh completed: {SourceList}, {EntityCount} entities, {AliasCount} aliases, {TokenCount} tokens",
            result.SourceList, result.EntityCount, result.AliasCount, result.TokenCount);

        return Ok(result);
    }
}
