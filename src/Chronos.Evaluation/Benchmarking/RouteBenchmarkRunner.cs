using System.Diagnostics;
using Chronos.Algorithms.Routing;
using Chronos.Evaluation.Datasets;

namespace Chronos.Evaluation.Benchmarking;

public sealed record AlgorithmBenchmark(string Name, double MedianMilliseconds, double MinimumMilliseconds,
    double MaximumMilliseconds, long MedianAllocatedBytes, long SettledNodes, long ExaminedEdges,
    double? RouteCost);

public sealed record RouteBenchmarkReport(string Tier, string Scenario, int Seed, int Warmups, int Repetitions,
    int Locations, int Routes, int Missions, long? ProcessPeakWorkingSetBytes,
    AlgorithmBenchmark Dijkstra, AlgorithmBenchmark AStar, bool ResultsAgree,
    string Runtime, string OperatingSystem);

/// <summary>Repeated route benchmark; dataset construction is excluded from per-query time and allocation.</summary>
public static class RouteBenchmarkRunner
{
    private readonly record struct Sample(double Milliseconds, long AllocatedBytes,
        long SettledNodes, long ExaminedEdges, double? RouteCost);

    public static RouteBenchmarkReport Run(GeneratedGalaxyDataset dataset, int repetitions = 7, int warmups = 2)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repetitions);
        ArgumentOutOfRangeException.ThrowIfNegative(warmups);
        var origin = 1;
        var destination = dataset.Tier.LocationCount;

        for (var i = 0; i < warmups; i++)
        {
            _ = DijkstraRouter.FindShortestPath(dataset.Graph, origin, destination, RouteMetric.Distance);
            _ = AStarRouter.FindShortestPath(dataset.Graph, origin, destination, RouteMetric.Distance);
        }

        var dijkstra = Measure(repetitions,
            () => DijkstraRouter.FindShortestPath(dataset.Graph, origin, destination, RouteMetric.Distance));
        var astar = Measure(repetitions,
            () => AStarRouter.FindShortestPath(dataset.Graph, origin, destination, RouteMetric.Distance));
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var dijkstraReport = Summarize("Dijkstra", dijkstra);
        var astarReport = Summarize("A*", astar);
        return new(dataset.Tier.Name, dataset.Shape.ToString(), dataset.Seed, warmups, repetitions, dataset.Graph.LocationCount,
            dataset.Graph.RouteCount, dataset.Missions.Count,
            process.PeakWorkingSet64 > 0 ? process.PeakWorkingSet64 : null,
            dijkstraReport, astarReport,
            dijkstraReport.RouteCost == astarReport.RouteCost,
            System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            System.Runtime.InteropServices.RuntimeInformation.OSDescription);
    }

    private static List<Sample> Measure(int repetitions, Func<RouteSearchResult> search)
    {
        var results = new List<Sample>(repetitions);
        for (var i = 0; i < repetitions; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var started = Stopwatch.GetTimestamp();
            var result = search();
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            results.Add(new(elapsed, GC.GetAllocatedBytesForCurrentThread() - before,
                result.Statistics.NodesSettled, result.Statistics.EdgesExamined, result.TotalCost));
        }
        return results;
    }

    private static AlgorithmBenchmark Summarize(string name, List<Sample> results)
    {
        var ordered = results.OrderBy(item => item.Milliseconds).ToArray();
        var median = ordered[ordered.Length / 2];
        var allocation = results.Select(item => item.AllocatedBytes).Order().ElementAt(results.Count / 2);
        return new(name, median.Milliseconds, ordered[0].Milliseconds, ordered[^1].Milliseconds, allocation,
            median.SettledNodes, median.ExaminedEdges, median.RouteCost);
    }
}
