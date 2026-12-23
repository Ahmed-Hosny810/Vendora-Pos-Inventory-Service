using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Pos.InventoryService.Application.Exceptions;
using Pos.InventoryService.Application.Features.StockAdjustments.Commands.QuickAdjustment;
using Pos.InventoryService.Application.Features.StockMovements.Queries.GetMovementsHistoryQuery;
using Pos.InventoryService.Domain.Constants;

namespace Pos.InventoryService.IntegrationTests.Tests;

public class QuickAdjustmentTests : InventoryTest
{
    private QuickStockAdjustmentCommand Command(string kind, decimal quantity, string reason = QuickAdjustmentReason.Other) => new()
    {
        RequestId = Guid.NewGuid(),
        BranchId = Fixture.BranchId,
        ProductId = Fixture.ProductId,
        Kind = kind,
        Quantity = quantity,
        Reason = reason,
        Note = " Checked "
    };

    private Task<int> MovementCountAsync() => Fixture.ReadAsync(db => db.StockMovements.CountAsync());

    private async Task SellAsync(decimal quantity) => await Fixture.WriteAsync(async db =>
        (await db.StockBalances.SingleAsync()).QuantityOnHand -= quantity);

    [Theory]
    [InlineData(QuickAdjustmentKind.Add, 5, 15)]
    [InlineData(QuickAdjustmentKind.Remove, 4, 6)]
    [InlineData(QuickAdjustmentKind.SetCount, 7, 7)]
    public async Task Adjustment_ChangesStock_AndIsSavedAsPostedWithItsMovement(string kind, int quantity, int expected)
    {
        var balance = await Fixture.SeedBalanceAsync(10);
        var command = Command(kind, quantity);
        command.RowVersion = balance.RowVersion;

        var result = await Fixture.SendAsync(command);

        result.IsSuccess.Should().BeTrue();
        (await Fixture.BalanceAsync()).QuantityOnHand.Should().Be(expected);

        var adjustment = await Fixture.ReadAsync(db => db.StockAdjustments.Include(x => x.Items).SingleAsync());
        adjustment.Id.Should().Be(result.Value);
        adjustment.Status.Should().Be(StockAdjustmentStatus.Posted);
        adjustment.Note.Should().Be("Checked");
        adjustment.ApprovedByUserId.Should().Be(adjustment.CreatedByUserId);
        adjustment.Items.Single().QuantityDelta.Should().Be(expected - 10);

        var movement = await Fixture.ReadAsync(db => db.StockMovements.SingleAsync());
        (movement.BeforeQty, movement.AfterQty).Should().Be((10, expected));
        movement.ReferenceId.Should().Be(adjustment.Id);
    }

    [Fact]
    public async Task Add_AfterASale_AppliesToTheCurrentStock()
    {
        await Fixture.SeedBalanceAsync(12);
        await SellAsync(2);

        (await Fixture.SendAsync(Command(QuickAdjustmentKind.Add, 5))).IsSuccess.Should().BeTrue();

        (await Fixture.BalanceAsync()).QuantityOnHand.Should().Be(15);
    }

    [Fact]
    public async Task SetCount_AfterASale_IsRefused()
    {
        var seen = await Fixture.SeedBalanceAsync(12);
        await SellAsync(2);
        var command = Command(QuickAdjustmentKind.SetCount, 12);
        command.RowVersion = seen.RowVersion;

        var result = await Fixture.SendAsync(command);

        result.Errors.Single().Should().Contain("Stock has changed");
        (await Fixture.BalanceAsync()).QuantityOnHand.Should().Be(10);
        (await Fixture.ReadAsync(db => db.StockAdjustments.CountAsync())).Should().Be(0);
    }

    [Fact]
    public async Task SameRequestTwice_ChangesStockOnce()
    {
        await Fixture.SeedBalanceAsync(10);
        var command = Command(QuickAdjustmentKind.Add, 5);

        var first = await Fixture.SendAsync(command);
        var second = await Fixture.SendAsync(command);

        second.Value.Should().Be(first.Value);
        (await Fixture.BalanceAsync()).QuantityOnHand.Should().Be(15);
        (await MovementCountAsync()).Should().Be(1);

        command.BranchId = Fixture.OtherBranchId;
        (await Fixture.SendAsync(command)).IsFailure.Should().BeTrue();
    }

