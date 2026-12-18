using Pos.InventoryService.Domain.Models;

namespace Pos.InventoryService.Application.Interfaces.Repositories;

public interface IOutboxRepositoryAsync : IGenericRepositoryAsync<OutboxMessage, Guid>
{
    Task<IReadOnlyList<Guid>> GetPendingIdsAsync(
        DateTime nowUtc, int batchSize, int maxAttempts, CancellationToken cancellationToken);

    Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task SaveAttemptAsync(OutboxMessage message, CancellationToken cancellationToken);
}
