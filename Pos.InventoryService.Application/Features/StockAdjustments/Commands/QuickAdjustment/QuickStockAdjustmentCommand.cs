using MediatR;
using Pos.InventoryService.Application.Exceptions;
using Pos.InventoryService.Application.Interfaces;
using Pos.InventoryService.Application.Interfaces.Repositories;
using Pos.InventoryService.Application.Interfaces.Services;
using Pos.InventoryService.Application.Wrappers;
using Pos.InventoryService.Domain.Constants;
using Pos.InventoryService.Domain.Models;

namespace Pos.InventoryService.Application.Features.StockAdjustments.Commands.QuickAdjustment
{
    /// <summary>
    /// Changes one item's stock in a single step, for people who may approve adjustments.
    /// </summary>
    public class QuickStockAdjustmentCommand : IRequest<Result<Guid>>
    {
        /// <summary>One id per attempt: sending the same one again never changes the stock twice.</summary>
        public Guid RequestId { get; set; }
        public Guid BranchId { get; set; }
        public Guid ProductId { get; set; }
        public Guid? ProductVariantId { get; set; }

        /// <summary>One of <see cref="QuickAdjustmentKind"/>.</summary>
        public string Kind { get; set; } = string.Empty;
        public decimal Quantity { get; set; }

        /// <summary>One of <see cref="QuickAdjustmentReason"/>.</summary>
        public string Reason { get; set; } = string.Empty;
        public string? Note { get; set; }

        /// <summary>The balance version the user saw. Only needed for SetCount.</summary>
        public byte[]? RowVersion { get; set; }
    }

    public class QuickStockAdjustmentCommandHandler : IRequestHandler<QuickStockAdjustmentCommand, Result<Guid>>
    {
        private const decimal MaxQuantity = 999999999999999.999m;

        private readonly IStockAdjustmentRepository _adjustments;
        private readonly IStockBalanceRepositoryAsync _balances;
        private readonly IStockMovementRepository _movements;
        private readonly IInventoryItemValidationService _itemValidation;
        private readonly ICurrentUserService _currentUser;
        private readonly IUnitOfWork _unitOfWork;

        public QuickStockAdjustmentCommandHandler(
            IStockAdjustmentRepository adjustments,
            IStockBalanceRepositoryAsync balances,
            IStockMovementRepository movements,
            IInventoryItemValidationService itemValidation,
            ICurrentUserService currentUser,
            IUnitOfWork unitOfWork)
        {
            _adjustments = adjustments;
            _balances = balances;
            _movements = movements;
            _itemValidation = itemValidation;
            _currentUser = currentUser;
            _unitOfWork = unitOfWork;
        }

        public async Task<Result<Guid>> Handle(QuickStockAdjustmentCommand request, CancellationToken cancellationToken)
        {
            var tenantId = _currentUser.TenantId;

            if (!tenantId.HasValue || tenantId.Value == Guid.Empty)
                throw new UnauthorizedAccessException("A valid tenant is required.");

            if (!Guid.TryParse(_currentUser.UserId, out var userId) || userId == Guid.Empty)
                throw new UnauthorizedAccessException("A valid user is required.");

            // 1. The same request again: report the first result, change nothing.
            var applied = await FindAppliedAsync(tenantId.Value, request, cancellationToken);

            if (applied != null)
                return applied;

            await _itemValidation.ValidateStockItemAsync(
                tenantId.Value,
                request.BranchId,
                request.ProductId,
                request.ProductVariantId,
                request.Quantity,
                cancellationToken);

            var balance = await _balances.GetProductStockBalanceAsync(
                tenantId.Value,
                request.BranchId,
                request.ProductId,
                request.ProductVariantId,
                cancellationToken);

            if (balance == null)
                return Result<Guid>.Failure("This item has no stock record yet. Add its opening stock first.");

            // 2. A count is only true for the stock the user saw. Add and Remove are always true.
            if (request.Kind == QuickAdjustmentKind.SetCount &&
                !balance.RowVersion.SequenceEqual(request.RowVersion ?? []))
            {
                return Result<Guid>.Failure("Stock has changed since you counted. Reload it and count again.");
            }

            var before = balance.QuantityOnHand;
            var after = request.Kind switch
            {
                QuickAdjustmentKind.Add => before + request.Quantity,
                QuickAdjustmentKind.Remove => before - request.Quantity,
                _ => request.Quantity
            };

            // 3. Reserved stock belongs to sales in progress. This also keeps stock from going below zero.
            if (after < balance.QuantityReserved)
                return Result<Guid>.Failure("Stock cannot go below the reserved quantity.");

            if (after > MaxQuantity)
                return Result<Guid>.Failure("The new quantity exceeds the supported range.");

            // 4. The adjustment is born posted, together with its movement and the new balance.
            var now = DateTime.UtcNow;
            var adjustmentId = Guid.NewGuid();

            var adjustment = new StockAdjustment
            {
                Id = adjustmentId,
                TenantId = tenantId.Value,
                BranchId = request.BranchId,
                AdjustmentNumber = $"ADJ-{adjustmentId:N}",
                Status = StockAdjustmentStatus.Posted,
                Reason = request.Reason,
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                CreatedByUserId = userId,
                ApprovedByUserId = userId,
                CreatedAt = now,
                PostedAt = now
            };

            adjustment.Items.Add(new StockAdjustmentItem
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId.Value,
                AdjustmentId = adjustmentId,
                ProductId = request.ProductId,
                ProductVariantId = request.ProductVariantId,
                OldQuantity = before,
                NewQuantity = after,
                QuantityDelta = after - before,
                BalanceRowVersionAtCount = balance.RowVersion.ToArray()
            });

            await _adjustments.AddAsync(adjustment, cancellationToken);

            // A count that matches is kept as an adjustment, but nothing moved.
            if (after != before)
            {
                await _movements.AddAsync(new StockMovement
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId.Value,
                    BranchId = request.BranchId,
                    ProductId = request.ProductId,
                    ProductVariantId = request.ProductVariantId,
                    MovementType = StockMovementType.Adjustment,
                    BeforeQty = before,
                    AfterQty = after,
                    QuantityDelta = after - before,
                    ReferenceType = StockReferenceType.StockAdjustment,
                    ReferenceId = adjustmentId,
                    IdempotencyKey = request.RequestId,
                    LowStockThreshold = balance.LowStockThreshold,
                    CreatedByUserId = userId,
                    CreatedAt = now
                }, cancellationToken);

                balance.QuantityOnHand = after;
                balance.UpdatedAt = now;
            }

            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is ConcurrencyConflictException or DuplicateStockWriteException)
            {
                // Either this same request won in parallel, or something else changed the stock.
                return await FindAppliedAsync(tenantId.Value, request, cancellationToken)
                    ?? Result<Guid>.Failure("Stock has changed while saving. Try again.");
            }

            return Result<Guid>.Success(adjustmentId);
        }

        private async Task<Result<Guid>?> FindAppliedAsync(
            Guid tenantId, QuickStockAdjustmentCommand request, CancellationToken cancellationToken)
        {
            var movement = await _movements.GetAdjustmentMovementByRequestIdAsync(
                tenantId, request.RequestId, cancellationToken);

            if (movement == null)
                return null;

            var sameItem =
                movement.BranchId == request.BranchId &&
                movement.ProductId == request.ProductId &&
                movement.ProductVariantId == request.ProductVariantId;

            return sameItem
                ? Result<Guid>.Success(movement.ReferenceId)
                : Result<Guid>.Failure("RequestId was already used with different inputs.");
        }
    }
}
