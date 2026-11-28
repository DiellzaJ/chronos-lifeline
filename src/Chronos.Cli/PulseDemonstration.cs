using System.Globalization;
using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Pulse;

internal static class PulseDemonstration
{
    public static int Compare()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(1, [new(ResourceType.Medicine, 50, 100, 0, 0), new(ResourceType.Food, 50, 100, 0, 0)]));
        graph.AddLocation(Location(2, [new(ResourceType.Medicine, 0, 100, 0, 0)]));
        graph.AddLocation(Location(3, [new(ResourceType.Food, 0, 100, 0, 0)]));
        graph.AddRoute(new Route(100, 1, 2, Metrics()));
        graph.AddRoute(new Route(200, 1, 3, Metrics()));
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
        var previous = MissionScheduler.Schedule(graph, ships, missions, options).Improved;
        var old = graph.GetRoute(100).Metrics;
        var changed = new RouteMetrics(old.Distance, old.TravelTimeHours, old.FuelConsumption,
            0.4, old.MaximumCapacity, old.Reliability, old.IsAvailable);
        var trigger = new RouteChangedEvent(1, 0, 0.5, 100, RouteChangeReason.MetricsChanged, changed);
        graph.UpdateRouteMetrics(trigger.RouteId, changed);

        var result = PulseReplanner.Compare(graph, ships, missions, previous, trigger, 0,
            new PulseRepairOptions(options));
        Console.WriteLine("PULSE localized repair comparison — fixed two-mission fixture");
        Console.WriteLine("Scores report assigned utility, assigned count and route objective; timings/allocations are one-run diagnostics.");
        Print("Blind first-feasible greedy", result.BlindGreedyMetrics, result.BlindGreedyPlan);
        Print("Full global reoptimization", result.FullReoptimizationMetrics, result.FullReoptimizationPlan);
        Print("PULSE", result.PulseMetrics, result.PulsePlan.Plan);
        var diagnostics = result.PulsePlan.Diagnostics;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"PULSE mode: {(diagnostics.UsedLocalizedRepair ? "localized" : "full fallback")}; fallback reason: {diagnostics.FallbackReason}; seeds {diagnostics.SeededMissions}; affected {diagnostics.AffectedMissions}; preserved {diagnostics.PreservedMissions}; dependency expansions {diagnostics.DependencyExpansions}; delay regret {diagnostics.TotalRegretPoints:F3} points"));
        Console.WriteLine("Managed allocation is thread allocation, not peak memory. This fixture is not a benchmark or quality claim.");
        return 0;
    }

    private static void Print(string label, PlanComparisonMetrics metrics, MissionScheduleResult plan)
    {
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{label}: utility {metrics.MissionUtility:F3}; assigned {metrics.AssignedMissions}; route score {metrics.RouteScore:F3}; elapsed {metrics.Elapsed.TotalMilliseconds:F3} ms; managed allocated {metrics.ManagedAllocatedBytes} bytes"));
        foreach (var assignment in plan.Assignments.OrderBy(item => item.Mission.Id))
            Console.WriteLine($"  mission {assignment.Mission.Id} -> ship {assignment.SpacecraftId}, " +
                $"route {string.Join(",", assignment.DeliveryLeg.RouteIds)}");
    }

    private static Location Location(int id, IEnumerable<ResourceInventory> resources) =>
        new(id, $"Pulse location {id}", LocationKind.Planet, default, 100, 1, 1, 1, resources);

    private static RouteMetrics Metrics() => new(1, 1, 1, 0.1, 50, 0.99);
}
