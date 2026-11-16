namespace Chronos.Core.Domain;

public enum LocationKind { Planet, Colony, Station }

public readonly record struct Coordinates
{
    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    public Coordinates(double x, double y, double z)
    {
        X = Guard.Finite(x, nameof(x));
        Y = Guard.Finite(y, nameof(y));
        Z = Guard.Finite(z, nameof(z));
    }
}

/// <summary>A graph vertex. A kind discriminator avoids parallel model hierarchies.</summary>
public sealed class Location
{
    public int Id { get; }
    public string Name { get; }
    public LocationKind Kind { get; }
    public Coordinates Position { get; }
    public long Population { get; }
    public int TechnologyLevel { get; }
    public double DefenseLevel { get; }
    public double StrategicImportance { get; }
    public IReadOnlyDictionary<ResourceType, ResourceInventory> Resources { get; }

    public Location(int id, string name, LocationKind kind, Coordinates position, long population,
        int technologyLevel, double defenseLevel, double strategicImportance,
        IEnumerable<ResourceInventory> resources)
    {
        Id = Guard.Id(id, nameof(id));
        Name = Guard.Name(name, nameof(name));
        Kind = Guard.Defined(kind, nameof(kind));
        Position = position;
        ArgumentOutOfRangeException.ThrowIfNegative(population);
        Population = population;
        TechnologyLevel = Guard.Id(technologyLevel, nameof(technologyLevel));
        DefenseLevel = Guard.Nonnegative(defenseLevel, nameof(defenseLevel));
        StrategicImportance = Guard.Nonnegative(strategicImportance, nameof(strategicImportance));
        ArgumentNullException.ThrowIfNull(resources);
        var copy = new Dictionary<ResourceType, ResourceInventory>();
        foreach (var resource in resources)
        {
            ArgumentNullException.ThrowIfNull(resource);
            if (!copy.TryAdd(resource.Type, resource))
                throw new ArgumentException("Duplicate resource type.", nameof(resources));
        }
        Resources = new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceType, ResourceInventory>(copy);
    }
}
