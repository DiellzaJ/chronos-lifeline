using System.Diagnostics;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using FacilityOption = Chronos.Core.Domain.Infrastructure;

namespace Chronos.Algorithms.Infrastructure;

/// <summary>0/1 budgeted infrastructure selection with discretized credits and a greedy comparison.</summary>
public static class InfrastructurePlanner
{
    private sealed record Candidate(FacilityOption Option, double Benefit, int BudgetUnits);
    private sealed record PathNode(PathNode? Previous, int CandidateIndex);

    public static InfrastructurePlanningReport Plan(GalaxyGraph graph, IEnumerable<FacilityOption> options,
        InfrastructureOptimizationOptions optimizationOptions, InfrastructureBenefitPolicy benefitPolicy)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(optimizationOptions);
        ArgumentNullException.ThrowIfNull(benefitPolicy);
        var input = options.ToArray();
        var seen = new HashSet<int>();
        foreach (var option in input)
        {
            ArgumentNullException.ThrowIfNull(option);
            if (!seen.Add(option.Id)) throw new ArgumentException($"Duplicate infrastructure ID {option.Id}.", nameof(options));
            _ = graph.GetLocation(option.LocationId);
        }

        var revision = graph.Revision;
        var budgetUnits = FloorBudgetUnits(optimizationOptions);
        var eligible = new List<Candidate>();
        var excluded = new List<ExcludedInfrastructure>();
        foreach (var option in input.OrderBy(option => option.Id))
        {
            if (option.ConstructionTimeHours > benefitPolicy.PlanningHorizonHours)
            {
                excluded.Add(new(option, InfrastructureExclusionReason.ConstructionAfterHorizon));
                continue;
            }
            var costUnits = CeilingCostUnits(option.ConstructionCost, optimizationOptions.BudgetQuantumCredits,
                budgetUnits);
            if (costUnits is null)
            {
                excluded.Add(new(option, InfrastructureExclusionReason.CostExceedsBudget));
                continue;
            }
            eligible.Add(new(option, benefitPolicy.Evaluate(option), costUnits.Value));
        }

        var transitions = checked((long)eligible.Count * (budgetUnits + 1L));
        if (transitions > optimizationOptions.MaxDynamicProgrammingTransitions)
            throw new InvalidOperationException($"Dynamic-programming transition estimate {transitions} exceeds configured limit " +
                $"{optimizationOptions.MaxDynamicProgrammingTransitions}; increase the budget quantum or raise the explicit limit.");

        var dpStarted = Stopwatch.GetTimestamp();
        var bestBenefit = new double[budgetUnits + 1];
        var bestPath = new PathNode?[budgetUnits + 1];
        long evaluated = 0;
        var pathNodes = 0;
        for (var itemIndex = 0; itemIndex < eligible.Count; itemIndex++)
        {
            var item = eligible[itemIndex];
            for (var capacity = budgetUnits; capacity >= item.BudgetUnits; capacity--)
            {
                evaluated++;
                var candidateBenefit = Finite(bestBenefit[capacity - item.BudgetUnits] + item.Benefit);
                if (candidateBenefit <= bestBenefit[capacity]) continue;
                if (pathNodes >= optimizationOptions.MaxPathNodes)
                    throw new InvalidOperationException($"DP reconstruction path-node limit {optimizationOptions.MaxPathNodes} was reached.");
                bestBenefit[capacity] = candidateBenefit;
                bestPath[capacity] = new PathNode(bestPath[capacity - item.BudgetUnits], itemIndex);
                pathNodes++;
            }
        }
        var chosenIndexes = new HashSet<int>();
        for (var path = bestPath[budgetUnits]; path is not null; path = path.Previous)
            if (!chosenIndexes.Add(path.CandidateIndex))
                throw new InvalidOperationException("A 0/1 DP reconstruction selected an option more than once.");
        var dpPlan = CreatePlan(InfrastructureOptimizationMethod.DynamicProgramming, eligible, chosenIndexes,
            optimizationOptions, budgetUnits,
            new(evaluated, pathNodes, Stopwatch.GetElapsedTime(dpStarted)));

