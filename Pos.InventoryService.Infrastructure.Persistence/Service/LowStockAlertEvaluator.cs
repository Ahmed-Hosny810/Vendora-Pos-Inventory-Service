using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pos.InventoryService.Application.Events;
using Pos.InventoryService.Domain.Constants;
using Pos.InventoryService.Domain.Models;
using Pos.InventoryService.Infrastructure.Persistence.Contexts;
using Pos.InventoryService.Infrastructure.Persistence.ReadModels;

namespace Pos.InventoryService.Infrastructure.Persistence.Service;

/// <summary>Stages alert transitions and outbox events before the unit of work commits.</summary>
public class LowStockAlertEvaluator
{
    private readonly ApplicationDbContext _context;

    public LowStockAlertEvaluator(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task EvaluateChangedBalancesAsync(CancellationToken cancellationToken)
    {
        _context.ChangeTracker.DetectChanges();

        var balances = _context.ChangeTracker.Entries<StockBalance>()
            .Where(entry => entry.State == EntityState.Added ||
                (entry.State == EntityState.Modified &&
                 (entry.Property(x => x.QuantityOnHand).IsModified ||
                  entry.Property(x => x.LowStockThreshold).IsModified)))
            .Select(entry => entry.Entity)
            .ToList();

        if (balances.Count == 0)
            return;

        var tenantIds = balances
            .Select(x => x.TenantId)
            .Distinct()
            .ToList();

        var branchIds = balances
            .Select(x => x.BranchId)
            .Distinct()
            .ToList();

        var productIds = balances
            .Select(x => x.ProductId)
            .Distinct()
            .ToList();

        var variantIds = balances
            .Where(x => x.ProductVariantId.HasValue)
            .Select(x => x.ProductVariantId!.Value)
            .Distinct()
            .ToList();

        var includesWithoutVariant = balances
            .Any(x => !x.ProductVariantId.HasValue);


        var existingAlerts = await _context.LowStockAlerts
            .Where(x =>
                x.Status == LowStockAlertStatus.Active &&
                tenantIds.Contains(x.TenantId) &&
                branchIds.Contains(x.BranchId) &&
                productIds.Contains(x.ProductId) &&
                (
                    (x.ProductVariantId.HasValue &&
                     variantIds.Contains(x.ProductVariantId.Value))
                    ||
                    (!x.ProductVariantId.HasValue && includesWithoutVariant)
                ))
            .ToListAsync(cancellationToken);

        var alertLookup = existingAlerts.ToDictionary(x => (x.TenantId, x.BranchId, x.ProductId, x.ProductVariantId));

        var now = DateTime.UtcNow;
        var newAlerts = new List<LowStockAlert>();

        foreach (var balance in balances)
        {
            var key = (
                balance.TenantId,
                balance.BranchId,
                balance.ProductId,
                balance.ProductVariantId);

            alertLookup.TryGetValue(key, out var alert);

            if (balance.QuantityOnHand > balance.LowStockThreshold)
            {
                if (alert != null)
                {
                    alert.Status = LowStockAlertStatus.Resolved;
                    alert.QuantityOnHand = balance.QuantityOnHand;
                    alert.Threshold = balance.LowStockThreshold;
                    alert.ResolvedAt = now;
                    alert.UpdatedAt = now;
                }
                continue;
            }

            if (alert != null)
            {
                // Still low: refresh the alert without producing another notification.
                alert.QuantityOnHand = balance.QuantityOnHand;
                alert.Threshold = balance.LowStockThreshold;
                alert.UpdatedAt = now;
                continue;
            }

            // A new low-stock gets a new alert and a new event ID.
            alert = new LowStockAlert
            {
                Id = Guid.NewGuid(),
                TenantId = balance.TenantId,
                BranchId = balance.BranchId,
                ProductId = balance.ProductId,
                ProductVariantId = balance.ProductVariantId,
                QuantityOnHand = balance.QuantityOnHand,
                Threshold = balance.LowStockThreshold,
                Status = LowStockAlertStatus.Active,
                DetectedAt = now
            };

            _context.LowStockAlerts.Add(alert);
            alertLookup.Add(key, alert);
            newAlerts.Add(alert);
        }

        if (newAlerts.Count > 0)
            await StageDetectedEventsAsync(newAlerts, cancellationToken);
    }

    private async Task StageDetectedEventsAsync(List<LowStockAlert> alerts, CancellationToken cancellationToken)
    {
        // Load names in batches only when a balance crosses into low stock.
        var tenants = alerts.Select(a => a.TenantId).Distinct().ToArray();
        var branches = alerts.Select(a => a.BranchId).Distinct().ToArray();
        var products = alerts.Select(a => a.ProductId).Distinct().ToArray();
        var variants = alerts.Where(a => a.ProductVariantId.HasValue)
            .Select(a => a.ProductVariantId!.Value).Distinct().ToArray();

        var branchNames = await _context.Set<InventoryBranchReadModel>()
            .Where(b => tenants.Contains(b.TenantId) && branches.Contains(b.Id))
            .Select(b => new { b.TenantId, b.Id, b.NameEn })
            .ToDictionaryAsync(b => (b.TenantId, b.Id), b => b.NameEn, cancellationToken);
        var productNames = await _context.Set<InventoryProductReadModel>()
            .Where(p => tenants.Contains(p.TenantId) && products.Contains(p.Id))
            .Select(p => new { p.TenantId, p.Id, p.NameEn })
            .ToDictionaryAsync(p => (p.TenantId, p.Id), p => p.NameEn, cancellationToken);
        Dictionary<(Guid, Guid, Guid), string> variantNames = variants.Length == 0 ? [] :
            await _context.Set<InventoryVariantReadModel>()
                .Where(v => tenants.Contains(v.TenantId) && products.Contains(v.ProductId) && variants.Contains(v.Id))
                .Select(v => new { v.TenantId, v.ProductId, v.Id, v.Name })
                .ToDictionaryAsync(v => (v.TenantId, v.ProductId, v.Id), v => v.Name, cancellationToken);

        foreach (var alert in alerts)
        {
            var eventId = Guid.NewGuid();
            var lowStockEvent = new LowStockDetected(
                eventId, alert.TenantId, alert.Id, alert.BranchId,
                alert.ProductId, alert.ProductVariantId, alert.QuantityOnHand, alert.Threshold, alert.DetectedAt,
                productNames.GetValueOrDefault((alert.TenantId, alert.ProductId)),
                alert.ProductVariantId is Guid variantId
                    ? variantNames.GetValueOrDefault((alert.TenantId, alert.ProductId, variantId)) : null,
                branchNames.GetValueOrDefault((alert.TenantId, alert.BranchId)));

            _context.OutboxMessages.Add(new OutboxMessage
            {
                Id = eventId,
                TenantId = alert.TenantId,
                EventType = nameof(LowStockDetected),
                Payload = JsonSerializer.Serialize(lowStockEvent),
                OccurredAt = alert.DetectedAt
            });
        }
    }
}

