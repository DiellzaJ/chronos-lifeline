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

    internal bool ContentEquals(ScenarioSnapshot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Name == other.Name && Seed == other.Seed && HorizonHours == other.HorizonHours &&
            SameScheduling(Scheduling, other.Scheduling) && SameScoring(Scoring, other.Scoring) &&
            SameSequence(_locations, other._locations, SameLocation) &&
            SameSequence(_routes, other._routes, SameRoute) &&
            SameSequence(Spacecraft, other.Spacecraft, SameSpacecraft) &&
            SameSequence(Missions, other.Missions, SameMission) &&
            SameSequence(Infrastructure, other.Infrastructure, SameInfrastructure) &&
            SameSequence(Events, other.Events, SameEvent);
    }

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

    private static bool SameSequence<T>(IReadOnlyList<T> left, IReadOnlyList<T> right, Func<T, T, bool> equal)
    {
        if (left.Count != right.Count) return false;
        for (var i = 0; i < left.Count; i++) if (!equal(left[i], right[i])) return false;
        return true;
    }

    private static bool SameLocation(Location a, Location b) => a.Id == b.Id && a.Name == b.Name && a.Kind == b.Kind &&
        a.Position == b.Position && a.Population == b.Population && a.TechnologyLevel == b.TechnologyLevel &&
        a.DefenseLevel == b.DefenseLevel && a.StrategicImportance == b.StrategicImportance &&
        a.Resources.Count == b.Resources.Count && a.Resources.All(x => b.Resources.TryGetValue(x.Key, out var value) && SameInventory(x.Value, value));

    private static bool SameInventory(ResourceInventory a, ResourceInventory b) => a.Type == b.Type && a.Stock == b.Stock &&
        a.StorageCapacity == b.StorageCapacity && a.ProductionPerHour == b.ProductionPerHour &&
        a.ConsumptionPerHour == b.ConsumptionPerHour && a.Importance == b.Importance && a.IsAvailable == b.IsAvailable;

    private static bool SameRoute(Route a, Route b) => a.Id == b.Id && a.OriginId == b.OriginId &&
        a.DestinationId == b.DestinationId && a.IsWormhole == b.IsWormhole && SameMetrics(a.Metrics, b.Metrics);

    private static bool SameMetrics(RouteMetrics a, RouteMetrics b) => a.Distance == b.Distance &&
        a.TravelTimeHours == b.TravelTimeHours && a.FuelConsumption == b.FuelConsumption && a.Risk == b.Risk &&
        a.MaximumCapacity == b.MaximumCapacity && a.Reliability == b.Reliability && a.IsAvailable == b.IsAvailable;

    private static bool SameSpacecraft(Spacecraft a, Spacecraft b) => a.Id == b.Id && a.Name == b.Name &&
        a.LocationId == b.LocationId && a.CargoCapacity == b.CargoCapacity && a.FuelCapacity == b.FuelCapacity &&
        a.CurrentFuel == b.CurrentFuel && a.Speed == b.Speed && a.AvailableAtHours == b.AvailableAtHours &&
        a.Reliability == b.Reliability && a.OperatingCostPerHour == b.OperatingCostPerHour && a.Capabilities == b.Capabilities;

    private static bool SameMission(Mission a, Mission b) => a.Id == b.Id && a.OriginId == b.OriginId &&
        a.DestinationId == b.DestinationId && a.CargoType == b.CargoType && a.CargoAmount == b.CargoAmount &&
        a.DeadlineHours == b.DeadlineHours && a.Priority == b.Priority && a.Importance == b.Importance &&
        a.RequiredCapabilities == b.RequiredCapabilities && a.State == b.State;

    private static bool SameInfrastructure(Infrastructure a, Infrastructure b) => a.Id == b.Id && a.Name == b.Name &&
        a.LocationId == b.LocationId && a.Kind == b.Kind && a.ConstructionCost == b.ConstructionCost &&
        a.ConstructionTimeHours == b.ConstructionTimeHours && a.PopulationImpact == b.PopulationImpact &&
        a.TechnologyImpact == b.TechnologyImpact && a.StrategicValue == b.StrategicValue &&
        a.ProductionChangePerHour.Count == b.ProductionChangePerHour.Count &&
        a.ProductionChangePerHour.All(x => b.ProductionChangePerHour.TryGetValue(x.Key, out var value) && x.Value == value);

    private static bool SameEvent(DynamicEvent a, DynamicEvent b)
    {
        if (a.GetType() != b.GetType() || a.Id != b.Id || a.OccursAtHours != b.OccursAtHours || a.Severity != b.Severity)
            return false;
        return (a, b) switch
        {
            (RouteChangedEvent x, RouteChangedEvent y) => x.RouteId == y.RouteId && x.Reason == y.Reason && SameMetrics(x.NewMetrics, y.NewMetrics),
            (ShipIncidentEvent x, ShipIncidentEvent y) => x.SpacecraftId == y.SpacecraftId && x.Incident == y.Incident,
            (ResourceChangedEvent x, ResourceChangedEvent y) => x.LocationId == y.LocationId && SameInventory(x.NewInventory, y.NewInventory),
            (PopulationChangedEvent x, PopulationChangedEvent y) => x.LocationId == y.LocationId && x.NewPopulation == y.NewPopulation,
            (ColonyDiscoveredEvent x, ColonyDiscoveredEvent y) => SameLocation(x.Colony, y.Colony),
            (MissionGeneratedEvent x, MissionGeneratedEvent y) => SameMission(x.Mission, y.Mission),
            _ => false
        };
    }

    private static bool SameScheduling(MissionSchedulingOptions a, MissionSchedulingOptions b)
    {
        var x = a.Objective; var y = b.Objective;
        var p = a.RouteSearch; var q = b.RouteSearch;
        return x.DistanceWeight == y.DistanceWeight && x.TimeWeight == y.TimeWeight && x.FuelWeight == y.FuelWeight &&
            x.RiskWeight == y.RiskWeight && x.DistanceScale == y.DistanceScale && x.TimeScaleHours == y.TimeScaleHours &&
            x.FuelScale == y.FuelScale && x.RiskScale == y.RiskScale && a.MinimumReliability == b.MinimumReliability &&
            a.MaxImprovementAttempts == b.MaxImprovementAttempts && p.MaxLabelsPerVertex == q.MaxLabelsPerVertex &&
            p.MaxGeneratedLabels == q.MaxGeneratedLabels && p.MaxExpandedLabels == q.MaxExpandedLabels &&
            p.MaxRoutes == q.MaxRoutes && p.UseDominance == q.UseDominance && p.UseAStar == q.UseAStar;
    }

    private static bool SameScoring(SimulationScoringPolicy a, SimulationScoringPolicy b) =>
        a.PopulationWeight == b.PopulationWeight && a.ResourceSecurityWeight == b.ResourceSecurityWeight &&
        a.MissionCompletionWeight == b.MissionCompletionWeight && a.ReliabilityWeight == b.ReliabilityWeight;
}
