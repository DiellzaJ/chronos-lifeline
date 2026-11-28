using System.Text.Json;
using System.Text.Json.Serialization;
using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Evaluation.Datasets;

namespace Chronos.Evaluation.Json;

public sealed class RouteDatasetDocument
{
    public int FormatVersion { get; init; } = 1;
    public string? Tier { get; init; }
    public string? Scenario { get; init; }
    public int Seed { get; init; }
    public RouteQueryDocument Query { get; init; } = new();
    public List<LocationDocument> Locations { get; init; } = [];
    public List<RouteDocument> Routes { get; init; } = [];
    public List<SpacecraftDocument> Spacecraft { get; init; } = [];
    public List<MissionDocument> Missions { get; init; } = [];
}

public sealed class RouteQueryDocument
{
    public int OriginId { get; init; } = 1;
    public int DestinationId { get; init; }
    public RouteMetric Metric { get; init; } = RouteMetric.Distance;
}

public sealed class LocationDocument
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public LocationKind Kind { get; init; } = LocationKind.Planet;
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public long Population { get; init; }
    public int TechnologyLevel { get; init; }
    public double DefenseLevel { get; init; }
    public double StrategicImportance { get; init; }
    public List<ResourceDocument> Resources { get; init; } = [];
}

public sealed class ResourceDocument
{
    public ResourceType Type { get; init; }
    public double Stock { get; init; }
    public double StorageCapacity { get; init; }
    public double ProductionPerHour { get; init; }
    public double ConsumptionPerHour { get; init; }
    public double Importance { get; init; } = 1;
    public bool IsAvailable { get; init; } = true;
}

public sealed class RouteDocument
{
    public int Id { get; init; }
    public int OriginId { get; init; }
    public int DestinationId { get; init; }
    public bool IsWormhole { get; init; }
    public double Distance { get; init; }
    public double TravelTimeHours { get; init; }
    public double FuelConsumption { get; init; }
    public double Risk { get; init; }
    public double MaximumCapacity { get; init; }
    public double Reliability { get; init; } = 1;
    public bool IsAvailable { get; init; } = true;
}

public sealed class SpacecraftDocument
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int LocationId { get; init; }
    public double CargoCapacity { get; init; }
    public double FuelCapacity { get; init; }
    public double CurrentFuel { get; init; }
    public double Speed { get; init; } = 1;
    public double AvailableAtHours { get; init; }
    public double Reliability { get; init; } = 1;
    public double OperatingCostPerHour { get; init; }
    public ShipCapabilities Capabilities { get; init; }
}

public sealed class MissionDocument
{
    public int Id { get; init; }
    public int OriginId { get; init; }
    public int DestinationId { get; init; }
    public ResourceType CargoType { get; init; }
    public double CargoAmount { get; init; }
    public double DeadlineHours { get; init; }
    public int Priority { get; init; }
    public double Importance { get; init; }
    public ShipCapabilities RequiredCapabilities { get; init; }
    public MissionState State { get; init; } = MissionState.Pending;
}

public sealed record LoadedRouteDataset(string? Tier, int Seed, RouteQueryDocument Query, GalaxyGraph Graph,
    IReadOnlyList<Spacecraft> Spacecraft, IReadOnlyList<Mission> Missions);

