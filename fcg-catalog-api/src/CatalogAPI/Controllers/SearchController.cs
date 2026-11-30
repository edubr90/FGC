using Catalog.Application.DTOs;
using Catalog.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CatalogAPI.Controllers;

[ApiController]
public class SearchController : ControllerBase
{
    private readonly IGameSearchService _searchService;

    public SearchController(IGameSearchService searchService)
    {
        _searchService = searchService;
    }

    [HttpGet("/search")]
    [HttpGet("/api/search")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(GameSearchResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var results = await _searchService.SearchAsync(q ?? string.Empty, page, pageSize, cancellationToken);
        return Ok(results);
    }
}
