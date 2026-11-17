using Chronos.Core.Domain;

namespace Chronos.Algorithms.Forecasting;

[Flags]
public enum ForecastAlerts
{
    None = 0,
    ResourceUnavailable = 1,
    ShortageNow = 2,
    SafetyStockAlreadyLow = 4,
    StockoutWithinHorizon = 8,
    SafetyThresholdWithinHorizon = 16,
    DispatchDueNow = 32,
    DispatchDueWithinHorizon = 64
}

public readonly record struct StockProjection(double Stock, double UnmetDemand, double Waste);

/// <summary>Immutable no-delivery projection from one current inventory snapshot.</summary>
public sealed class ResourceForecast
{
    public ResourceInventory Inventory { get; }
    public ForecastPolicy Policy { get; }
    public double AtHours { get; }
    public double HorizonEndHours { get; }
    public double UsableStock { get; }
    public double EffectiveProductionPerHour { get; }
    public double EffectiveConsumptionPerHour { get; }
    public double NetChangePerHour => EffectiveProductionPerHour - EffectiveConsumptionPerHour;
    public StockProjection Projection { get; }
    public double? TimeToStockoutHours { get; }
    public double? TimeToSafetyStockHours { get; }
    public double? StockoutAtHours { get; }
    public double? DeliveryDeadlineHours { get; }
    public double? DispatchSlackHours { get; }
    public double? LatestDispatchHours { get; }
    public ForecastAlerts Alerts { get; }
    public bool RequiresAttention => Alerts != ForecastAlerts.None;

    internal ResourceForecast(ResourceInventory inventory, ForecastPolicy policy, double atHours, double horizonEndHours,
        double usableStock, double production, double consumption, StockProjection projection,
        double? timeToStockout, double? timeToSafetyStock, double? stockoutAt, double? deliveryDeadline,
        double? dispatchSlack, double? latestDispatch, ForecastAlerts alerts)
    {
        Inventory = inventory;
        Policy = policy;
        AtHours = atHours;
        HorizonEndHours = horizonEndHours;
        UsableStock = usableStock;
        EffectiveProductionPerHour = production;
        EffectiveConsumptionPerHour = consumption;
        Projection = projection;
        TimeToStockoutHours = timeToStockout;
        TimeToSafetyStockHours = timeToSafetyStock;
        StockoutAtHours = stockoutAt;
        DeliveryDeadlineHours = deliveryDeadline;
        DispatchSlackHours = dispatchSlack;
        LatestDispatchHours = latestDispatch;
        Alerts = alerts;
    }
}
