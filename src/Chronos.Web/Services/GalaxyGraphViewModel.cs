using Chronos.Evaluation.Scenarios;

namespace Chronos.Web.Services;

public sealed record GraphNode(int Id, string Label, string Kind, long Population,
    int Technology, double Defense, double Importance);
public sealed record GraphEdge(int Id, int Source, int Target, bool Available, double Distance,
    double TimeHours, double Fuel, double Risk, double Reliability, double Capacity, bool Wormhole);
public sealed record GalaxyGraphViewModel(IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges,
    int TotalLocations, int TotalRoutes, bool IsTruncated);

/// <summary>Stable-ID bounded projection for a browser renderer; algorithms always use the full snapshot.</summary>
public static class GalaxyGraphProjection
{
    public const int DefaultNodeLimit = 300;
    public const int DefaultEdgeLimit = 1500;
    public static GalaxyGraphViewModel Create(ScenarioSnapshot snapshot, int nodeLimit = DefaultNodeLimit,
        int edgeLimit = DefaultEdgeLimit)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(nodeLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(edgeLimit);
        var locations = snapshot.Locations.OrderBy(x => x.Id).Take(nodeLimit).ToArray();
        var ids = locations.Select(x => x.Id).ToHashSet();
        var routes = snapshot.Routes.Where(x => ids.Contains(x.OriginId) && ids.Contains(x.DestinationId))
            .OrderBy(x => x.Id).Take(edgeLimit).ToArray();
        var nodes = locations.Select(x => new GraphNode(x.Id, x.Name, x.Kind.ToString(), x.Population,
            x.TechnologyLevel, x.DefenseLevel, x.StrategicImportance)).ToArray();
        var edges = routes.Select(x => new GraphEdge(x.Id, x.OriginId, x.DestinationId, x.Metrics.IsAvailable,
            x.Metrics.Distance, x.Metrics.TravelTimeHours, x.Metrics.FuelConsumption, x.Metrics.Risk,
            x.Metrics.Reliability, x.Metrics.MaximumCapacity, x.IsWormhole)).ToArray();
        return new(nodes, edges, snapshot.LocationCount, snapshot.RouteCount,
            nodes.Length < snapshot.LocationCount || edges.Length < snapshot.RouteCount);
    }
}
