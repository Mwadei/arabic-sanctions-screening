using Microsoft.AspNetCore.Mvc;
using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Entities;

namespace SanctionScreen.Api.Controllers;

[ApiController]
[Route("api/v1/entities")]
public sealed class EntitiesController : ControllerBase
{
    private readonly IDispatcher _dispatcher;

    public EntitiesController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>Returns one sanctions-list entity's core detail plus every alias and attribute on record for it.</summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(EntityDetail), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EntityDetail>> GetById(long id, CancellationToken cancellationToken)
    {
        EntityDetail? result = await _dispatcher.SendAsync(new GetEntityByIdQuery(id), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
}
