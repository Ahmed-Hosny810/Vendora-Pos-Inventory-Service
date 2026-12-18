using Microsoft.EntityFrameworkCore;
using Pos.InventoryService.Application.Interfaces.Repositories;
using Pos.InventoryService.Domain.Models;
using Pos.InventoryService.Infrastructure.Persistence.Contexts;

namespace Pos.InventoryService.Infrastructure.Persistence.Repositories;

public class OutboxRepositoryAsync : GenericRepositoryAsync<OutboxMessage, Guid>, IOutboxRepositoryAsync
{
    private readonly ApplicationDbContext _context;

    public OutboxRepositoryAsync(ApplicationDbContext context) : base(context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<Guid>> GetPendingIdsAsync(
        DateTime nowUtc, int batchSize, int maxAttempts, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAttempts);

        return await _context.OutboxMessages.AsNoTracking()
            .Where(m => m.PublishedAt == null && m.AttemptCount < maxAttempts &&
                (m.NextAttemptAt == null || m.NextAttemptAt <= nowUtc))
            .OrderBy(m => m.OccurredAt)
            .ThenBy(m => m.Id)
            .Take(batchSize)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _context.OutboxMessages.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task SaveAttemptAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        // The background worker has no HTTP user. Update only delivery metadata for
        // the exact pending version that was read before contacting RabbitMQ.
        var pending = _context.OutboxMessages.Where(m =>
            m.Id == message.Id && m.TenantId == message.TenantId &&
            m.PublishedAt == null && m.RowVersion.SequenceEqual(message.RowVersion));

        if (_context.Database.IsRelational())
        {
            var updated = await pending.ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.AttemptCount, message.AttemptCount)
                .SetProperty(m => m.NextAttemptAt, message.NextAttemptAt)
                .SetProperty(m => m.LastError, message.LastError)
                .SetProperty(m => m.PublishedAt, message.PublishedAt), cancellationToken);
            if (updated == 0)
                throw new DbUpdateConcurrencyException("The outbox message changed during publication.");
            return;
        }

        // The in-memory provider does not implement ExecuteUpdate.
        var row = await pending.SingleOrDefaultAsync(cancellationToken)
            ?? throw new DbUpdateConcurrencyException("The outbox message changed during publication.");
        row.AttemptCount = message.AttemptCount;
        row.NextAttemptAt = message.NextAttemptAt;
        row.LastError = message.LastError;
        row.PublishedAt = message.PublishedAt;
        await _context.SaveChangesAsync(cancellationToken);
    }
}
