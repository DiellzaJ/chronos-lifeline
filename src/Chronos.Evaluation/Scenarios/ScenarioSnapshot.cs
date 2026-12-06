using Chronos.Algorithms.Scheduling;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Evaluation.Scenarios;

/// <summary>An immutable, validated input snapshot. Entity values are immutable; the graph is privately copied.</summary>
public sealed class ScenarioSnapshot
{
    private readonly GalaxyGraph _graph;
    private readonly IReadOnlyList<Location> _locations;
    private readonly IReadOnlyList<Route> _routes;
    public string Name { get; }
    public int? Seed { get; }
    public double HorizonHours { get; }
    public IReadOnlyList<Location> Locations => _locations;
    public IReadOnlyList<Route> Routes => _routes;
    public IReadOnlyList<Spacecraft> Spacecraft { get; }
    public IReadOnlyList<Mission> Missions { get; }
    public IReadOnlyList<Infrastructure> Infrastructure { get; }
    public IReadOnlyList<DynamicEvent> Events { get; }
    public MissionSchedulingOptions Scheduling { get; }
    public SimulationScoringPolicy Scoring { get; }
    public int LocationCount => _graph.LocationCount;
    public int RouteCount => _graph.RouteCount;
    public long GraphRevision => _graph.Revision;

    public ScenarioSnapshot(string name, int? seed, GalaxyGraph graph, IEnumerable<Spacecraft> spacecraft,
        IEnumerable<Mission> missions, IEnumerable<Infrastructure> infrastructure, IEnumerable<DynamicEvent> events,
        double horizonHours, MissionSchedulingOptions? scheduling = null, SimulationScoringPolicy? scoring = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(spacecraft);
        ArgumentNullException.ThrowIfNull(missions);
        ArgumentNullException.ThrowIfNull(infrastructure);
        ArgumentNullException.ThrowIfNull(events);
        if (!double.IsFinite(horizonHours) || horizonHours < 0) throw new ArgumentOutOfRangeException(nameof(horizonHours));
        Name = name;
        Seed = seed;
        HorizonHours = horizonHours;
        _graph = CloneGraph(graph);
        _locations = Array.AsReadOnly(_graph.Locations.OrderBy(x => x.Id).ToArray());
        _routes = Array.AsReadOnly(_graph.Routes.OrderBy(x => x.Id).ToArray());
        var ships = spacecraft.ToArray(); var missionItems = missions.ToArray();
        var infrastructureItems = infrastructure.ToArray(); var eventItems = events.ToArray();
        if (ships.Any(x => x is null) || missionItems.Any(x => x is null) ||
            infrastructureItems.Any(x => x is null) || eventItems.Any(x => x is null))
            throw new ArgumentException("Scenario collections cannot contain null entities.");
        Spacecraft = Array.AsReadOnly(ships.OrderBy(x => x.Id).ToArray());
        Missions = Array.AsReadOnly(missionItems.OrderBy(x => x.Id).ToArray());
        Infrastructure = Array.AsReadOnly(infrastructureItems.OrderBy(x => x.Id).ToArray());
        Events = Array.AsReadOnly(eventItems.OrderBy(x => x.OccursAtHours).ThenBy(x => x.Id).ToArray());
        Scheduling = scheduling ?? new MissionSchedulingOptions();
        Scoring = scoring ?? new SimulationScoringPolicy();
        Validate();
    }

    public Location GetLocation(int id) => _graph.GetLocation(id);
    public Route GetRoute(int id) => _graph.GetRoute(id);
    public IReadOnlyList<Route> GetOutgoingRoutes(int locationId) =>
        Array.AsReadOnly(_graph.GetOutgoingRoutes(locationId).OrderBy(x => x.Id).ToArray());
    internal GalaxyGraph CopyGraph() => CloneGraph(_graph);
    internal GalaxyGraph GraphForExecution => _graph;

    public SimulationScenario ToSimulationScenario() => new(_graph, Spacecraft, Missions, Events,
        HorizonHours, Scheduling, Scoring);

