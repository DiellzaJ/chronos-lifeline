using Chronos.Algorithms.Forecasting;
using Chronos.Core.Domain;

namespace Chronos.Tests;

public sealed class ResourceForecastTests
{
    [Fact]
    public void DecliningStockHasAbsoluteDeadlinesAndConservesTheNetBalance()
    {
        var inventory = Stock(100, 200, 2, 7);
        var policy = new ForecastPolicy(30, 4, 2, 20);
        var result = ResourceForecaster.Forecast(inventory, 10, policy);
        Assert.Equal(-5, result.NetChangePerHour);
        Assert.Equal(new StockProjection(0, 50, 0), result.Projection);
        Assert.Equal(20, result.TimeToStockoutHours);
        Assert.Equal(30, result.StockoutAtHours);
        Assert.Equal(16, result.TimeToSafetyStockHours);
        Assert.Equal(26, result.DeliveryDeadlineHours);
        Assert.Equal(10, result.DispatchSlackHours);
        Assert.Equal(20, result.LatestDispatchHours);
        Assert.Equal(40, result.HorizonEndHours);
        Assert.True(result.Alerts.HasFlag(ForecastAlerts.StockoutWithinHorizon));
        Assert.True(result.Alerts.HasFlag(ForecastAlerts.DispatchDueWithinHorizon));
        Assert.False(result.Alerts.HasFlag(ForecastAlerts.DispatchDueNow));
        Assert.False(result.Alerts.HasFlag(ForecastAlerts.ShortageNow));
        Assert.Same(inventory, result.Inventory);
        Assert.Same(policy, result.Policy);
        Assert.Equal(100, inventory.Stock);
    }

    [Fact]
    public void OriginalDailyExampleIsConvertedToHours()
    {
        var inventory = Stock(10000, 20000, 300 / 24.0, 700 / 24.0);
        var result = ResourceForecaster.Forecast(inventory, 0, new(24));
        Assert.Equal(600, result.TimeToStockoutHours!.Value, 10);
        Assert.Equal(25, result.TimeToStockoutHours.Value / 24, 10);
        Assert.Equal(9600, result.Projection.Stock, 10);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(50, 100, 2, 2)]
    public void BalancedAndIdleInventoriesDoNotInventAStockout(double stock, double capacity, double production, double consumption)
    {
        var result = ResourceForecaster.Forecast(Stock(stock, capacity, production, consumption), 0, new(100));
        Assert.Null(result.TimeToStockoutHours);
        Assert.Null(result.TimeToSafetyStockHours);
        Assert.Null(result.DeliveryDeadlineHours);
        Assert.Null(result.LatestDispatchHours);
        Assert.Equal(stock, result.Projection.Stock);
        Assert.Equal(0, result.Projection.UnmetDemand);
        Assert.False(result.RequiresAttention);
    }

    [Fact]
    public void PositiveNetFlowSaturatesStorageAndReportsWaste()
    {
        var result = ResourceForecaster.Forecast(Stock(0, 10, 5, 3), 0, new(10));
        Assert.Equal(new StockProjection(10, 0, 10), result.Projection);
        Assert.Null(result.TimeToStockoutHours);
        Assert.False(result.RequiresAttention);
        var noStorage = ResourceForecaster.Forecast(Stock(0, 0, 5, 3), 0, new(10));
        Assert.Equal(new StockProjection(0, 0, 20), noStorage.Projection);
        Assert.False(noStorage.RequiresAttention);
    }

    [Fact]
    public void EmptyDecliningStockHasImmediateShortageEvenAtAZeroHorizon()
    {
        var inventory = Stock(0, 10, 1, 3);
        var now = ResourceForecaster.Forecast(inventory, 5, new(0));
        Assert.Equal(new StockProjection(0, 0, 0), now.Projection);
        Assert.Equal(0, now.TimeToStockoutHours);
        Assert.Equal(5, now.StockoutAtHours);
        Assert.True(now.Alerts.HasFlag(ForecastAlerts.ShortageNow));
        Assert.True(now.Alerts.HasFlag(ForecastAlerts.DispatchDueNow));
        Assert.True(ReactiveShortageDetector.IsShortageNow(inventory));
        Assert.Equal(8, ResourceForecaster.Forecast(inventory, 5, new(4)).Projection.UnmetDemand);
    }