    [Theory]
    [InlineData(QuickAdjustmentKind.Remove, 7, false)]
    [InlineData(QuickAdjustmentKind.Remove, 6, true)]
    [InlineData(QuickAdjustmentKind.SetCount, 3, false)]
    public async Task Stock_CannotGoBelowReserved(string kind, int quantity, bool allowed)
    {
        var balance = await Fixture.SeedBalanceAsync(10, reserved: 4);
        var command = Command(kind, quantity);
        command.RowVersion = balance.RowVersion;

        var result = await Fixture.SendAsync(command);

        result.IsSuccess.Should().Be(allowed);
        if (!allowed)
        {
            result.Errors.Single().Should().Contain("reserved");
            (await Fixture.BalanceAsync()).QuantityOnHand.Should().Be(10);
        }
    }

    [Fact]
    public async Task CountThatMatches_IsRecordedWithoutAMovement()
    {
        var balance = await Fixture.SeedBalanceAsync(10);
        var command = Command(QuickAdjustmentKind.SetCount, 10, QuickAdjustmentReason.Count);
        command.RowVersion = balance.RowVersion;

        (await Fixture.SendAsync(command)).IsSuccess.Should().BeTrue();

        (await Fixture.ReadAsync(db => db.StockAdjustments.CountAsync())).Should().Be(1);
        (await MovementCountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ItemWithoutStockRecord_OrOfAnotherTenant_IsRefused()
    {
        (await Fixture.SendAsync(Command(QuickAdjustmentKind.Add, 1))).IsFailure.Should().BeTrue();

        await Fixture.SeedBalanceAsync(10);
        Fixture.CurrentUser.TenantId = Guid.NewGuid();
        var act = () => Fixture.SendAsync(Command(QuickAdjustmentKind.Add, 1));
        await act.Should().ThrowAsync<ApiException>();
    }

    [Fact]
    public async Task InvalidInput_IsRejected()
    {
        await Fixture.SeedBalanceAsync(10);
        var badKind = Command("Steal", 1);
        var badReason = Command(QuickAdjustmentKind.Add, 1, "Because");
        var zero = Command(QuickAdjustmentKind.Add, 0);
        var noVersion = Command(QuickAdjustmentKind.SetCount, 5);
        var noNote = Command(QuickAdjustmentKind.Add, 1);
        noNote.Note = " ";

        foreach (var command in new[] { badKind, badReason, zero, noVersion, noNote })
        {
            var act = () => Fixture.SendAsync(command);
            await act.Should().ThrowAsync<ValidationException>();
        }

        (await Fixture.BalanceAsync()).QuantityOnHand.Should().Be(10);
    }

    [Fact]
    public async Task History_ShowsReasonAndNote_ForAdjustmentsOnly()
    {
        await Fixture.SeedBalanceAsync(10);
        await Fixture.SendAsync(Command(QuickAdjustmentKind.Remove, 1, QuickAdjustmentReason.Damaged));
        await Fixture.WriteAsync(db =>
        {
            db.Add(new Domain.Models.StockMovement
            {
                Id = Guid.NewGuid(), TenantId = Fixture.TenantId, BranchId = Fixture.BranchId,
                ProductId = Fixture.ProductId, MovementType = StockMovementType.Sale,
                ReferenceType = StockReferenceType.Sale, ReferenceId = Guid.NewGuid(),
                CreatedAt = DateTime.UtcNow.AddMinutes(1)
            });
            return Task.CompletedTask;
        });

        var history = await Fixture.SendAsync(new GetStockMovementsHistory
        {
            Parameter = new() { OrderDescending = true, Filter = new() { BranchId = Fixture.BranchId } }
        });

        history.Data.Select(x => (x.MovementType, x.Reason, x.Note)).Should().Equal(
            (StockMovementType.Sale, null, null),
            (StockMovementType.Adjustment, QuickAdjustmentReason.Damaged, "Checked"));
        history.Data.Should().OnlyContain(x => x.Id != Guid.Empty);
    }
}
