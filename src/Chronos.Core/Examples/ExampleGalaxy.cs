using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Core.Examples;

/// <summary>Fixed fixture: no randomness, scheduling, event processing or optimization.</summary>
public sealed class ExampleGalaxy
{
    public GalaxyGraph Graph { get; }
    public IReadOnlyList<Spacecraft> Spacecraft { get; }
    public IReadOnlyList<Mission> Missions { get; }
    public IReadOnlyList<Infrastructure> Infrastructure { get; }
    public IReadOnlyList<DynamicEvent> Events { get; }

    private ExampleGalaxy(GalaxyGraph graph, Spacecraft ship, Mission mission,
        Infrastructure infrastructure, DynamicEvent dynamicEvent)
    {
        Graph = graph;
        Spacecraft = Array.AsReadOnly(new[] { ship });
        Missions = Array.AsReadOnly(new[] { mission });
        Infrastructure = Array.AsReadOnly(new[] { infrastructure });
        Events = Array.AsReadOnly(new[] { dynamicEvent });
    }

    public static ExampleGalaxy Create()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(new Location(10, "Helios", LocationKind.Planet, new(0, 0, 0), 1000, 3, 5, 10,
            [new(ResourceType.Food, 500, 1000, 20, 10), new(ResourceType.Fuel, 200, 500, 5, 1),
                new(ResourceType.Medicine, 20, 50, 0, 0)]));
        graph.AddLocation(new Location(20, "Dawn", LocationKind.Colony, new(15, 0, 0), 100, 1, 1, 8,
            [new(ResourceType.Food, 30, 100, 1, 3), new(ResourceType.Medicine, 2, 30, 0, 0.1)]));
        graph.AddLocation(new Location(30, "Relay", LocationKind.Station, new(5, 4, 0), 10, 2, 2, 5, []));
        graph.AddLocation(new Location(99, "Farhaven", LocationKind.Colony, new(100, 100, 0), 20, 1, 0, 2, []));
        graph.AddRoute(new Route(100, 10, 20, new(15, 10, 25, 0.1, 500, 0.97)));
        graph.AddRoute(new Route(101, 20, 10, new(15, 12, 30, 0.15, 300, 0.95)));
        graph.AddRoute(new Route(102, 10, 30, new(2, 1, 3, 0.2, 100, 0.9), isWormhole: true));
        graph.AddRoute(new Route(103, 30, 20, new(11, 7, 15, 0.3, 80, 0.8, isAvailable: false)));
        var ship = new Spacecraft(1, "Lifeline One", 10, 50, 100, 80, 1, 0, 0.99, 2, ShipCapabilities.Medical);
        var mission = new Mission(1, 10, 20, ResourceType.Medicine, 10, 24, 5, 10, ShipCapabilities.Medical);
        var farm = new Infrastructure(1, "Dawn farm", 20, InfrastructureKind.Farm, 100, 48, 0, 0, 3,
            new Dictionary<ResourceType, double> { [ResourceType.Food] = 5, [ResourceType.Energy] = -1 });
        var collapse = new RouteChangedEvent(1, 12, 1, 102, RouteChangeReason.WormholeCollapsed,
            graph.GetRoute(102).Metrics.WithAvailability(false));
        return new ExampleGalaxy(graph, ship, mission, farm, collapse);
    }
}