        var greedyStarted = Stopwatch.GetTimestamp();
        var greedyIndexes = new HashSet<int>();
        var remaining = budgetUnits;
        foreach (var index in Enumerable.Range(0, eligible.Count).Where(index => eligible[index].Benefit > 0)
                     .OrderByDescending(index => eligible[index].BudgetUnits == 0
                         ? double.PositiveInfinity : eligible[index].Benefit / eligible[index].BudgetUnits)
                     .ThenByDescending(index => eligible[index].Benefit)
                     .ThenBy(index => eligible[index].BudgetUnits)
                     .ThenBy(index => eligible[index].Option.Id))
        {
            var item = eligible[index];
            if (item.BudgetUnits > remaining) continue;
            greedyIndexes.Add(index);
            remaining -= item.BudgetUnits;
        }
        var greedyPlan = CreatePlan(InfrastructureOptimizationMethod.GreedyBenefitPerCost, eligible,
            greedyIndexes, optimizationOptions, budgetUnits,
            new(eligible.Count, 0, Stopwatch.GetElapsedTime(greedyStarted)));
        return new InfrastructurePlanningReport(budgetUnits, optimizationOptions.BudgetQuantumCredits,
            revision, dpPlan, greedyPlan, excluded);
    }

    private static InfrastructurePlan CreatePlan(InfrastructureOptimizationMethod method,
        List<Candidate> candidates, HashSet<int> selectedIndexes, InfrastructureOptimizationOptions options,
        int budgetUnits, InfrastructureOptimizationStatistics statistics)
    {
        var selected = new List<InfrastructureSelection>(selectedIndexes.Count);
        var usedUnits = 0;
        foreach (var index in selectedIndexes.OrderBy(index => candidates[index].Option.Id))
        {
            var candidate = candidates[index];
            usedUnits = checked(usedUnits + candidate.BudgetUnits);
            var reservedCredits = candidate.BudgetUnits * options.BudgetQuantumCredits;
            selected.Add(new(candidate.Option, candidate.Benefit, candidate.BudgetUnits, reservedCredits));
        }
        if (usedUnits > budgetUnits) throw new InvalidOperationException("Infrastructure plan exceeds its quantized budget.");
        var plan = new InfrastructurePlan(method, selected, usedUnits, options.BudgetQuantumCredits, statistics);
        if (plan.ReservedBudgetCredits > options.BudgetCredits ||
            plan.ActualConstructionCostCredits > options.BudgetCredits)
            throw new InvalidOperationException("Infrastructure plan exceeds the requested credit budget.");
        return plan;
    }

    private static int FloorBudgetUnits(InfrastructureOptimizationOptions options)
    {
        var ratio = options.BudgetCredits / options.BudgetQuantumCredits;
        if (!double.IsFinite(ratio)) throw new OverflowException("Budget quantum count exceeded the finite double range.");
        if (ratio > options.MaxBudgetUnits + 1d)
            throw new InvalidOperationException($"Discretized budget exceeds configured maximum {options.MaxBudgetUnits}; increase the budget quantum.");
        var units = (long)Math.Floor(ratio);
        while (units > 0 && units * options.BudgetQuantumCredits > options.BudgetCredits) units--;
        while (units < options.MaxBudgetUnits && (units + 1) * options.BudgetQuantumCredits <= options.BudgetCredits) units++;
        if (units > options.MaxBudgetUnits)
            throw new InvalidOperationException($"Discretized budget requires {units} units, above configured maximum {options.MaxBudgetUnits}; increase the budget quantum.");
        return checked((int)units);
    }

    private static int? CeilingCostUnits(double cost, double quantum, int budgetUnits)
    {
        if (cost == 0) return 0;
        var ratio = cost / quantum;
        if (!double.IsFinite(ratio)) return null;
        var units = Math.Ceiling(ratio);
        if (units > budgetUnits) return null;
        var count = checked((int)units);
        while (count * quantum < cost)
        {
            if (count >= budgetUnits) return null;
            count++;
        }
        return count;
    }

    private static double Finite(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("Infrastructure DP benefit exceeded the finite double range.");
}
