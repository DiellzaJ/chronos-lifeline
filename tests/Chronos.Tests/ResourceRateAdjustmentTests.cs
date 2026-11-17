using Chronos.Algorithms.Forecasting;

namespace Chronos.Tests;

public sealed class ResourceRateAdjustmentTests
{
    [Fact]
    public void ProductionDecreaseRecomputesRunwayFromTheNewSnapshot()
    {
        var inventory = ResourceForecastTests.Stock(60, 100, 10, 12);
        var before = ResourceForecaster.Forecast(inventory, 50, new(48));
        var updated = ResourceRateAdjustments.WithProduction(inventory, 4);
        var after = ResourceForecaster.Forecast(updated, 50, new(48));
        Assert.Equal(30, before.TimeToStockoutHours);
        Assert.Equal(7.5, after.TimeToStockoutHours);
        Assert.Equal(57.5, after.StockoutAtHours);
        Assert.Equal(60, updated.Stock);
        Assert.Equal(10, inventory.ProductionPerHour);
    }

    [Fact]
    public void OptInPopulationScalingPreservesAllOtherResourceAttributes()
    {
        var inventory = ResourceForecastTests.Stock(60, 100, 10, 12, available: false);
        var grown = ResourceRateAdjustments.ForPopulation(inventory, 100, 200);
        Assert.Equal(24, grown.ConsumptionPerHour);
        Assert.Equal(inventory.Stock, grown.Stock);
        Assert.Equal(inventory.StorageCapacity, grown.StorageCapacity);
        Assert.Equal(inventory.ProductionPerHour, grown.ProductionPerHour);
        Assert.Equal(inventory.Importance, grown.Importance);
        Assert.Equal(inventory.Type, grown.Type);
        Assert.False(grown.IsAvailable);
        var available = ResourceForecastTests.Stock(60, 100, 10, 12);
        var forecast = ResourceForecaster.Forecast(ResourceRateAdjustments.ForPopulation(available, 100, 200), 0, new(48));
        Assert.Equal(60.0 / 14, forecast.TimeToStockoutHours);
        var emptyPopulation = ResourceRateAdjustments.ForPopulation(available, 100, 0);
        Assert.Equal(0, emptyPopulation.ConsumptionPerHour);
        Assert.Null(ResourceForecaster.Forecast(emptyPopulation, 0, new(48)).TimeToStockoutHours);
        Assert.Equal(12, inventory.ConsumptionPerHour);
        Assert.Same(inventory, ResourceRateAdjustments.ForPopulation(inventory, 0, 0));
    }

    [Fact]
    public void PopulationScalingCannotInferRatesFromAZeroReferencePopulation()
    {
        var inventory = ResourceForecastTests.Stock(60, 100, 10, 12);
        Assert.Throws<ArgumentException>(() => ResourceRateAdjustments.ForPopulation(inventory, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceRateAdjustments.ForPopulation(inventory, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceRateAdjustments.ForPopulation(inventory, 1, -1));
        Assert.Throws<ArgumentNullException>(() => ResourceRateAdjustments.ForPopulation(null!, 1, 2));
        Assert.Throws<ArgumentNullException>(() => ResourceRateAdjustments.WithProduction(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceRateAdjustments.WithProduction(inventory, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceRateAdjustments.WithProduction(inventory, double.NaN));
        Assert.Throws<OverflowException>(() => ResourceRateAdjustments.ForPopulation(ResourceForecastTests.Stock(0, 1, 0, double.MaxValue), 1, 2));
    }
}
