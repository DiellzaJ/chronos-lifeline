using System.Diagnostics;
using System.Runtime.InteropServices;
using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

internal static class RoutingDemonstration
{
    public static int ShowOptions(string profile)
    {
        var (graph, request) = Tradeoff();
        var objective = profile == "emergency"
            ? new RouteObjective(0.05, 0.7, 0.05, 0.2, 4, 4, 10, 1)
            : new RouteObjective(0.2, 0.1, 0.6, 0.1, 4, 4, 10, 1);
        var result = ConstrainedRouter.FindRoutes(graph, request, objective);
        Console.WriteLine($"Constrained routing example — {profile} profile; graph revision {result.GraphRevision}");
        Console.WriteLine("Illustrative profile weights; stock and fleet reservations belong to later phases.");
        Console.WriteLine($"Conclusion: {result.Conclusion}; search limits: {result.LimitsReached}; " +
            $"output limited: {result.OutputTruncated}; heuristic: {result.Heuristic}");
        foreach (var route in result.Routes)
        {
            var t = route.Totals;
            Console.WriteLine(FormattableString.Invariant($"Routes [{string.Join(",", route.RouteIds)}]: score={t.Score:G17}; distance={t.Distance:G17}; hours={t.TravelTimeHours:G17}; fuel={t.Fuel:G17}; risk exposure={t.RiskExposure:G17}; success={t.Reliability:G17}; arrival={route.ArrivalHours:G17}"));
        }
        var s = result.Statistics;
        Console.WriteLine($"Labels generated: {s.GeneratedLabels}; expanded: {s.ExpandedLabels}; " +
            $"feasibility prunes: {s.FeasibilityPruned}; dominance prunes: {s.DominancePruned}; " +
            $"peak queue: {s.PeakQueueEntries}; peak active labels: {s.PeakActiveLabels}");
        return result.Routes.Count > 0 ? 0 : result.SearchTruncated ? 4 : 2;
    }

