using Chronos.Core.Domain;

namespace Chronos.Algorithms.Forecasting;

/// <summary>Explicit snapshot transformations, not simulation events. Stock is unchanged at the observation instant.</summary>
public static class ResourceRateAdjustments
{
    public static ResourceInventory WithProduction(ResourceInventory inventory, double productionPerHour)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        return new ResourceInventory(inventory.Type, inventory.Stock, inventory.StorageCapacity, productionPerHour,
            inventory.ConsumptionPerHour, inventory.Importance, inventory.IsAvailable);
    }

    /// <summary>Opt-in linear population-linked consumption; production and other location attributes are not inferred.</summary>
    public static ResourceInventory ForPopulation(ResourceInventory inventory, long previousPopulation, long newPopulation)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentOutOfRangeException.ThrowIfNegative(previousPopulation);
        ArgumentOutOfRangeException.ThrowIfNegative(newPopulation);
        if (previousPopulation == newPopulation) return inventory;
        if (previousPopulation == 0)
            throw new ArgumentException("An explicit consumption rate is required when the reference population is zero.", nameof(previousPopulation));
        var consumption = ForecastArithmetic.Finite(inventory.ConsumptionPerHour * ((double)newPopulation / previousPopulation));
        return new ResourceInventory(inventory.Type, inventory.Stock, inventory.StorageCapacity, inventory.ProductionPerHour,
            consumption, inventory.Importance, inventory.IsAvailable);
    }
}
