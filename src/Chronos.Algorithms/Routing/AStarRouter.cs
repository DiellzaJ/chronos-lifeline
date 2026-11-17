using System.Diagnostics;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Routing;

/// <summary>Single-objective A* with query-validated geometric bounds and a zero-heuristic fallback.</summary>
public static class AStarRouter
{
    private readonly record struct Label(double Cost, int? PreviousRouteId);

    public static RouteSearchResult FindShortestPath(GalaxyGraph graph, int originId, int destinationId,
        RouteMetric metric = RouteMetric.Distance)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (!Enum.IsDefined(metric)) throw new ArgumentOutOfRangeException(nameof(metric));
        _ = graph.GetLocation(originId);
        _ = graph.GetLocation(destinationId);
        var started = Stopwatch.GetTimestamp();
        var revision = graph.Revision;
        var objective = new RouteObjective(distanceWeight: metric == RouteMetric.Distance ? 1 : 0,
            timeWeight: metric == RouteMetric.TravelTime ? 1 : 0, fuelWeight: metric == RouteMetric.FuelConsumption ? 1 : 0);
        var heuristic = ValidatedDistanceHeuristic.Create(graph, destinationId, objective, true,
            routeId => Weight(graph.GetRoute(routeId).Metrics, metric));
        var labels = new Dictionary<int, Label> { [originId] = new(0, null) };
        var queue = new PriorityQueue<(int LocationId, double Cost), (double Estimate, int LocationId)>();
        queue.Enqueue((originId, 0), (heuristic.At(originId), originId));
        long settled = 0, examined = 0, attempts = 0, improvements = 0, stale = 0;
        while (queue.TryDequeue(out var current, out _))
        {
            if (current.Cost != labels[current.LocationId].Cost) { stale++; continue; }
            settled++;
            if (current.LocationId == destinationId) return Result(current.Cost);
            foreach (var route in graph.GetOutgoingRoutes(current.LocationId))
            {
                examined++;
                if (!route.Metrics.IsAvailable) continue;
                attempts++;
                var candidate = RoutingValidation.FiniteCost(current.Cost + Weight(route.Metrics, metric));
                if (labels.TryGetValue(route.DestinationId, out var known) && candidate >= known.Cost) continue;
                labels[route.DestinationId] = new(candidate, route.Id);
                queue.Enqueue((route.DestinationId, candidate),
                    (RoutingValidation.FiniteCost(candidate + heuristic.At(route.DestinationId)), route.DestinationId));
                improvements++;
            }
        }
        return Result(null);

        RouteSearchResult Result(double? cost)
        {
            var routeIds = new List<int>();
            var locations = new List<int>();
            if (cost.HasValue)
            {
                var cursor = destinationId;
                locations.Add(cursor);
                while (labels[cursor].PreviousRouteId is int routeId)
                {
                    routeIds.Add(routeId);
                    cursor = graph.GetRoute(routeId).OriginId;
                    locations.Add(cursor);
                }
                locations.Reverse();
                routeIds.Reverse();
            }
            return new RouteSearchResult(originId, destinationId, metric, revision, cost, locations, routeIds,
                new(settled, examined, attempts, improvements, stale, Stopwatch.GetElapsedTime(started)),
                heuristic.Kind, heuristic.VerticesChecked, heuristic.EdgesChecked);
        }
    }

    private static double Weight(RouteMetrics metrics, RouteMetric metric) => metric switch
    {
        RouteMetric.Distance => metrics.Distance,
        RouteMetric.TravelTime => metrics.TravelTimeHours,
        RouteMetric.FuelConsumption => metrics.FuelConsumption,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };
}
