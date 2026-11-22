using System.Collections.ObjectModel;
using Chronos.Core.Domain;
using FacilityOption = Chronos.Core.Domain.Infrastructure;

namespace Chronos.Algorithms.Infrastructure;

/// <summary>Linear value model. Production is valued per resource-unit-hour; other effects at completion.</summary>
public sealed class InfrastructureBenefitPolicy
{
    private readonly IReadOnlyDictionary<ResourceType, double> productionWeights;

    public double PlanningHorizonHours { get; }
    public IReadOnlyDictionary<ResourceType, double> ProductionValuePerUnitHour { get; }
    public double PopulationValuePerUnit { get; }
    public double TechnologyValuePerLevel { get; }
    public double StrategicValueWeight { get; }

    public InfrastructureBenefitPolicy(double planningHorizonHours,
        IReadOnlyDictionary<ResourceType, double>? productionValuePerUnitHour = null,
        double populationValuePerUnit = 0, double technologyValuePerLevel = 0,
        double strategicValueWeight = 0)
    {
        PlanningHorizonHours = Nonnegative(planningHorizonHours, nameof(planningHorizonHours));
        var copy = new Dictionary<ResourceType, double>();
        if (productionValuePerUnitHour is not null)
        {
            foreach (var (resource, weight) in productionValuePerUnitHour)
            {
                if (!Enum.IsDefined(resource)) throw new ArgumentOutOfRangeException(nameof(productionValuePerUnitHour));
                copy.Add(resource, Nonnegative(weight, nameof(productionValuePerUnitHour)));
            }
        }
        productionWeights = new ReadOnlyDictionary<ResourceType, double>(copy);
        ProductionValuePerUnitHour = productionWeights;
        PopulationValuePerUnit = Nonnegative(populationValuePerUnit, nameof(populationValuePerUnit));
        TechnologyValuePerLevel = Nonnegative(technologyValuePerLevel, nameof(technologyValuePerLevel));
        StrategicValueWeight = Nonnegative(strategicValueWeight, nameof(strategicValueWeight));
        if (copy.Values.All(weight => weight == 0) && populationValuePerUnit == 0 &&
            technologyValuePerLevel == 0 && strategicValueWeight == 0)
            throw new ArgumentException("At least one infrastructure benefit weight must be positive.");
    }

    public double Evaluate(FacilityOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        var remainingHours = Math.Max(0, PlanningHorizonHours - option.ConstructionTimeHours);
        var benefit = 0d;
        foreach (var (resource, changePerHour) in option.ProductionChangePerHour)
        {
            if (!productionWeights.TryGetValue(resource, out var weight) || weight == 0) continue;
            benefit = Add(benefit, Multiply(Multiply(changePerHour, remainingHours), weight));
        }
        benefit = Add(benefit, Multiply(option.PopulationImpact, PopulationValuePerUnit));
        benefit = Add(benefit, Multiply(option.TechnologyImpact, TechnologyValuePerLevel));
        benefit = Add(benefit, Multiply(option.StrategicValue, StrategicValueWeight));
        return benefit;
    }

    private static double Nonnegative(double value, string name) => double.IsFinite(value) && value >= 0
        ? value : throw new ArgumentOutOfRangeException(name);

    private static double Multiply(double left, double right) => Finite(left * right);
    private static double Add(double left, double right) => Finite(left + right);
    private static double Finite(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("Infrastructure benefit arithmetic exceeded the finite double range.");
}
