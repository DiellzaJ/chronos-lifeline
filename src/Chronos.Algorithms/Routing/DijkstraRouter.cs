using System.Diagnostics;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Routing;

/// <summary>
/// Single-objective Dijkstra over available routes with nonnegative weights.
/// Callers must not mutate the graph during a search. There is no cached state.
/// </summary>
public static class DijkstraRouter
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
        var labels = new Dictionary<int, Label> { [originId] = new(0, null) };
        var queue = new PriorityQueue<int, (double Cost, int LocationId)>();
        queue.Enqueue(originId, (0, originId));
        long nodesSettled = 0, edgesExamined = 0, attempts = 0, improvements = 0, staleEntries = 0;

        while (queue.TryDequeue(out var currentId, out var priority))
        {
            var current = labels[currentId];
            // A decrease-key is represented by another entry; discard the older one.
            if (priority.Cost != current.Cost)
            {
                staleEntries++;
                continue;
            }

            nodesSettled++;
            // Stop only when the destination is removed with its current minimum label.
            if (currentId == destinationId)
                return CreateResult(current.Cost);

            foreach (var route in graph.GetOutgoingRoutes(currentId))
            {
                edgesExamined++;
                if (!route.Metrics.IsAvailable) continue;
                attempts++;
                var candidate = current.Cost + Weight(route.Metrics, metric);
                // Infinity must not be mistaken for structural unreachability.
                if (!double.IsFinite(candidate))
                    throw new OverflowException($"Accumulated {metric} cost overflowed on route {route.Id}.");

                if (labels.TryGetValue(route.DestinationId, out var known) && candidate >= known.Cost)
                    continue;

                labels[route.DestinationId] = new(candidate, route.Id);
                queue.Enqueue(route.DestinationId, (candidate, route.DestinationId));
                improvements++;
            }
        }

        return CreateResult(null);

        RouteSearchResult CreateResult(double? cost)
        {
            var routeIds = new List<int>();
            var locationIds = new List<int>();
            if (cost.HasValue)
            {
                var cursor = destinationId;
                locationIds.Add(cursor);
                while (labels[cursor].PreviousRouteId is int routeId)
                {
                    routeIds.Add(routeId);
                    cursor = graph.GetRoute(routeId).OriginId;
                    locationIds.Add(cursor);
                }
                routeIds.Reverse();
                locationIds.Reverse();
            }

            var statistics = new RouteSearchStatistics(nodesSettled, edgesExamined, attempts,
                improvements, staleEntries, Stopwatch.GetElapsedTime(started));
            return new RouteSearchResult(originId, destinationId, metric, revision, cost,
                locationIds, routeIds, statistics);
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