/// <summary>Versioned JSON input/output for hidden-data route evaluation.</summary>
public static class RouteDatasetJson
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    public static LoadedRouteDataset Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = File.OpenRead(path);
        var document = JsonSerializer.Deserialize<RouteDatasetDocument>(stream, Options)
            ?? throw new InvalidDataException("The JSON file contains no dataset object.");
        if (document.FormatVersion != 1) throw new InvalidDataException($"Unsupported dataset format version {document.FormatVersion}.");
        if (document.Locations.Count == 0) throw new InvalidDataException("A dataset must contain at least one location.");
        var graph = new GalaxyGraph();
        foreach (var item in document.Locations)
        {
            var resources = item.Resources.Select(resource => new ResourceInventory(resource.Type,
                resource.Stock, resource.StorageCapacity, resource.ProductionPerHour,
                resource.ConsumptionPerHour, resource.Importance, resource.IsAvailable));
            graph.AddLocation(new Location(item.Id, item.Name, item.Kind,
                new Coordinates(item.X, item.Y, item.Z), item.Population, item.TechnologyLevel,
                item.DefenseLevel, item.StrategicImportance, resources));
        }
        foreach (var item in document.Routes)
            graph.AddRoute(new Route(item.Id, item.OriginId, item.DestinationId,
                new RouteMetrics(item.Distance, item.TravelTimeHours, item.FuelConsumption,
                    item.Risk, item.MaximumCapacity, item.Reliability, item.IsAvailable), item.IsWormhole));
        if (document.Query.DestinationId == 0)
            throw new InvalidDataException("query.destinationId is required and must be positive.");
        _ = graph.GetLocation(document.Query.OriginId);
        _ = graph.GetLocation(document.Query.DestinationId);
        var spacecraft = document.Spacecraft.Select(item => new Spacecraft(item.Id, item.Name,
            item.LocationId, item.CargoCapacity, item.FuelCapacity, item.CurrentFuel, item.Speed,
            item.AvailableAtHours, item.Reliability, item.OperatingCostPerHour, item.Capabilities)).ToArray();
        var missions = document.Missions.Select(item => new Mission(item.Id, item.OriginId,
            item.DestinationId, item.CargoType, item.CargoAmount, item.DeadlineHours,
            item.Priority, item.Importance, item.RequiredCapabilities, item.State)).ToArray();
        var loaded = new LoadedRouteDataset(document.Tier, document.Seed, document.Query,
            graph, Array.AsReadOnly(spacecraft), Array.AsReadOnly(missions));
        document.Locations.Clear();
        document.Routes.Clear();
        document.Spacecraft.Clear();
        document.Missions.Clear();
        return loaded;
    }

    public static async Task SaveAsync(GeneratedGalaxyDataset dataset, string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await using var stream = File.Create(path);
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteNumber("formatVersion", 1);
        writer.WriteString("tier", dataset.Tier.Name);
        writer.WriteString("scenario", dataset.Shape.ToString());
        writer.WriteNumber("seed", dataset.Seed);
        writer.WriteStartObject("query");
        writer.WriteNumber("originId", 1);
        writer.WriteNumber("destinationId", dataset.Tier.LocationCount);
        writer.WriteString("metric", RouteMetric.Distance.ToString());
        writer.WriteEndObject();

        writer.WriteStartArray("locations");
        foreach (var item in dataset.Graph.Locations)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", item.Id);
            writer.WriteString("name", item.Name);
            writer.WriteString("kind", item.Kind.ToString());
            writer.WriteNumber("x", item.Position.X);
            writer.WriteNumber("y", item.Position.Y);
            writer.WriteNumber("z", item.Position.Z);
            writer.WriteNumber("population", item.Population);
            writer.WriteNumber("technologyLevel", item.TechnologyLevel);
            writer.WriteNumber("defenseLevel", item.DefenseLevel);
            writer.WriteNumber("strategicImportance", item.StrategicImportance);
            writer.WriteStartArray("resources");
            foreach (var resource in item.Resources.Values.OrderBy(resource => resource.Type))
            {
                writer.WriteStartObject();
                writer.WriteString("type", resource.Type.ToString());
                writer.WriteNumber("stock", resource.Stock);
                writer.WriteNumber("storageCapacity", resource.StorageCapacity);
                writer.WriteNumber("productionPerHour", resource.ProductionPerHour);
                writer.WriteNumber("consumptionPerHour", resource.ConsumptionPerHour);
                writer.WriteNumber("importance", resource.Importance);
                writer.WriteBoolean("isAvailable", resource.IsAvailable);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WriteStartArray("routes");
        foreach (var item in dataset.Graph.Routes)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", item.Id);
            writer.WriteNumber("originId", item.OriginId);
            writer.WriteNumber("destinationId", item.DestinationId);
            writer.WriteBoolean("isWormhole", item.IsWormhole);
            writer.WriteNumber("distance", item.Metrics.Distance);
            writer.WriteNumber("travelTimeHours", item.Metrics.TravelTimeHours);
            writer.WriteNumber("fuelConsumption", item.Metrics.FuelConsumption);
            writer.WriteNumber("risk", item.Metrics.Risk);
            writer.WriteNumber("maximumCapacity", item.Metrics.MaximumCapacity);
            writer.WriteNumber("reliability", item.Metrics.Reliability);
            writer.WriteBoolean("isAvailable", item.Metrics.IsAvailable);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WriteStartArray("spacecraft");
        foreach (var item in dataset.Spacecraft)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", item.Id);
            writer.WriteString("name", item.Name);
            writer.WriteNumber("locationId", item.LocationId);
            writer.WriteNumber("cargoCapacity", item.CargoCapacity);
            writer.WriteNumber("fuelCapacity", item.FuelCapacity);
            writer.WriteNumber("currentFuel", item.CurrentFuel);
            writer.WriteNumber("speed", item.Speed);
            writer.WriteNumber("availableAtHours", item.AvailableAtHours);
            writer.WriteNumber("reliability", item.Reliability);
            writer.WriteNumber("operatingCostPerHour", item.OperatingCostPerHour);
            writer.WriteString("capabilities", item.Capabilities.ToString());
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WriteStartArray("missions");
        foreach (var item in dataset.Missions)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", item.Id);
            writer.WriteNumber("originId", item.OriginId);
            writer.WriteNumber("destinationId", item.DestinationId);
            writer.WriteString("cargoType", item.CargoType.ToString());
            writer.WriteNumber("cargoAmount", item.CargoAmount);
            writer.WriteNumber("deadlineHours", item.DeadlineHours);
            writer.WriteNumber("priority", item.Priority);
            writer.WriteNumber("importance", item.Importance);
            writer.WriteString("requiredCapabilities", item.RequiredCapabilities.ToString());
            writer.WriteString("state", item.State.ToString());
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
        await writer.FlushAsync(cancellationToken);
    }

    public static object ToMachineResult(string algorithm, LoadedRouteDataset input,
        RouteSearchResult result) => new
    {
        formatVersion = 1,
        algorithm,
        tier = input.Tier,
        seed = input.Seed,
        input = new { locations = input.Graph.LocationCount, routes = input.Graph.RouteCount,
            spacecraft = input.Spacecraft.Count, missions = input.Missions.Count },
        query = new { input.Query.OriginId, input.Query.DestinationId,
            metric = input.Query.Metric.ToString() },
        reachable = result.IsReachable,
        cost = result.TotalCost,
        result.LocationIds,
        result.RouteIds,
        graphRevision = result.GraphRevision,
        telemetry = new { result.Statistics.NodesSettled, result.Statistics.EdgesExamined,
            result.Statistics.RelaxationAttempts, elapsedMilliseconds = result.Statistics.Elapsed.TotalMilliseconds,
            heuristic = result.Heuristic.ToString(), result.HeuristicVerticesChecked,
            result.HeuristicEdgesChecked }
    };

    public static JsonSerializerOptions SerializerOptions => Options;

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true, WriteIndented = true };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
