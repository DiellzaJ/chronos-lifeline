using System.Globalization;
using Chronos.Algorithms.Infrastructure;
using Chronos.Core.Domain;
using Chronos.Core.Examples;

internal static class InfrastructureDemonstration
{
    public static int Show(double budget, double quantum, double horizon)
    {
        try
        {
            var galaxy = ExampleGalaxy.Create();
            var policy = new InfrastructureBenefitPolicy(horizon,
                new Dictionary<ResourceType, double>
                {
                    [ResourceType.Food] = 0.1,
                    [ResourceType.Energy] = 0.1
                }, populationValuePerUnit: 0.001, technologyValuePerLevel: 1,
                strategicValueWeight: 1);
            var report = InfrastructurePlanner.Plan(galaxy.Graph, galaxy.Infrastructure,
                new InfrastructureOptimizationOptions(budget, quantum), policy);
            Console.WriteLine($"Phase 7 construction proposal — horizon {Fmt(horizon)} hours; budget {Fmt(budget)} credits; " +
                $"quantum {Fmt(quantum)} credits; galaxy revision {report.GraphRevision}");
            Print("0/1 dynamic programming", report.DynamicProgramming);
            Print("Greedy benefit per cost baseline", report.GreedyBaseline);
            foreach (var exclusion in report.Excluded)
                Console.WriteLine($"Excluded infrastructure {exclusion.Option.Id}: {exclusion.Reason}");
            var stats = report.DynamicProgramming.Statistics;
            Console.WriteLine($"DP transitions: {stats.TransitionsEvaluated}; reconstruction path nodes: {stats.PathNodesCreated}; " +
                $"elapsed: {stats.Elapsed.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture)} ms");
            Console.WriteLine("Proposal only: infrastructure, budgets and location effects were not applied.");
            return 0;
        }
        catch (OverflowException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 3;
        }
        catch (InvalidOperationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 4;
        }
    }

    private static void Print(string name, InfrastructurePlan plan)
    {
        Console.WriteLine($"{name}: {plan.Selections.Count} selected; benefit {Fmt(plan.TotalBenefitPoints)} points; " +
            $"actual cost {Fmt(plan.ActualConstructionCostCredits)} / reserved ceiling {Fmt(plan.ReservedBudgetCredits)} credits " +
            $"({plan.UsedBudgetUnits} units)");
        foreach (var selection in plan.Selections)
            Console.WriteLine($"  {selection.Option.Id}: {selection.Option.Name} at {selection.Option.LocationId}; " +
                $"benefit {Fmt(selection.BenefitPoints)}; cost {Fmt(selection.Option.ConstructionCost)}; " +
                $"completes at hour {Fmt(selection.CompletionHours)}");
    }

    private static string Fmt(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}
