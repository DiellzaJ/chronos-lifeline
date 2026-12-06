using System.Text.Json;
using System.Text.Json.Serialization;
using Chronos.Algorithms.Routing;
using Chronos.Algorithms.Scheduling;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Evaluation.Json;

namespace Chronos.Evaluation.Scenarios;

/// <summary>Full scenario format (version 1), deliberately separate from route-query JSON.</summary>
public static class ScenarioJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static byte[] Serialize(ScenarioSnapshot scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        return JsonSerializer.SerializeToUtf8Bytes(ToDocument(scenario), Options);
    }

    public static string SerializeText(ScenarioSnapshot scenario) => System.Text.Encoding.UTF8.GetString(Serialize(scenario));

    public static async Task SaveAsync(ScenarioSnapshot scenario, string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var bytes = Serialize(scenario);
        await File.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);
    }

    public static ScenarioSnapshot Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    public static ScenarioSnapshot Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        return Read(stream);
    }

    private static ScenarioSnapshot Read(Stream stream)
    {
        var doc = JsonSerializer.Deserialize<ScenarioDocument>(stream, Options)
            ?? throw new InvalidDataException("Scenario JSON has no document object.");
        if (doc.FormatVersion != 1) throw new InvalidDataException($"Unsupported scenario format version {doc.FormatVersion}; expected 1.");
        if (string.IsNullOrWhiteSpace(doc.Name) || !double.IsFinite(doc.HorizonHours) || doc.HorizonHours < 0 ||
            doc.Locations is null || doc.Locations.Count == 0 || doc.Routes is null || doc.Spacecraft is null ||
            doc.Missions is null || doc.Infrastructure is null || doc.Events is null || doc.Scheduling is null || doc.Scoring is null)
            throw new InvalidDataException("Scenario is missing required metadata, collections or configuration.");
        if (doc.Locations.Any(x => x is null) || doc.Routes.Any(x => x is null) || doc.Spacecraft.Any(x => x is null) ||
            doc.Missions.Any(x => x is null) || doc.Infrastructure.Any(x => x is null) || doc.Events.Any(x => x is null) ||
            doc.Scheduling.Objective is null)
            throw new InvalidDataException("Scenario contains a null entity or missing scheduling objective.");

        var graph = new GalaxyGraph();
        foreach (var item in doc.Locations)
        {
            if (item.Resources is null || item.Resources.Any(x => x is null)) throw new InvalidDataException($"Location {item.Id} has a missing or null resources entry.");
            graph.AddLocation(new Location(item.Id, item.Name, item.Kind, new(item.X, item.Y, item.Z), item.Population,
                item.TechnologyLevel, item.DefenseLevel, item.StrategicImportance,
                item.Resources.Select(ToInventory)));
        }
        foreach (var item in doc.Routes)
        {
            if (item.Metrics is null) throw new InvalidDataException($"Route {item.Id} is missing its metrics object.");
            graph.AddRoute(new Route(item.Id, item.OriginId, item.DestinationId, ToMetrics(item.Metrics), item.IsWormhole));
        }
        var ships = doc.Spacecraft.Select(item => new Spacecraft(item.Id, item.Name, item.LocationId,
            item.CargoCapacity, item.FuelCapacity, item.CurrentFuel, item.Speed, item.AvailableAtHours,
            item.Reliability, item.OperatingCostPerHour, item.Capabilities)).ToArray();
        var missions = doc.Missions.Select(ToMission).ToArray();
        if (doc.Infrastructure.Any(item => item.ProductionChanges is null || item.ProductionChanges.Any(x => x is null)))
            throw new InvalidDataException("An infrastructure option is missing its productionChanges array.");
        var infrastructure = doc.Infrastructure.Select(item => new Infrastructure(item.Id, item.Name, item.LocationId,
            item.Kind, item.ConstructionCost, item.ConstructionTimeHours, item.PopulationImpact,
            item.TechnologyImpact, item.StrategicValue,
            item.ProductionChanges.ToDictionary(effect => effect.Type, effect => effect.ChangePerHour))).ToArray();
        var events = doc.Events.Select(ToEvent).ToArray();
        var objective = new RouteObjective(doc.Scheduling.Objective.DistanceWeight, doc.Scheduling.Objective.TimeWeight,
            doc.Scheduling.Objective.FuelWeight, doc.Scheduling.Objective.RiskWeight,
            doc.Scheduling.Objective.DistanceScale, doc.Scheduling.Objective.TimeScaleHours,
            doc.Scheduling.Objective.FuelScale, doc.Scheduling.Objective.RiskScale);
        var routeSearch = new RouteSearchOptions(doc.Scheduling.MaxLabelsPerVertex, doc.Scheduling.MaxGeneratedLabels,
            doc.Scheduling.MaxExpandedLabels, doc.Scheduling.MaxRoutes, doc.Scheduling.UseDominance, doc.Scheduling.UseAStar);
        var scheduling = new MissionSchedulingOptions(objective, routeSearch,
            doc.Scheduling.MinimumReliability, doc.Scheduling.MaxImprovementAttempts);
        var scoring = new SimulationScoringPolicy(doc.Scoring.PopulationWeight, doc.Scoring.ResourceSecurityWeight,
            doc.Scoring.MissionCompletionWeight, doc.Scoring.ReliabilityWeight);
        return new ScenarioSnapshot(doc.Name, doc.Seed, graph, ships, missions, infrastructure, events,
            doc.HorizonHours, scheduling, scoring);
    }

    private static ScenarioDocument ToDocument(ScenarioSnapshot scenario) => new()
    {
        FormatVersion = 1,
        Name = scenario.Name,
        Seed = scenario.Seed,
        HorizonHours = scenario.HorizonHours,
        Locations = scenario.Locations.Select(location => new LocationDto
        {
            Id = location.Id, Name = location.Name, Kind = location.Kind,
            X = location.Position.X, Y = location.Position.Y, Z = location.Position.Z,
            Population = location.Population, TechnologyLevel = location.TechnologyLevel,
            DefenseLevel = location.DefenseLevel, StrategicImportance = location.StrategicImportance,
            Resources = location.Resources.Values.OrderBy(x => x.Type).Select(FromInventory).ToList()
        }).ToList(),
        Routes = scenario.Routes.Select(route => new RouteDto
        { Id = route.Id, OriginId = route.OriginId, DestinationId = route.DestinationId,
            IsWormhole = route.IsWormhole, Metrics = FromMetrics(route.Metrics) }).ToList(),
        Spacecraft = scenario.Spacecraft.Select(ship => new SpacecraftDto
        { Id = ship.Id, Name = ship.Name, LocationId = ship.LocationId, CargoCapacity = ship.CargoCapacity,
            FuelCapacity = ship.FuelCapacity, CurrentFuel = ship.CurrentFuel, Speed = ship.Speed,
            AvailableAtHours = ship.AvailableAtHours, Reliability = ship.Reliability,
            OperatingCostPerHour = ship.OperatingCostPerHour, Capabilities = ship.Capabilities }).ToList(),
        Missions = scenario.Missions.Select(FromMission).ToList(),
        Infrastructure = scenario.Infrastructure.Select(item => new InfrastructureDto
        { Id = item.Id, Name = item.Name, LocationId = item.LocationId, Kind = item.Kind,
            ConstructionCost = item.ConstructionCost, ConstructionTimeHours = item.ConstructionTimeHours,
            PopulationImpact = item.PopulationImpact, TechnologyImpact = item.TechnologyImpact,
            StrategicValue = item.StrategicValue, ProductionChanges = item.ProductionChangePerHour
                .OrderBy(x => x.Key).Select(x => new ProductionChangeDto { Type = x.Key, ChangePerHour = x.Value }).ToList() }).ToList(),
        Events = scenario.Events.Select(FromEvent).ToList(),
        Scheduling = new SchedulingDto
        {
            Objective = new ObjectiveDto { DistanceWeight = scenario.Scheduling.Objective.DistanceWeight,
                TimeWeight = scenario.Scheduling.Objective.TimeWeight, FuelWeight = scenario.Scheduling.Objective.FuelWeight,
                RiskWeight = scenario.Scheduling.Objective.RiskWeight, DistanceScale = scenario.Scheduling.Objective.DistanceScale,
                TimeScaleHours = scenario.Scheduling.Objective.TimeScaleHours, FuelScale = scenario.Scheduling.Objective.FuelScale,
                RiskScale = scenario.Scheduling.Objective.RiskScale },
            MinimumReliability = scenario.Scheduling.MinimumReliability,
            MaxImprovementAttempts = scenario.Scheduling.MaxImprovementAttempts,
            MaxLabelsPerVertex = scenario.Scheduling.RouteSearch.MaxLabelsPerVertex,
            MaxGeneratedLabels = scenario.Scheduling.RouteSearch.MaxGeneratedLabels,
            MaxExpandedLabels = scenario.Scheduling.RouteSearch.MaxExpandedLabels,
            MaxRoutes = scenario.Scheduling.RouteSearch.MaxRoutes,
            UseDominance = scenario.Scheduling.RouteSearch.UseDominance, UseAStar = scenario.Scheduling.RouteSearch.UseAStar
        },
        Scoring = new ScoringDto { PopulationWeight = scenario.Scoring.PopulationWeight,
            ResourceSecurityWeight = scenario.Scoring.ResourceSecurityWeight,
            MissionCompletionWeight = scenario.Scoring.MissionCompletionWeight,
            ReliabilityWeight = scenario.Scoring.ReliabilityWeight }
    };

    private static ResourceInventory ToInventory(ResourceDto x) => new(x.Type, x.Stock, x.StorageCapacity,
        x.ProductionPerHour, x.ConsumptionPerHour, x.Importance, x.IsAvailable);
    private static ResourceDto FromInventory(ResourceInventory x) => new() { Type = x.Type, Stock = x.Stock,
        StorageCapacity = x.StorageCapacity, ProductionPerHour = x.ProductionPerHour,
        ConsumptionPerHour = x.ConsumptionPerHour, Importance = x.Importance, IsAvailable = x.IsAvailable };
    private static RouteMetrics ToMetrics(RouteMetricsDto x) => new(x.Distance, x.TravelTimeHours,
        x.FuelConsumption, x.Risk, x.MaximumCapacity, x.Reliability, x.IsAvailable);
    private static RouteMetricsDto FromMetrics(RouteMetrics x) => new() { Distance = x.Distance,
        TravelTimeHours = x.TravelTimeHours, FuelConsumption = x.FuelConsumption, Risk = x.Risk,
        MaximumCapacity = x.MaximumCapacity, Reliability = x.Reliability, IsAvailable = x.IsAvailable };
    private static Mission ToMission(MissionDto x) => new(x.Id, x.OriginId, x.DestinationId, x.CargoType,
        x.CargoAmount, x.DeadlineHours, x.Priority, x.Importance, x.RequiredCapabilities, x.State);
    private static MissionDto FromMission(Mission x) => new() { Id = x.Id, OriginId = x.OriginId,
        DestinationId = x.DestinationId, CargoType = x.CargoType, CargoAmount = x.CargoAmount,
        DeadlineHours = x.DeadlineHours, Priority = x.Priority, Importance = x.Importance,
        RequiredCapabilities = x.RequiredCapabilities, State = x.State };

    private static DynamicEvent ToEvent(EventDto x) => x.Type switch
    {
        "routeChanged" when x.NewMetrics is not null => new RouteChangedEvent(x.Id, x.OccursAtHours, x.Severity,
            x.RouteId, x.Reason, ToMetrics(x.NewMetrics)),
        "shipIncident" => new ShipIncidentEvent(x.Id, x.OccursAtHours, x.Severity, x.SpacecraftId, x.Incident),
        "resourceChanged" when x.NewInventory is not null => new ResourceChangedEvent(x.Id, x.OccursAtHours,
            x.Severity, x.LocationId, ToInventory(x.NewInventory)),
        "populationChanged" => new PopulationChangedEvent(x.Id, x.OccursAtHours, x.Severity, x.LocationId, x.NewPopulation),
        "colonyDiscovered" when x.Colony is not null => new ColonyDiscoveredEvent(x.Id, x.OccursAtHours,
            x.Severity, ToLocation(x.Colony)),
        "missionGenerated" when x.Mission is not null => new MissionGeneratedEvent(x.Id, x.OccursAtHours,
            x.Severity, ToMission(x.Mission)),
        "routeChanged" or "resourceChanged" or "colonyDiscovered" or "missionGenerated" =>
            throw new InvalidDataException($"Event '{x.Type}' is missing its typed payload."),
        _ => throw new InvalidDataException($"Unknown dynamic event type '{x.Type}'.")
    };

    private static EventDto FromEvent(DynamicEvent value)
    {
        var x = new EventDto { Id = value.Id, OccursAtHours = value.OccursAtHours, Severity = value.Severity };
        switch (value)
        {
            case RouteChangedEvent e: x.Type = "routeChanged"; x.RouteId = e.RouteId; x.Reason = e.Reason; x.NewMetrics = FromMetrics(e.NewMetrics); break;
            case ShipIncidentEvent e: x.Type = "shipIncident"; x.SpacecraftId = e.SpacecraftId; x.Incident = e.Incident; break;
            case ResourceChangedEvent e: x.Type = "resourceChanged"; x.LocationId = e.LocationId; x.NewInventory = FromInventory(e.NewInventory); break;
            case PopulationChangedEvent e: x.Type = "populationChanged"; x.LocationId = e.LocationId; x.NewPopulation = e.NewPopulation; break;
            case ColonyDiscoveredEvent e: x.Type = "colonyDiscovered"; x.Colony = FromLocation(e.Colony); break;
            case MissionGeneratedEvent e: x.Type = "missionGenerated"; x.Mission = FromMission(e.Mission); break;
            default: throw new InvalidDataException($"Unsupported dynamic event type {value.GetType().Name}.");
        }
        return x;
    }

    private static Location ToLocation(LocationDto x) => new(x.Id, x.Name, x.Kind, new(x.X, x.Y, x.Z), x.Population,
        x.TechnologyLevel, x.DefenseLevel, x.StrategicImportance, x.Resources.Select(ToInventory));
    private static LocationDto FromLocation(Location x) => new() { Id = x.Id, Name = x.Name, Kind = x.Kind,
        X = x.Position.X, Y = x.Position.Y, Z = x.Position.Z, Population = x.Population,
        TechnologyLevel = x.TechnologyLevel, DefenseLevel = x.DefenseLevel,
        StrategicImportance = x.StrategicImportance, Resources = x.Resources.Values.OrderBy(i => i.Type).Select(FromInventory).ToList() };

    public static ScenarioSnapshot ImportRouteDataset(LoadedRouteDataset source, string name = "Imported route dataset",
        double horizonHours = 168)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new ScenarioSnapshot(name, source.Seed, source.Graph, source.Spacecraft, source.Missions,
            Array.Empty<Infrastructure>(), Array.Empty<DynamicEvent>(), horizonHours);
    }

    public sealed class ScenarioDocument
    {
        public int FormatVersion { get; set; }
        public string Name { get; set; } = "";
        public int? Seed { get; set; }
        public double HorizonHours { get; set; }
        public List<LocationDto>? Locations { get; set; }
        public List<RouteDto>? Routes { get; set; }
        public List<SpacecraftDto>? Spacecraft { get; set; }
        public List<MissionDto>? Missions { get; set; }
        public List<InfrastructureDto>? Infrastructure { get; set; }
        public List<EventDto>? Events { get; set; }
        public SchedulingDto? Scheduling { get; set; }
        public ScoringDto? Scoring { get; set; }
    }
    public sealed class LocationDto { public int Id { get; set; } public string Name { get; set; } = ""; public LocationKind Kind { get; set; } public double X { get; set; } public double Y { get; set; } public double Z { get; set; } public long Population { get; set; } public int TechnologyLevel { get; set; } public double DefenseLevel { get; set; } public double StrategicImportance { get; set; } public List<ResourceDto> Resources { get; set; } = []; }
    public sealed class ResourceDto { public ResourceType Type { get; set; } public double Stock { get; set; } public double StorageCapacity { get; set; } public double ProductionPerHour { get; set; } public double ConsumptionPerHour { get; set; } public double Importance { get; set; } = 1; public bool IsAvailable { get; set; } = true; }
    public sealed class RouteDto { public int Id { get; set; } public int OriginId { get; set; } public int DestinationId { get; set; } public bool IsWormhole { get; set; } public RouteMetricsDto Metrics { get; set; } = new(); }
    public sealed class RouteMetricsDto { public double Distance { get; set; } public double TravelTimeHours { get; set; } public double FuelConsumption { get; set; } public double Risk { get; set; } public double MaximumCapacity { get; set; } public double Reliability { get; set; } = 1; public bool IsAvailable { get; set; } = true; }
    public sealed class SpacecraftDto { public int Id { get; set; } public string Name { get; set; } = ""; public int LocationId { get; set; } public double CargoCapacity { get; set; } public double FuelCapacity { get; set; } public double CurrentFuel { get; set; } public double Speed { get; set; } = 1; public double AvailableAtHours { get; set; } public double Reliability { get; set; } = 1; public double OperatingCostPerHour { get; set; } public ShipCapabilities Capabilities { get; set; } }
    public sealed class MissionDto { public int Id { get; set; } public int OriginId { get; set; } public int DestinationId { get; set; } public ResourceType CargoType { get; set; } public double CargoAmount { get; set; } public double DeadlineHours { get; set; } public int Priority { get; set; } public double Importance { get; set; } public ShipCapabilities RequiredCapabilities { get; set; } public MissionState State { get; set; } }
    public sealed class InfrastructureDto { public int Id { get; set; } public string Name { get; set; } = ""; public int LocationId { get; set; } public InfrastructureKind Kind { get; set; } public double ConstructionCost { get; set; } public double ConstructionTimeHours { get; set; } public double PopulationImpact { get; set; } public double TechnologyImpact { get; set; } public double StrategicValue { get; set; } public List<ProductionChangeDto> ProductionChanges { get; set; } = []; }
    public sealed class ProductionChangeDto { public ResourceType Type { get; set; } public double ChangePerHour { get; set; } }
    public sealed class EventDto { public string Type { get; set; } = ""; public int Id { get; set; } public double OccursAtHours { get; set; } public double Severity { get; set; } public int RouteId { get; set; } public RouteChangeReason Reason { get; set; } public RouteMetricsDto? NewMetrics { get; set; } public int SpacecraftId { get; set; } public ShipIncident Incident { get; set; } public int LocationId { get; set; } public ResourceDto? NewInventory { get; set; } public long NewPopulation { get; set; } public LocationDto? Colony { get; set; } public MissionDto? Mission { get; set; } }
    public sealed class SchedulingDto { public ObjectiveDto Objective { get; set; } = new(); public double MinimumReliability { get; set; } public int MaxImprovementAttempts { get; set; } = 64; public int MaxLabelsPerVertex { get; set; } = 16; public int MaxGeneratedLabels { get; set; } = 100000; public int MaxExpandedLabels { get; set; } = 50000; public int MaxRoutes { get; set; } = 8; public bool UseDominance { get; set; } = true; public bool UseAStar { get; set; } = true; }
    public sealed class ObjectiveDto { public double DistanceWeight { get; set; } public double TimeWeight { get; set; } = 1; public double FuelWeight { get; set; } public double RiskWeight { get; set; } public double DistanceScale { get; set; } = 1; public double TimeScaleHours { get; set; } = 1; public double FuelScale { get; set; } = 1; public double RiskScale { get; set; } = 1; }
    public sealed class ScoringDto { public double PopulationWeight { get; set; } = 0.3; public double ResourceSecurityWeight { get; set; } = 0.3; public double MissionCompletionWeight { get; set; } = 0.3; public double ReliabilityWeight { get; set; } = 0.1; }
}
