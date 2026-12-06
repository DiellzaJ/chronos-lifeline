using Chronos.Algorithms.Allocation;

namespace Chronos.Web.Services;

public enum AllocationOutcome { NoModeledDemand, Incomplete, SomeDemandUnmet, AllDemandSatisfied }

public static class AllocationOutcomeClassifier
{
    public static AllocationOutcome Classify(ResourceAllocationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Network.Demands.Count == 0) return AllocationOutcome.NoModeledDemand;
        if (!plan.OptimizationCompleted) return AllocationOutcome.Incomplete;
        if (plan.Receipts.Any(x => x.UnmetQuantity > 0 || x.UnoptimizedUnits > 0)) return AllocationOutcome.SomeDemandUnmet;
        return AllocationOutcome.AllDemandSatisfied;
    }
}
