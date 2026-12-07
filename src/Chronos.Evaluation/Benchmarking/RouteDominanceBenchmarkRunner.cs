using System.Diagnostics;
using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Evaluation.Datasets;

namespace Chronos.Evaluation.Benchmarking;

public sealed record DominanceRun(string Name, double MedianMilliseconds,
    double MinimumMilliseconds, double MaximumMilliseconds, long MedianManagedAllocatedBytes,
    long MedianGeneratedLabels, long MedianExpandedLabels, int MedianFeasibleRoutes,
    bool MedianSearchTruncated, double? BestRouteScore);

public sealed record RouteDominanceBenchmarkReport(string Tier, int Seed, int Warmups,
    int Repetitions, DominanceRun Enabled, DominanceRun Disabled,
    bool BestRouteScoresAgree);

/// <summary>Small-tier controlled ablation of constrained-route Pareto dominance pruning.</summary>
public static class RouteDominanceBenchmarkRunner
{
    private sealed record Sample(double Milliseconds, long AllocatedBytes, ConstrainedRouteResult Result);

    public static RouteDominanceBenchmarkReport Run(GeneratedGalaxyDataset dataset,
        int repetitions = 5, int warmups = 1)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repetitions);
        ArgumentOutOfRangeException.ThrowIfNegative(warmups);
        var ship = new Spacecraft(1, "Ablation ship", 1, 100, 1_000_000, 1_000_000,
            1, 0, 1, 0);
        var mission = new Mission(1, 1, dataset.Tier.LocationCount, ResourceType.Food,
            1, 1_000_000, 1, 1);
        var request = new ConstrainedRouteRequest(ship, mission, 0);
        var objective = new RouteObjective(distanceWeight: 1);
        ConstrainedRouteResult Search(bool dominance) => ConstrainedRouter.FindRoutes(dataset.Graph,
            request, objective, new RouteSearchOptions(useDominance: dominance));

        for (var index = 0; index < warmups; index++)
        { _ = Search(true); _ = Search(false); }
        var enabled = Measure(() => Search(true), repetitions);
        var disabled = Measure(() => Search(false), repetitions);
        var enabledSummary = Summarize("Dominance enabled", enabled);
        var disabledSummary = Summarize("Dominance disabled", disabled);
        return new(dataset.Tier.Name, dataset.Seed, warmups, repetitions,
            enabledSummary, disabledSummary,
            enabledSummary.BestRouteScore == disabledSummary.BestRouteScore);
    }

    private static List<Sample> Measure(Func<ConstrainedRouteResult> action, int repetitions)
    {
        var samples = new List<Sample>(repetitions);
        for (var index = 0; index < repetitions; index++)
        {
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var started = Stopwatch.GetTimestamp();
            var result = action();
            samples.Add(new(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, result));
        }
        return samples;
    }

    private static DominanceRun Summarize(string name, List<Sample> samples)
    {
        var ordered = samples.OrderBy(item => item.Milliseconds).ToArray();
        var median = ordered[ordered.Length / 2];
        var allocated = samples.Select(item => item.AllocatedBytes).Order().ElementAt(samples.Count / 2);
        var stats = median.Result.Statistics;
        return new(name, median.Milliseconds, ordered[0].Milliseconds, ordered[^1].Milliseconds,
            allocated, stats.GeneratedLabels, stats.ExpandedLabels, median.Result.Routes.Count,
            median.Result.SearchTruncated, median.Result.Routes.FirstOrDefault()?.Totals.Score);
    }
}
