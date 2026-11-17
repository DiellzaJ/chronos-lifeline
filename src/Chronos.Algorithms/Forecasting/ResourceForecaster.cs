using Chronos.Core.Domain;

namespace Chronos.Algorithms.Forecasting;

/// <summary>O(1) constant-rate, continuous-flow forecasting with no input mutation, deliveries or event processing.</summary>
public static class ResourceForecaster
{
    public static ResourceForecast Forecast(ResourceInventory inventory, double atHours, ForecastPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(policy);
        ForecastArithmetic.Nonnegative(atHours, nameof(atHours));
        if (policy.SafetyStock > inventory.StorageCapacity)
            throw new ArgumentException("Safety stock exceeds the resource's dedicated storage capacity.", nameof(policy));

        var end = ForecastArithmetic.Finite(atHours + policy.HorizonHours);
        var stock = inventory.IsAvailable ? inventory.Stock : 0;
        var production = inventory.IsAvailable
            ? ForecastArithmetic.Finite(inventory.ProductionPerHour * (1 - policy.ProductionLossFraction)) : 0;
        var consumption = ForecastArithmetic.Finite(inventory.ConsumptionPerHour * (1 + policy.ConsumptionIncreaseFraction));
        var net = production - consumption;
        var raw = ForecastArithmetic.Finite(stock + ForecastArithmetic.Finite(net * policy.HorizonHours));
        var projection = new StockProjection(Math.Clamp(raw, 0, inventory.StorageCapacity),
            raw < 0 ? -raw : 0, raw > inventory.StorageCapacity ? raw - inventory.StorageCapacity : 0);

        double? stockout = net < 0 ? ForecastArithmetic.Finite(stock / -net) : null;
        double? safety = stock < policy.SafetyStock ? 0
            : net < 0 ? ForecastArithmetic.Finite((stock - policy.SafetyStock) / -net) : null;
        double? stockoutAt = stockout.HasValue ? ForecastArithmetic.Finite(atHours + stockout.Value) : null;
        double? deadline = safety.HasValue ? ForecastArithmetic.Finite(atHours + safety.Value) : null;
        double? slack = safety.HasValue ? safety.Value - policy.PlanningLeadTimeHours : null;
        double? latestDispatch = slack.HasValue ? ForecastArithmetic.Finite(atHours + slack.Value) : null;

        var alerts = ForecastAlerts.None;
        if (!inventory.IsAvailable) alerts |= ForecastAlerts.ResourceUnavailable;
        if (stock == 0 && net < 0) alerts |= ForecastAlerts.ShortageNow;
        if (stock < policy.SafetyStock) alerts |= ForecastAlerts.SafetyStockAlreadyLow;
        if (stockout <= policy.HorizonHours) alerts |= ForecastAlerts.StockoutWithinHorizon;
        if (safety <= policy.HorizonHours) alerts |= ForecastAlerts.SafetyThresholdWithinHorizon;
        if (slack <= 0) alerts |= ForecastAlerts.DispatchDueNow;
        if (slack <= policy.HorizonHours) alerts |= ForecastAlerts.DispatchDueWithinHorizon;
        return new ResourceForecast(inventory, policy, atHours, end, stock, production, consumption,
            projection, stockout, safety, stockoutAt, deadline, slack, latestDispatch, alerts);
    }
}

/// <summary>Independent no-forecast baseline: notices an immediate modeled deficit only.</summary>
public static class ReactiveShortageDetector
{
    public static bool IsShortageNow(ResourceInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        return inventory.IsAvailable
            ? inventory.Stock == 0 && inventory.ConsumptionPerHour > inventory.ProductionPerHour
            : inventory.ConsumptionPerHour > 0;
    }
}
