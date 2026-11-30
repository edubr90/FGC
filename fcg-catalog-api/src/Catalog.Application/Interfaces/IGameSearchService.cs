using Catalog.Application.DTOs;
using Catalog.Domain.Entities;

namespace Catalog.Application.Interfaces;

public interface IGameSearchService
{
    Task IndexGameAsync(Game game, CancellationToken cancellationToken = default);
    Task DeleteGameAsync(Guid gameId, CancellationToken cancellationToken = default);
    Task<GameSearchResponse> SearchAsync(string query, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
}