    [Fact]
    public void ZeroProductionAndZeroConsumptionHaveDistinctBehavior()
    {
        var declining = ResourceForecaster.Forecast(Stock(6, 10, 0, 2), 0, new(5));
        Assert.Equal(3, declining.TimeToStockoutHours);
        Assert.Equal(new StockProjection(0, 4, 0), declining.Projection);
        var growing = ResourceForecaster.Forecast(Stock(6, 10, 2, 0), 0, new(5));
        Assert.Null(growing.TimeToStockoutHours);
        Assert.Equal(new StockProjection(10, 0, 6), growing.Projection);
    }

    [Fact]
    public void ThresholdComparisonsIncludeTheBoundaryWithoutAddingAnEpsilon()
    {
        var inventory = Stock(100, 200, 0, 5);
        var before = ResourceForecaster.Forecast(inventory, 0, new(Math.BitDecrement(20)));
        var at = ResourceForecaster.Forecast(inventory, 0, new(20));
        Assert.False(before.Alerts.HasFlag(ForecastAlerts.StockoutWithinHorizon));
        Assert.True(at.Alerts.HasFlag(ForecastAlerts.StockoutWithinHorizon));
        Assert.Equal(0, at.Projection.Stock);
        Assert.Equal(0, at.Projection.UnmetDemand);
        Assert.Equal(5, ResourceForecaster.Forecast(inventory, 0, new(21)).Projection.UnmetDemand);
        var full = ResourceForecaster.Forecast(Stock(0, 100, 5, 0), 0, new(20));
        Assert.Equal(new StockProjection(100, 0, 0), full.Projection);
    }

    [Fact]
    public void EqualityToSafetyStockOnlyTriggersForFallingStock()
    {
        Assert.False(ResourceForecaster.Forecast(Stock(20, 100, 2, 2), 0, new(10, safetyStock: 20)).RequiresAttention);
        var falling = ResourceForecaster.Forecast(Stock(20, 100, 1, 2), 0, new(10, safetyStock: 20));
        Assert.Equal(0, falling.TimeToSafetyStockHours);
        Assert.True(falling.Alerts.HasFlag(ForecastAlerts.DispatchDueNow));
        Assert.False(falling.Alerts.HasFlag(ForecastAlerts.SafetyStockAlreadyLow));
        var recovering = ResourceForecaster.Forecast(Stock(19, 100, 3, 2), 0, new(10, safetyStock: 20));
        Assert.True(recovering.Alerts.HasFlag(ForecastAlerts.SafetyStockAlreadyLow));
        Assert.Null(recovering.TimeToStockoutHours);
        Assert.Equal(29, recovering.Projection.Stock);
    }

    [Fact]
    public void LongLeadTimesCanRequireActionBeforeAStockoutEntersTheHorizon()
    {
        var result = ResourceForecaster.Forecast(Stock(100, 100, 0, 1), 0, new(20, leadTimeHours: 90));
        Assert.Equal(100, result.StockoutAtHours);
        Assert.Equal(10, result.LatestDispatchHours);
        Assert.False(result.Alerts.HasFlag(ForecastAlerts.StockoutWithinHorizon));
        Assert.True(result.Alerts.HasFlag(ForecastAlerts.DispatchDueWithinHorizon));
        Assert.False(result.Alerts.HasFlag(ForecastAlerts.DispatchDueNow));
    }

    [Fact]
    public void MissedDispatchDeadlinesArePreservedAsSignedEstimates()
    {
        var result = ResourceForecaster.Forecast(Stock(10, 100, 0, 1), 0, new(20, 12, 1, 2));
        Assert.Equal(8, result.DeliveryDeadlineHours);
        Assert.Equal(-5, result.DispatchSlackHours);
        Assert.Equal(-5, result.LatestDispatchHours);
        Assert.True(result.Alerts.HasFlag(ForecastAlerts.DispatchDueNow));
    }

    [Fact]
    public void RateMarginsAreExplicitStressAssumptionsAndDoNotChangeInputs()
    {
        var inventory = Stock(20, 100, 10, 8);
        var nominal = ResourceForecaster.Forecast(inventory, 0, new(12));
        Assert.Null(nominal.TimeToStockoutHours);
        var stress = ResourceForecaster.Forecast(inventory, 0,
            new(12, productionLossFraction: 0.2, consumptionIncreaseFraction: 0.25));
        Assert.Equal(8, stress.EffectiveProductionPerHour);
        Assert.Equal(10, stress.EffectiveConsumptionPerHour);
        Assert.Equal(10, stress.TimeToStockoutHours);
        Assert.Equal(new StockProjection(0, 4, 0), stress.Projection);
        Assert.Equal(10, inventory.ProductionPerHour);
        Assert.Equal(8, inventory.ConsumptionPerHour);
    }

