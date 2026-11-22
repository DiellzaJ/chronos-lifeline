using Chronos.Core.Domain;
using FacilityOption = Chronos.Core.Domain.Infrastructure;

namespace Chronos.Algorithms.Infrastructure;

public enum InfrastructureOptimizationMethod { DynamicProgramming, GreedyBenefitPerCost }
public enum InfrastructureExclusionReason { ConstructionAfterHorizon, CostExceedsBudget }

public readonly record struct ExcludedInfrastructure(FacilityOption Option, InfrastructureExclusionReason Reason);
public readonly record struct InfrastructureSelection(FacilityOption Option, double BenefitPoints,
    int BudgetUnits, double ReservedBudgetCredits)
{
    public double CompletionHours => Option.ConstructionTimeHours;
}

public readonly record struct InfrastructureOptimizationStatistics(long TransitionsEvaluated,
    int PathNodesCreated, TimeSpan Elapsed);

public sealed class InfrastructurePlan
{
    public InfrastructureOptimizationMethod Method { get; }
    public IReadOnlyList<InfrastructureSelection> Selections { get; }
    public double TotalBenefitPoints { get; }
    public double ActualConstructionCostCredits { get; }
    public double ReservedBudgetCredits { get; }
    public int UsedBudgetUnits { get; }
    public InfrastructureOptimizationStatistics Statistics { get; }

    internal InfrastructurePlan(InfrastructureOptimizationMethod method, List<InfrastructureSelection> selections,
        int usedBudgetUnits, double quantum, InfrastructureOptimizationStatistics statistics)
    {
        Method = method;
        Selections = selections.AsReadOnly();
        UsedBudgetUnits = usedBudgetUnits;
        ReservedBudgetCredits = usedBudgetUnits * quantum;
        Statistics = statistics;
        var benefit = 0d;
        var cost = 0d;
        foreach (var selection in selections.OrderBy(selection => selection.Option.Id))
        {
            benefit = Finite(benefit + selection.BenefitPoints);
            cost = Finite(cost + selection.Option.ConstructionCost);
        }
        TotalBenefitPoints = benefit;
        ActualConstructionCostCredits = cost;
    }

    private static double Finite(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("Infrastructure plan total exceeded the finite double range.");
}

public sealed class InfrastructurePlanningReport
{
    public int BudgetUnits { get; }
    public double ReservedBudgetCeilingCredits { get; }
    public long GraphRevision { get; }
    public InfrastructurePlan DynamicProgramming { get; }
    public InfrastructurePlan GreedyBaseline { get; }
    public IReadOnlyList<ExcludedInfrastructure> Excluded { get; }

    internal InfrastructurePlanningReport(int budgetUnits, double quantum, long graphRevision,
        InfrastructurePlan dynamicProgramming, InfrastructurePlan greedyBaseline,
        List<ExcludedInfrastructure> excluded)
    {
        BudgetUnits = budgetUnits;
        ReservedBudgetCeilingCredits = budgetUnits * quantum;
        GraphRevision = graphRevision;
        DynamicProgramming = dynamicProgramming;
        GreedyBaseline = greedyBaseline;
        Excluded = excluded.AsReadOnly();
    }
}
