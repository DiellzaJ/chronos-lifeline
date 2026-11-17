using System.Globalization;
using Chronos.Algorithms.Forecasting;
using Chronos.Core.Domain;
using Chronos.Core.Examples;

internal static class ForecastDemonstration
{
    public static int Show(double horizonHours)
    {
        try
        {
            var galaxy = ExampleGalaxy.Create();
            Console.WriteLine(FormattableString.Invariant($"Resource forecast — snapshot 0 hours; horizon {horizonHours:G17} hours"));
            Console.WriteLine("Constant-rate, no-delivery projection. Lead time 6 hours + delay buffer 2 hours; safety stock min(4, capacity).");
            var modeled = 0;
            var warnings = 0;
            foreach (var location in galaxy.Graph.Locations.OrderBy(location => location.Id))
            foreach (var inventory in location.Resources.Values.OrderBy(resource => resource.Type))
            {
                var policy = new ForecastPolicy(horizonHours, 6, 2, Math.Min(4, inventory.StorageCapacity));
                var forecast = ResourceForecaster.Forecast(inventory, 0, policy);
                modeled++;
                if (forecast.RequiresAttention) warnings++;
                Console.WriteLine(FormattableString.Invariant($"{location.Id} {location.Name}/{inventory.Type}: usable={forecast.UsableStock:G17}; net/hour={forecast.NetChangePerHour:G17}; projected stock={forecast.Projection.Stock:G17}; unmet={forecast.Projection.UnmetDemand:G17}; waste={forecast.Projection.Waste:G17}"));
                Console.WriteLine($"  Stockout at: {Number(forecast.StockoutAtHours)}; deliver by: {Number(forecast.DeliveryDeadlineHours)}; " +
                    $"latest dispatch: {Number(forecast.LatestDispatchHours)} hours; alerts: {forecast.Alerts}");
            }
            Console.WriteLine($"Modeled inventories: {modeled}; attention flags: {warnings}. Supply alerts are advisory.");
            return 0;
        }
        catch (OverflowException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 3;
        }
    }

    public static int Compare()
    {
        var policy = new ForecastPolicy(24, 6, 2, 4);
        Console.WriteLine("Silent Famine snapshot comparison: initial stock 30, production 1/hour, consumption 3/hour, capacity 100.");
        Console.WriteLine("Horizon 24 hours; safety stock 4; lead time 6 + delay buffer 2 hours. No deliveries are assumed.");
        var initial = ResourceForecaster.Forecast(Stock(30, 1, 3), 0, policy);
        Console.WriteLine($"Initial forecast: stockout at {Number(initial.StockoutAtHours)}, deliver by {Number(initial.DeliveryDeadlineHours)}, dispatch by {Number(initial.LatestDispatchHours)} hours.");
        Console.WriteLine("Observed hour | Current stock | Predictive attention | Dispatch due now | Reactive shortage now");
        foreach (var hour in new[] { 0, 5, 10, 15 })
        {
            // Independent observation snapshots, not a mission/event simulation.
            var inventory = Stock(Math.Max(0, 30 - 2 * hour), 1, 3);
            var forecast = ResourceForecaster.Forecast(inventory, hour, policy);
            var reactive = ReactiveShortageDetector.IsShortageNow(inventory);
            Console.WriteLine(FormattableString.Invariant($"{hour} | {inventory.Stock:G17} | {forecast.RequiresAttention} | {forecast.Alerts.HasFlag(ForecastAlerts.DispatchDueNow)} | {reactive}"));
        }
        Console.WriteLine("Predictive attention starts at hour 0; dispatch is due at hour 5 while stock remains 20. Reactive detection starts at hour 15.");
        Console.WriteLine("These are warnings and deadlines; no delivery or survival improvement has been executed.");

        var original = Stock(60, 10, 12);
        var reduced = ResourceRateAdjustments.WithProduction(original, 4);
        var population = ResourceRateAdjustments.ForPopulation(original, 100, 200);
        Console.WriteLine("Independent changed-rate snapshots at hour 0 (same stock 60):");
        Console.WriteLine($"  Original runway: {Number(ResourceForecaster.Forecast(original, 0, new(48)).TimeToStockoutHours)} hours");
        Console.WriteLine($"  Production reduced 60%: {Number(ResourceForecaster.Forecast(reduced, 0, new(48)).TimeToStockoutHours)} hours");
        Console.WriteLine($"  Population doubled with opt-in proportional consumption: {Number(ResourceForecaster.Forecast(population, 0, new(48)).TimeToStockoutHours)} hours");
        return 0;
    }

    private static ResourceInventory Stock(double stock, double production, double consumption) =>
        new(ResourceType.Food, stock, 100, production, consumption);

    private static string Number(double? value) => value?.ToString("G17", CultureInfo.InvariantCulture) ?? "none";
}
