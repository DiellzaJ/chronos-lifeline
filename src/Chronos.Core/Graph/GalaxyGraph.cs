using Chronos.Core.Domain;

namespace Chronos.Core.Graph;

/// <summary>Directed multigraph with sparse stable IDs. Mutations must be serialized by the caller.</summary>
public sealed class GalaxyGraph
{
    private sealed class Vertex(Location location)
    {
        public Location Location { get; } = location;
        public List<int>? OutgoingRouteIds { get; set; }
    }

    private readonly Dictionary<int, Vertex> vertices = [];
    private readonly Dictionary<int, Route> routes = [];

    public int LocationCount => vertices.Count;
    public int RouteCount => routes.Count;
    public long Revision { get; private set; }
    public IEnumerable<Location> Locations => vertices.Values.Select(vertex => vertex.Location);
    public IEnumerable<Route> Routes => routes.Values;

    public void AddLocation(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (!vertices.TryAdd(location.Id, new Vertex(location)))
            throw new ArgumentException("Duplicate location ID.", nameof(location));
        Revision++;
    }

    public void AddRoute(Route route)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (routes.ContainsKey(route.Id)) throw new ArgumentException("Duplicate route ID.", nameof(route));
        var origin = GetVertex(route.OriginId);
        _ = GetVertex(route.DestinationId);
        routes.Add(route.Id, route);
        (origin.OutgoingRouteIds ??= []).Add(route.Id);
        Revision++;
    }

    public Location GetLocation(int id) => GetVertex(id).Location;

    /// <summary>Replaces a location snapshot without changing its stable ID.</summary>
    public void UpdateLocation(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);
        var old = GetVertex(location.Id);
        vertices[location.Id] = new Vertex(location) { OutgoingRouteIds = old.OutgoingRouteIds };
        Revision++;
    }

    public Route GetRoute(int id)
    {
        Guard.Id(id, nameof(id));
        return routes.TryGetValue(id, out var route) ? route : throw new KeyNotFoundException($"Unknown route {id}.");
    }

    /// <summary>Includes unavailable routes. Resolves current metrics, in insertion order.</summary>
    public IEnumerable<Route> GetOutgoingRoutes(int locationId)
    {
        var vertex = GetVertex(locationId);
        return Enumerate(vertex);
    }

    public void UpdateRouteMetrics(int routeId, RouteMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        var old = GetRoute(routeId);
        routes[routeId] = new Route(old.Id, old.OriginId, old.DestinationId, metrics, old.IsWormhole);
        Revision++;
    }

    public void SetRouteAvailability(int routeId, bool available) =>
        UpdateRouteMetrics(routeId, GetRoute(routeId).Metrics.WithAvailability(available));

    private Vertex GetVertex(int id)
    {
        Guard.Id(id, nameof(id));
        return vertices.TryGetValue(id, out var vertex) ? vertex : throw new KeyNotFoundException($"Unknown location {id}.");
    }

    private IEnumerable<Route> Enumerate(Vertex vertex)
    {
        if (vertex.OutgoingRouteIds is null) yield break;
        foreach (var id in vertex.OutgoingRouteIds) yield return routes[id];
    }
}
