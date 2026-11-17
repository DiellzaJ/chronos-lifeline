using Chronos.Algorithms.Forecasting;
using Chronos.Core.Domain;

namespace Chronos.Tests;

public sealed class ResourceForecastOracleTests
{
    [Theory]
    [InlineData(104729)]
    [InlineData(1729)]
    [InlineData(42)]
    public void ClosedFormMatchesIndependentHourlyNetFlowAccounting(int seed)
    {
        var random = new Random(seed);
        for (var scenario = 0; scenario < 100; scenario++)
        {
            var capacity = random.Next(51);
            var stock = random.Next(capacity + 1);
            var production = random.Next(11);
            var consumption = random.Next(11);
            var horizon = random.Next(51);
            var available = random.Next(5) != 0;
            var inventory = new ResourceInventory((ResourceType)(scenario % 7), stock, capacity, production, consumption, isAvailable: available);
            var forecast = ResourceForecaster.Forecast(inventory, 7, new(horizon));
            double current = available ? stock : 0, unmet = 0, waste = 0;
            var supplyRate = available ? production : 0;
            for (var hour = 0; hour < horizon; hour++)
            {
                if (supplyRate >= consumption)
                {
                    var growth = supplyRate - consumption;
                    var stored = Math.Min(capacity - current, growth);
                    current += stored;
                    waste += growth - stored;
                }
                else
                {
                    var deficit = consumption - supplyRate;
                    var taken = Math.Min(current, deficit);
                    current -= taken;
                    unmet += deficit - taken;
                }
                Assert.InRange(current, 0, capacity);
            }
            Assert.Equal(new StockProjection(current, unmet, waste), forecast.Projection);
            Assert.InRange(forecast.Projection.Stock, 0, capacity);
            var balance = (available ? stock : 0) + (supplyRate - consumption) * horizon;
            Assert.Equal(balance, forecast.Projection.Stock + forecast.Projection.Waste - forecast.Projection.UnmetDemand);
            Assert.Equal(stock, inventory.Stock);
            var immediate = consumption > supplyRate && (!available || stock == 0);
            Assert.Equal(immediate, forecast.Alerts.HasFlag(ForecastAlerts.ShortageNow));
            var stockoutWithinHorizon = consumption > supplyRate
                && (available ? stock : 0) <= (consumption - supplyRate) * horizon;
            Assert.Equal(stockoutWithinHorizon, forecast.Alerts.HasFlag(ForecastAlerts.StockoutWithinHorizon));
            Assert.Equal(!available || stockoutWithinHorizon, forecast.RequiresAttention);
        }
    }
}