    [Fact]
    public void UnavailableResourcesDoNotContributeUsableStockOrProduction()
    {
        var inventory = Stock(50, 100, 5, 2, available: false);
        var result = ResourceForecaster.Forecast(inventory, 0, new(4));
        Assert.Equal(0, result.UsableStock);
        Assert.Equal(0, result.EffectiveProductionPerHour);
        Assert.Equal(new StockProjection(0, 8, 0), result.Projection);
        Assert.True(result.Alerts.HasFlag(ForecastAlerts.ResourceUnavailable));
        Assert.True(result.Alerts.HasFlag(ForecastAlerts.ShortageNow));
        Assert.True(ReactiveShortageDetector.IsShortageNow(inventory));
        Assert.Equal(50, inventory.Stock);
        var restored = ResourceForecaster.Forecast(Stock(50, 100, 5, 2), 0, new(4));
        Assert.Equal(62, restored.Projection.Stock);
        Assert.False(restored.RequiresAttention);
        var noDemand = ResourceForecaster.Forecast(Stock(50, 100, 5, 0, available: false), 0, new(4));
        Assert.Equal(ForecastAlerts.ResourceUnavailable, noDemand.Alerts);
        Assert.False(ReactiveShortageDetector.IsShortageNow(noDemand.Inventory));
    }

    [Fact]
    public void EarlyWarningPrecedesTheIndependentReactiveBaseline()
    {
        var policy = new ForecastPolicy(24, 6, 2, 4);
        foreach (var time in new[] { 0, 5, 10, 15 })
        {
            var inventory = Stock(Math.Max(0, 30 - 2 * time), 100, 1, 3);
            var forecast = ResourceForecaster.Forecast(inventory, time, policy);
            Assert.True(forecast.RequiresAttention);
            Assert.Equal(time == 15, ReactiveShortageDetector.IsShortageNow(inventory));
            Assert.Equal(time >= 5, forecast.Alerts.HasFlag(ForecastAlerts.DispatchDueNow));
            if (time < 15) Assert.Equal(5, forecast.LatestDispatchHours);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void PolicyAndObservationTimeRejectInvalidNumbers(double invalid)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ForecastPolicy(invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ForecastPolicy(1, leadTimeHours: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ForecastPolicy(1, delayBufferHours: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ForecastPolicy(1, safetyStock: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ForecastPolicy(1, productionLossFraction: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ForecastPolicy(1, consumptionIncreaseFraction: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceForecaster.Forecast(Stock(1, 1, 0, 1), invalid, new(1)));
    }

    [Fact]
    public void ImpossiblePoliciesAndNullInputsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ForecastPolicy(1, productionLossFraction: 1.01));
        Assert.Throws<ArgumentException>(() => ResourceForecaster.Forecast(Stock(1, 1, 0, 1), 0, new(1, safetyStock: 2)));
        Assert.Throws<ArgumentNullException>(() => ResourceForecaster.Forecast(null!, 0, new(1)));
        Assert.Throws<ArgumentNullException>(() => ResourceForecaster.Forecast(Stock(1, 1, 0, 1), 0, null!));
        Assert.Throws<ArgumentNullException>(() => ReactiveShortageDetector.IsShortageNow(null!));
    }

    [Fact]
    public void NumericRangeFailuresNeverMasqueradeAsNoShortage()
    {
        Assert.Throws<OverflowException>(() => new ForecastPolicy(1, double.MaxValue, double.MaxValue));
        Assert.Throws<OverflowException>(() => ResourceForecaster.Forecast(Stock(0, 1, 0, 1), double.MaxValue, new(double.MaxValue)));
        Assert.Throws<OverflowException>(() => ResourceForecaster.Forecast(Stock(1, 1, 0, double.Epsilon), 0, new(0)));
        Assert.Throws<OverflowException>(() => ResourceForecaster.Forecast(Stock(double.MaxValue, double.MaxValue, double.MaxValue, 0), 0, new(1)));
        Assert.Throws<OverflowException>(() => ResourceForecaster.Forecast(Stock(0, 1, 0, double.MaxValue), 0, new(1, consumptionIncreaseFraction: 1)));
        Assert.Throws<OverflowException>(() => ResourceForecaster.Forecast(Stock(0, 1, 0, double.MaxValue), 0, new(2)));
    }

    internal static ResourceInventory Stock(double stock, double capacity, double production, double consumption, bool available = true) =>
        new(ResourceType.Food, stock, capacity, production, consumption, isAvailable: available);
}
