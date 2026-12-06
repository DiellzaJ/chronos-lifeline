using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Evaluation.Scenarios;

/// <summary>Small deterministic fixtures for explaining Phase 11 behavior, not benchmark workloads.</summary>
public static class ScenarioExamples
{
    public static IReadOnlyDictionary<string, ScenarioSnapshot> CreateAll()
    {
        var result = new Dictionary<string, ScenarioSnapshot>(StringComparer.Ordinal)
        {
            ["route-blocked"] = Create("Route blocked", blockRoute: true),
            ["food-shortage"] = Create("Food shortage", shortage: true),
            ["insufficient-ship-cargo"] = Create("Insufficient ship cargo", oversized: true),
            ["emergency-mission"] = Create("Emergency mission", emergency: true),
            ["autonomous-rescue"] = CreateAutonomousRescue()
        };
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, ScenarioSnapshot>(result);
    }

    private static ScenarioSnapshot Create(string name, bool blockRoute = false, bool shortage = false,
        bool oversized = false, bool emergency = false)
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(1, "Sol", 1000, oversized ? 100 : 50));
        graph.AddLocation(Location(2, "Haven", 150, 20));
        graph.AddLocation(Location(3, "Frontier", 75, shortage ? 0 : 30));
        graph.AddRoute(new Route(10, 1, 2, new(2, 2, 2, 0.05, 50, 0.99)));
        graph.AddRoute(new Route(11, 2, 3, new(3, 2, 2, 0.05, 50, 0.99)));
        graph.AddRoute(new Route(12, 1, 3, new(8, 1, 4, 0.01, 100, 1)));
        var ship = new Spacecraft(1, "Lifeline", 1, 20, 50, 50, 1, 0, 0.99, 1,
            ShipCapabilities.Medical | ShipCapabilities.Refrigerated);
        var firstMission = new Mission(1, 1, 3, ResourceType.Food, oversized ? 70 : 5,
            48, 4, 5);
        var events = new List<DynamicEvent>();
        if (blockRoute)
            events.Add(new RouteChangedEvent(1, 0, 1, 10, RouteChangeReason.Blocked,
                graph.GetRoute(10).Metrics.WithAvailability(false)));
        if (shortage)
            events.Add(new ResourceChangedEvent(2, 12, 0.8, 3,
                new ResourceInventory(ResourceType.Food, 0, 100, 0, 4)));
        if (emergency)
            events.Add(new MissionGeneratedEvent(3, 1, 1,
                new Mission(2, 1, 2, ResourceType.Food, 3, 36, 10, 8)));
        var farm = new Infrastructure(1, "Frontier hydroponics", 3, InfrastructureKind.Farm,
            40, 8, 0, 0, 2, new Dictionary<ResourceType, double> { [ResourceType.Food] = 3 });
        return new ScenarioSnapshot(name, 42, graph, [ship], [firstMission], [farm], events, 48);
    }

    private static Location Location(int id, string name, long population, double stock) => new(id, name,
        id == 1 ? LocationKind.Planet : LocationKind.Colony, new(id * 10, 0, 0), population, 2, 1, 3,
        [new(ResourceType.Food, stock, 100, id == 1 ? 2 : 1, id == 1 ? 1 : 2),
         new(ResourceType.Medicine, 10, 50, 0, 0)]);

    private static ScenarioSnapshot CreateAutonomousRescue()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(new Location(1, "Sol", LocationKind.Planet, new(0, 0, 0), 1000,
            2, 2, 3, [new(ResourceType.Food, 30, 30, 0, 0)]));
        graph.AddLocation(new Location(2, "Waystation", LocationKind.Station, new(2, 0, 0), 100,
            2, 2, 2, []));
        graph.AddLocation(new Location(3, "Frontier", LocationKind.Colony, new(5, 0, 0), 500,
            1, 1, 3, [new(ResourceType.Food, 5, 20, 0, 1)]));
        var primary = new Route(10, 1, 2, new(2, 2, 1, 0.02, 20, 0.99));
        graph.AddRoute(primary);
        graph.AddRoute(new Route(11, 2, 3, new(3, 2, 1, 0.02, 20, 0.99)));
        graph.AddRoute(new Route(12, 1, 3, new(8, 20, 6, 0.10, 20, 0.90)));
        graph.AddRoute(new Route(13, 1, 2, new(3, 1, 1.5, 0.01, 20, 0.98)));
        var ship = new Spacecraft(1, "Lifeline", 1, 20, 30, 30, 1, 0, 0.99, 1);
        var farm = new Infrastructure(1, "Frontier hydroponics", 3, InfrastructureKind.Farm,
            40, 8, 0, 0, 2, new Dictionary<ResourceType, double> { [ResourceType.Food] = 3 });
        // Dispatch begins at time 0; the route closure at 0.01 hours demonstrates that an
        // already in-flight mission continues while the live graph changes for future work.
        var block = new RouteChangedEvent(1, 0.01, 1, primary.Id, RouteChangeReason.Blocked,
            primary.Metrics.WithAvailability(false));
        return new ScenarioSnapshot("Autonomous food rescue", 13, graph, [ship], [], [farm], [block], 12);
    }
}
