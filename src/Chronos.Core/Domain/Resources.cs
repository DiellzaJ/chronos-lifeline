namespace Chronos.Core.Domain;

public enum ResourceType { Food, Water, Energy, Fuel, Medicine, RareMinerals, ConstructionMaterials }

/// <summary>Resource units and units per simulation hour. Capacity is dedicated to this resource.</summary>
public sealed class ResourceInventory
{
    public ResourceType Type { get; }
    public double Stock { get; }
    public double StorageCapacity { get; }
    public double ProductionPerHour { get; }
    public double ConsumptionPerHour { get; }
    public double Importance { get; }
    public bool IsAvailable { get; }

    public ResourceInventory(ResourceType type, double stock, double storageCapacity,
        double productionPerHour, double consumptionPerHour, double importance = 1, bool isAvailable = true)
    {
        Type = Guard.Defined(type, nameof(type));
        Stock = Guard.Nonnegative(stock, nameof(stock));
        StorageCapacity = Guard.Nonnegative(storageCapacity, nameof(storageCapacity));
        if (stock > storageCapacity) throw new ArgumentException("Stock exceeds storage capacity.", nameof(stock));
        ProductionPerHour = Guard.Nonnegative(productionPerHour, nameof(productionPerHour));
        ConsumptionPerHour = Guard.Nonnegative(consumptionPerHour, nameof(consumptionPerHour));
        Importance = Guard.Nonnegative(importance, nameof(importance));
        IsAvailable = isAvailable;
    }
}
