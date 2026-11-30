using Catalog.Domain.Enums;

namespace Catalog.Application.DTOs;

public record GameSearchHit(
    Guid Id,
    string Title,
    string Description,
    decimal Price,
    GameGenre Genre,
    string Developer,
    DateTime ReleaseDate,
    bool IsActive,
    double Score);

public record GameSearchResponse(
    string Query,
    long TotalHits,
    long ElapsedMs,
    IEnumerable<GameSearchHit> Items);