    public static int Compare()
    {
        Console.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription}; OS: {RuntimeInformation.OSDescription}; " +
            $"architecture: {RuntimeInformation.ProcessArchitecture}; logical processors: {Environment.ProcessorCount}");
        Console.WriteLine("Hard-coded fixtures, no random seed; Release build recommended. Two warmups, seven measured repetitions per query.");
        Console.WriteLine("Allocation = calling-thread managed allocated bytes per query, not peak resident memory. Times include preprocessing.");
        var geometry = Geometry();
        var dijkstra = Measure(() => DijkstraRouter.FindShortestPath(geometry, 0, 99));
        var astar = Measure(() => AStarRouter.FindShortestPath(geometry, 0, 99));
        Console.WriteLine("Geometry fixture: 3 vertices, 2 edges; both paths have distance cost 10.");
        Console.WriteLine("Algorithm | Cost | Settled | Examined | Heuristic checks (V/E) | Median allocated bytes | Median ms [min,max]");
        ScalarRow("Dijkstra", dijkstra);
        ScalarRow("A*", astar);

        var (graph, request) = Tradeoff();
        var baseline = Measure(() => DijkstraRouter.FindShortestPath(graph, 0, 2));
        var baselineFuel = baseline.Value.RouteIds.Sum(id => graph.GetRoute(id).Metrics.FuelConsumption);
        Console.WriteLine(FormattableString.Invariant($"Tradeoff fixture: 3 vertices, 12 edges; Phase 2 distance baseline cost={baseline.Value.TotalCost:G17}, fuel={baselineFuel:G17}, ship fuel={request.Ship.CurrentFuel:G17}; fuel-feasible={baselineFuel <= request.Ship.CurrentFuel}."));
        var objective = new RouteObjective();
        var full = Measure(() => ConstrainedRouter.FindRoutes(graph, request, objective, new(maxLabelsPerVertex: 64, useAStar: false)));
        var noPruning = Measure(() => ConstrainedRouter.FindRoutes(graph, request, objective, new(maxLabelsPerVertex: 64, useDominance: false, useAStar: false)));
        var bounded = Measure(() => ConstrainedRouter.FindRoutes(graph, request, objective, new(maxLabelsPerVertex: 1, useAStar: false)));
        Console.WriteLine("Algorithm | Best score | Choices | Complete frontier | Generated | Expanded | Peak active/queue | Median allocated bytes | Median ms [min,max]");
        Console.WriteLine(FormattableString.Invariant($"Phase 2 Dijkstra (fuel-infeasible) | {baseline.Value.TotalCost:G17} | 1 | n/a | n/a | {baseline.Value.Statistics.NodesSettled} | n/a | {baseline.MedianBytes} | {baseline.MedianMilliseconds:F6} [{baseline.MinimumMilliseconds:F6},{baseline.MaximumMilliseconds:F6}]"));
        MultiRow("Pareto, pruning on", full);
        MultiRow("Pareto, pruning off", noPruning);
        MultiRow("Pareto, one label/vertex", bounded);
        Console.WriteLine("This focused comparison does not establish general speed, memory or extreme-scale claims.");
        return 0;
    }

    private readonly record struct Measurement<T>(T Value, long MedianBytes, double MedianMilliseconds,
        double MinimumMilliseconds, double MaximumMilliseconds);

    private static Measurement<T> Measure<T>(Func<T> operation)
    {
        for (var warmup = 0; warmup < 2; warmup++) _ = operation();
        var bytes = new long[7];
        var milliseconds = new double[7];
        T value = default!;
        for (var repetition = 0; repetition < 7; repetition++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var started = Stopwatch.GetTimestamp();
            value = operation();
            milliseconds[repetition] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            bytes[repetition] = GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Array.Sort(bytes);
        Array.Sort(milliseconds);
        return new(value, bytes[3], milliseconds[3], milliseconds[0], milliseconds[^1]);
    }

    private static void ScalarRow(string name, Measurement<RouteSearchResult> measurement)
    {
        var r = measurement.Value;
        Console.WriteLine(FormattableString.Invariant($"{name} | {r.TotalCost:G17} | {r.Statistics.NodesSettled} | {r.Statistics.EdgesExamined} | {r.HeuristicVerticesChecked}/{r.HeuristicEdgesChecked} | {measurement.MedianBytes} | {measurement.MedianMilliseconds:F6} [{measurement.MinimumMilliseconds:F6},{measurement.MaximumMilliseconds:F6}]"));
    }

    private static void MultiRow(string name, Measurement<ConstrainedRouteResult> measurement)
    {
        var r = measurement.Value;
        var s = r.Statistics;
        var score = r.Routes.Count > 0 ? r.Routes[0].Totals.Score.ToString("G17", System.Globalization.CultureInfo.InvariantCulture) : "none";
        Console.WriteLine(FormattableString.Invariant($"{name} | {score} | {r.Routes.Count} | {r.ParetoFrontComplete} | {s.GeneratedLabels} | {s.ExpandedLabels} | {s.PeakActiveLabels}/{s.PeakQueueEntries} | {measurement.MedianBytes} | {measurement.MedianMilliseconds:F6} [{measurement.MinimumMilliseconds:F6},{measurement.MaximumMilliseconds:F6}]"));
    }

    private static (GalaxyGraph Graph, ConstrainedRouteRequest Request) Tradeoff()
    {
        var graph = new GalaxyGraph();
        for (var id = 0; id < 3; id++) graph.AddLocation(new(id, $"Node {id}", LocationKind.Planet, default, 0, 0, 0, 0, []));
        graph.AddRoute(new(0, 0, 1, new(1, 1, 8, 0, 10, 1)));
        graph.AddRoute(new(1, 0, 1, new(2, 2, 1, 0.1, 10, 0.9)));
        graph.AddRoute(new(2, 1, 2, new(1, 1, 3, 0.1, 10, 0.9)));
        graph.AddRoute(new(3, 0, 2, new(4, 1, 6, 0.3, 10, 0.8)));
        for (var id = 4; id < 12; id++) graph.AddRoute(new(id, 0, 1, new(2, 2, 1, 0.1, 10, 0.9)));
        var ship = new Spacecraft(0, "Demo ship", 0, 10, 10, 10, 100, 0, 1, 1);
        var mission = new Mission(0, 0, 2, ResourceType.Food, 5, 100, 1, 1);
        return (graph, new(ship, mission, 0, 0.8));
    }

    private static GalaxyGraph Geometry()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(new(0, "Origin", LocationKind.Planet, new(0, 0, 0), 0, 0, 0, 0, []));
        graph.AddLocation(new(1, "Detour", LocationKind.Station, new(-1, 0, 0), 0, 0, 0, 0, []));
        graph.AddLocation(new(99, "Destination", LocationKind.Colony, new(10, 0, 0), 0, 0, 0, 0, []));
        graph.AddRoute(new(0, 0, 99, new(10, 10, 10, 0, 10, 1)));
        graph.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        return graph;
    }
}