    public ScenarioSnapshot With(string? name = null, int? seed = null, bool preserveSeed = true,
        GalaxyGraph? graph = null, IEnumerable<Spacecraft>? spacecraft = null, IEnumerable<Mission>? missions = null,
        IEnumerable<Infrastructure>? infrastructure = null, IEnumerable<DynamicEvent>? events = null,
        double? horizonHours = null, MissionSchedulingOptions? scheduling = null,
        SimulationScoringPolicy? scoring = null) => new(name ?? Name, preserveSeed ? Seed : seed,
            graph ?? _graph, spacecraft ?? Spacecraft, missions ?? Missions,
            infrastructure ?? Infrastructure, events ?? Events, horizonHours ?? HorizonHours,
            scheduling ?? Scheduling, scoring ?? Scoring);

    private void Validate()
    {
        Unique(Spacecraft.Select(x => x.Id), "spacecraft");
        Unique(Missions.Select(x => x.Id), "mission");
        Unique(Infrastructure.Select(x => x.Id), "infrastructure");
        Unique(Events.Select(x => x.Id), "event");
        var locations = _graph.Locations.ToDictionary(x => x.Id);
        var missionIds = Missions.Select(x => x.Id).ToHashSet();
        foreach (var ship in Spacecraft) _ = _graph.GetLocation(ship.LocationId);
        foreach (var mission in Missions)
        {
            _ = _graph.GetLocation(mission.OriginId);
            _ = _graph.GetLocation(mission.DestinationId);
            if (mission.State == MissionState.InTransit)
                throw new ArgumentException("Initial in-transit missions are not supported by the simulator.");
        }
        foreach (var item in Infrastructure) _ = _graph.GetLocation(item.LocationId);
        foreach (var item in Events)
        {
            if (item.OccursAtHours > HorizonHours) throw new ArgumentException($"Event {item.Id} is outside the scenario horizon.");
            switch (item)
            {
                case RouteChangedEvent e: _ = _graph.GetRoute(e.RouteId); break;
                case ResourceChangedEvent e:
                    if (!locations.TryGetValue(e.LocationId, out var location))
                        throw new ArgumentException($"Unknown location {e.LocationId} in event {e.Id}.");
                    if (!location.Resources.ContainsKey(e.NewInventory.Type))
                        throw new ArgumentException($"Event {e.Id} changes an unmodeled resource at location {e.LocationId}.");
                    break;
                case PopulationChangedEvent e:
                    if (!locations.ContainsKey(e.LocationId)) throw new ArgumentException($"Unknown location {e.LocationId} in event {e.Id}.");
                    break;
                case ShipIncidentEvent e:
                    if (!Spacecraft.Any(x => x.Id == e.SpacecraftId)) throw new ArgumentException($"Unknown spacecraft {e.SpacecraftId} in event {e.Id}.");
                    break;
                case ColonyDiscoveredEvent e:
                    if (!locations.TryAdd(e.Colony.Id, e.Colony)) throw new ArgumentException($"Duplicate location {e.Colony.Id} in colony event.");
                    break;
                case MissionGeneratedEvent e:
                    if (!missionIds.Add(e.Mission.Id)) throw new ArgumentException($"Duplicate mission {e.Mission.Id} in mission event.");
                    if (!locations.ContainsKey(e.Mission.OriginId) || !locations.ContainsKey(e.Mission.DestinationId))
                        throw new ArgumentException($"Mission event {e.Id} references an unknown or not-yet-discovered location.");
                    break;
                default: throw new ArgumentException($"Unsupported dynamic event type {item.GetType().Name}.");
            }
        }
    }

    internal static GalaxyGraph CloneGraph(GalaxyGraph source)
    {
        var copy = new GalaxyGraph();
        foreach (var location in source.Locations.OrderBy(x => x.Id)) copy.AddLocation(location);
        foreach (var route in source.Routes.OrderBy(x => x.Id)) copy.AddRoute(route);
        return copy;
    }

    private static void Unique(IEnumerable<int> ids, string kind)
    {
        var seen = new HashSet<int>();
        foreach (var id in ids) if (!seen.Add(id)) throw new ArgumentException($"Duplicate {kind} ID {id}.");
    }
}
