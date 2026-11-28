using System.Diagnostics;
using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Pulse;

namespace Chronos.Evaluation.Benchmarking;

public sealed record PlanBenchmark(string Name, double MedianMilliseconds, double MinimumMilliseconds,
    double MaximumMilliseconds, long MedianAllocatedBytes, double Utility, int AssignedMissions,
    double RouteScore);

public sealed record PulseBenchmarkReport(int Warmups, int Repetitions, PlanBenchmark BlindGreedy,
    PlanBenchmark FullReoptimization, PlanBenchmark Pulse, bool PulseWasLocalized,
    int SeededMissions, int AffectedMissions, int PreservedMissions);

/// <summary>Repeated comparison on one deterministic route-change fixture; not a scale benchmark.</summary>
public static class PulseBenchmarkRunner
{
    private sealed record Sample(double Milliseconds, long AllocatedBytes, MissionScheduleResult Plan);

    public static PulseBenchmarkReport Run(int repetitions = 7, int warmups = 2)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repetitions);
        ArgumentOutOfRangeException.ThrowIfNegative(warmups);
        var graph = CreateGraph();
        var ships = new[]
        {
            new Spacecraft(10, "Pulse One", 1, 50, 100, 100, 1, 0, 0.99, 0),
            new Spacecraft(11, "Pulse Two", 1, 50, 100, 100, 1, 0, 0.99, 0)
        };
        var missions = new[]
        {
            new Mission(1, 1, 2, ResourceType.Medicine, 5, 100, 10, 1),
            new Mission(2, 1, 3, ResourceType.Food, 5, 100, 2, 1)
        };
        var options = new MissionSchedulingOptions();
        var prior = MissionScheduler.Schedule(graph, ships, missions, options).Improved;
        var metrics = graph.GetRoute(100).Metrics;
        var updated = new RouteMetrics(metrics.Distance, metrics.TravelTimeHours, metrics.FuelConsumption,
            0.2, metrics.MaximumCapacity, metrics.Reliability);
        var trigger = new RouteChangedEvent(1, 0, 0.5, 100, RouteChangeReason.MetricsChanged, updated);
        graph.UpdateRouteMetrics(trigger.RouteId, updated);

        MissionScheduleResult Blind() => MissionScheduler.ScheduleFirstFeasible(graph, ships, missions, options);
        MissionScheduleResult Full() => MissionScheduler.Schedule(graph, ships, missions, options).Improved;
        PulseRepairResult Local() => PulseReplanner.Replan(graph, ships, missions, prior, trigger, 0,
            new PulseRepairOptions(options));
        for (var i = 0; i < warmups; i++) { _ = Blind(); _ = Full(); _ = Local(); }
        var blind = Measure(Blind, repetitions);
        var full = Measure(Full, repetitions);
        var pulse = Measure(() => Local().Plan, repetitions);
        var diagnostics = Local().Diagnostics;
        return new(warmups, repetitions, Summarize("Blind first-feasible", blind),
            Summarize("Full improved", full), Summarize("PULSE localized", pulse),
            diagnostics.UsedLocalizedRepair, diagnostics.SeededMissions,
            diagnostics.AffectedMissions, diagnostics.PreservedMissions);
    }

    private static List<Sample> Measure(Func<MissionScheduleResult> action, int repetitions)
    {
        var samples = new List<Sample>(repetitions);
        for (var i = 0; i < repetitions; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var started = Stopwatch.GetTimestamp();
            var result = action();
            samples.Add(new(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - before, result));
        }
        return samples;
    }

    private static PlanBenchmark Summarize(string name, List<Sample> samples)
    {
        var ordered = samples.OrderBy(item => item.Milliseconds).ToArray();
        var median = ordered[ordered.Length / 2];
        var allocations = samples.Select(item => item.AllocatedBytes).Order().ElementAt(samples.Count / 2);
        return new(name,
            median.Milliseconds, ordered[0].Milliseconds, ordered[^1].Milliseconds,
            allocations, median.Plan.TotalMissionUtility, median.Plan.Assignments.Count,
            median.Plan.TotalRouteScore);
    }

    private static GalaxyGraph CreateGraph()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(1, [new(ResourceType.Medicine, 50, 100, 0, 0), new(ResourceType.Food, 50, 100, 0, 0)]));
        graph.AddLocation(Location(2, [new(ResourceType.Medicine, 0, 100, 0, 0)]));
        graph.AddLocation(Location(3, [new(ResourceType.Food, 0, 100, 0, 0)]));
        graph.AddRoute(new Route(100, 1, 2, Metrics()));
        graph.AddRoute(new Route(200, 1, 3, Metrics()));
        return graph;
    }

    private static Location Location(int id, IEnumerable<ResourceInventory> resources) =>
        new(id, $"Pulse location {id}", LocationKind.Planet, default, 100, 1, 1, 1, resources);

    private static RouteMetrics Metrics() => new(1, 1, 1, 0.1, 50, 0.99);
}
