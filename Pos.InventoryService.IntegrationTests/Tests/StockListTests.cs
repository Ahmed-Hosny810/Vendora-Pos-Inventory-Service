using FluentAssertions;
using Pos.InventoryService.Application.Features.StockBalances.DTOs;
using Pos.InventoryService.Application.Features.StockBalances.Queries.GetBalancesQuery;
using Pos.InventoryService.Application.Features.StockBalances.Queries.GetSummaryQuery;

namespace Pos.InventoryService.IntegrationTests.Tests;

public class StockListTests : InventoryTest
{
    private async Task<List<StockListItemDto>> ListAsync(StockBalanceFilter? filter = null)
    {
        filter ??= new StockBalanceFilter();
        filter.BranchId = Fixture.BranchId;

        var response = await Fixture.SendAsync(new GetStockBalancesQuery
        {
            Parameter = new() { Filter = filter, OrderKey = StockBalanceOrderKey.ProductName }
        });

        response.TotalCount.Should().Be(response.Data.Count());
        return response.Data.ToList();
    }

    [Fact]
    public async Task List_ShowsNamesSkuAndUnit_OrderedByName()
    {
        await Fixture.SeedBalanceAsync(product: Fixture.VariantProductId, variant: Fixture.VariantId);
        await Fixture.SeedBalanceAsync(product: Fixture.VariantProductId, variant: Fixture.OtherVariantId);
        await Fixture.SeedBalanceAsync(10, 4, product: Fixture.DecimalProductId);
        await Fixture.SeedBalanceAsync(branch: Fixture.OtherBranchId);

        var items = await ListAsync();

        items.Select(x => (x.ProductNameEn, x.VariantName, x.Sku, x.UnitSymbol)).Should().Equal(
            ("Rice", null, "RICE-1", "kg"),
            ("Shirt", "Large", "SHIRT-L", "pc"),
            ("Shirt", "Small", "SHIRT-S", "pc"));
        items[0].IsDecimalAllowed.Should().BeTrue();
        items[0].AvailableQuantity.Should().Be(6);
        items[0].RowVersion.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("Shir", 2)]
    [InlineData("Small", 1)]
    [InlineData(" SHIRT-L ", 1)]
    [InlineData("nothing", 0)]
    public async Task Search_MatchesProductVariantAndSku(string search, int expected)
    {
        await Fixture.SeedBalanceAsync(product: Fixture.VariantProductId, variant: Fixture.VariantId);
        await Fixture.SeedBalanceAsync(product: Fixture.VariantProductId, variant: Fixture.OtherVariantId);
        await Fixture.SeedBalanceAsync(product: Fixture.DecimalProductId);

        (await ListAsync(new() { Search = search })).Should().HaveCount(expected);
    }

    [Fact]
    public async Task Levels_AndSummary_AgreeAndPutEachItemInOneLevel()
    {
        await Fixture.SeedBalanceAsync(0, threshold: 5);                                  // out
        await Fixture.SeedBalanceAsync(5, product: Fixture.DecimalProductId, threshold: 5); // low
        await Fixture.SeedBalanceAsync(1, product: Fixture.VariantProductId,
            variant: Fixture.VariantId, threshold: 0);                                    // in: no low level set
        await Fixture.SeedBalanceAsync(6, product: Fixture.VariantProductId,
            variant: Fixture.OtherVariantId, threshold: 5);                               // in
        await Fixture.SeedBalanceAsync(0, branch: Fixture.OtherBranchId);
        await Fixture.SeedBalanceAsync(0, tenant: Guid.NewGuid());

        (await ListAsync(new() { Level = StockLevel.Out })).Should().ContainSingle()
            .Which.ProductId.Should().Be(Fixture.ProductId);
        (await ListAsync(new() { Level = StockLevel.Low })).Should().ContainSingle()
            .Which.ProductId.Should().Be(Fixture.DecimalProductId);
        (await ListAsync(new() { Level = StockLevel.InStock })).Should().HaveCount(2);

        var summary = await Fixture.SendAsync(new GetStockSummaryQuery { BranchId = Fixture.BranchId });
        summary.Should().BeEquivalentTo(new StockSummaryDto { TotalCount = 4, LowCount = 1, OutCount = 1 });
    }
}
