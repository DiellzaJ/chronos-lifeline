namespace Chronos.Core.Domain;

public enum InfrastructureKind { EnergyPlant, Farm, Hospital, Factory, DefenseSystem, ResearchStation, Spaceport, Mine }

/// <summary>Signed effects describe an option, not an applied construction decision.</summary>
public sealed class Infrastructure
{
    public int Id { get; }
    public string Name { get; }
    public int LocationId { get; }
    public InfrastructureKind Kind { get; }
    public double ConstructionCost { get; }
    public double ConstructionTimeHours { get; }
    public double PopulationImpact { get; }
    public double TechnologyImpact { get; }
    public double StrategicValue { get; }
    public IReadOnlyDictionary<ResourceType, double> ProductionChangePerHour { get; }

    public Infrastructure(int id, string name, int locationId, InfrastructureKind kind,
        double constructionCost, double constructionTimeHours, double populationImpact,
        double technologyImpact, double strategicValue, IReadOnlyDictionary<ResourceType, double> productionChangePerHour)
    {
        Id = Guard.Id(id, nameof(id));
        Name = Guard.Name(name, nameof(name));
        LocationId = Guard.Id(locationId, nameof(locationId));
        Kind = Guard.Defined(kind, nameof(kind));
        ConstructionCost = Guard.Nonnegative(constructionCost, nameof(constructionCost));
        ConstructionTimeHours = Guard.Nonnegative(constructionTimeHours, nameof(constructionTimeHours));
        PopulationImpact = Guard.Finite(populationImpact, nameof(populationImpact));
        TechnologyImpact = Guard.Finite(technologyImpact, nameof(technologyImpact));
        StrategicValue = Guard.Nonnegative(strategicValue, nameof(strategicValue));
        ArgumentNullException.ThrowIfNull(productionChangePerHour);
        var copy = new Dictionary<ResourceType, double>();
        foreach (var (type, change) in productionChangePerHour)
            copy.Add(Guard.Defined(type, nameof(productionChangePerHour)), Guard.Finite(change, nameof(productionChangePerHour)));
        ProductionChangePerHour = new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceType, double>(copy);
    }
}
