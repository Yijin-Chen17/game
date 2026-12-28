using Tide.Sim;

namespace Tide.Tests;

public sealed class CityRestockTests
{
    private static CityPolicy Full => new GovernanceDirective().EffectiveCity;

    [Fact]
    public void AidChangesPriorInventoryAndSalesButDoesNotScheduleAnExtraShipment()
    {
        var result = new CityRestock(Full).After(15);
        var a = result.WithoutAid;
        var b = result.WithAid;
        Assert.Equal((86, 118, 70, 30, 0), (a.Received, a.Available, a.Sold, a.Gap, a.Lack));
        Assert.Equal((86, 86, 86, 0, 14, 360), (b.Received, b.Available, b.Sold, b.Gap, b.Lack, b.DayAid));
        Assert.Equal((16, 86), (result.NextShipment!.Day, result.NextShipment.Received));
        Assert.Equal(22, result.FullShipmentDay);
        Assert.Equal(22, result.FullShelfDay);
        Assert.Equal(22, result.FullSalesDay);
    }

    [Fact]
    public void AccumulatedStockDoesNotMeanFullShipmentsOrFullSales()
    {
        var result = new CityRestock(Full with { PurchaseAid = false, ElectricTransit = false }).After(15);
        Assert.Equal(16, result.FullShelfDay);
        Assert.Null(result.FullShipmentDay);
        Assert.Null(result.FullSalesDay);
        Assert.Equal(86, result.NextShipment!.Received);
    }

    [Theory]
    [InlineData(15, 8930)]
    [InlineData(22, 8832)]
    [InlineData(29, 8734)]
    public void UsesActualOpeningDateAndObservedSales(int railDay, int sold)
    {
        var study = new CityRestock(Full with { RailDay = railDay });
        Assert.Equal(railDay, study.After(10).FullShipmentDay);
        Assert.Equal(sold, study.Trace.Summary.Sold);
    }

    [Fact]
    public void TheBufferIsGoneBeforeAnyoneIsTurnedAway()
    {
        var x = new CityRestock(Full);
        Assert.Equal(8, x.FirstShortDelivery);
        Assert.Equal(9, x.FirstEmptyClose);
        Assert.Equal(10, x.FirstTurnedAway);
        Assert.Equal(new CityDelivery(100, 86, 272), x.Delivery(8));
        Assert.Equal(new CityDelivery(114, 86, 286), x.Delivery(9));
        Assert.Equal(new CityDelivery(128, 86, 300), x.Delivery(10));
        Assert.Equal(100, x.Delivery(22).Delivered);
    }

    [Fact]
    public void ShelfSpaceCanConstrainDeliveryEvenAfterRailOpens()
    {
        var x = new CityRestock(Full with { PurchaseAid = false });
        var final = x.Delivery(90);
        Assert.Equal(100, final.RouteLimit);
        Assert.Equal(90, final.ShelfRoom);
        Assert.Equal(90, final.Delivered);
        Assert.True(final.Origin > 100);
    }

    [Fact]
    public void NoFutureEventsLeakIntoTheSupplyTrace()
    {
        var x = new CityRestock(Full, 9);
        Assert.Equal(9, x.FirstEmptyClose);
        Assert.Null(x.FirstTurnedAway);
        Assert.Throws<ArgumentOutOfRangeException>(() => x.Delivery(10));
        var y = new CityRestock(Full with { Capacity = 100 });
        Assert.Null(y.FirstShortDelivery);
        Assert.Null(y.FirstEmptyClose);
        Assert.Null(y.FirstTurnedAway);
    }

    [Fact]
    public void NeverWrapsOrInventsSupplyAfterTraceEnd()
    {
        var study = new CityRestock(Full with { Capacity = 75 }, 21);
        Assert.Equal(75, study.After(15).NextShipment!.Received);
        Assert.Null(study.After(15).FullShipmentDay);
        Assert.Null(study.After(21).NextShipment);
        Assert.Throws<ArgumentOutOfRangeException>(() => study.After(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => study.After(22));
    }
}
