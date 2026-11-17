using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class DijkstraOracleTests
{
    [Theory]
    [InlineData(104729)]
    [InlineData(1729)]
    [InlineData(42)]
    public void MatchesBellmanFordOnSeededTinyDirectedMultigraphs(int seed)
    {
        var random = new Random(seed);
        for (var scenario = 0; scenario < 12; scenario++)
        {
            var nodeCount = 2 + scenario % 7;
            var graph = new GalaxyGraph();
            var nodeIds = Enumerable.Range(0, nodeCount).Select(index => 17 + index * 100003).ToArray();
            foreach (var id in nodeIds)
                graph.AddLocation(new Location(id, $"Node {id}", LocationKind.Planet, default, 0, 0, 0, 0, []));
            // Flat reference edges use dense indices independently of the graph representation.
            var edges = new List<(int From, int To, Route Route)>();
            var edgeCount = scenario == 0 ? 0 : nodeCount * 4;
            for (var edge = 0; edge < edgeCount; edge++)
            {
                var from = random.Next(nodeCount);
                var to = random.Next(nodeCount);
                var metrics = new RouteMetrics(random.Next(80) / 4.0, random.Next(80) / 4.0,
                    random.Next(80) / 4.0, 0, 100, 1, random.Next(4) != 0);
                var route = new Route(edge * 13, nodeIds[from], nodeIds[to], metrics);
                graph.AddRoute(route);
                edges.Add((from, to, route));
            }

            var revision = graph.Revision;
            foreach (var metric in Enum.GetValues<RouteMetric>())
            {
                for (var source = 0; source < nodeCount; source++)
                {
                    var expected = BellmanFord(nodeCount, edges, source, metric);
                    for (var target = 0; target < nodeCount; target++)
                    {
                        var result = DijkstraRouter.FindShortestPath(graph, nodeIds[source], nodeIds[target], metric);
                        var astar = AStarRouter.FindShortestPath(graph, nodeIds[source], nodeIds[target], metric);
                        Assert.Equal(result.TotalCost, astar.TotalCost);
                        if (astar.IsReachable) CheckReconstruction(graph, astar);
                        if (double.IsPositiveInfinity(expected[target]))
                        {
                            Assert.False(result.IsReachable);
                            Assert.Null(result.TotalCost);
                            Assert.Empty(result.RouteIds);
                            Assert.Empty(result.LocationIds);
                        }
                        else
                        {
                            Assert.True(result.IsReachable);
                            Assert.Equal(expected[target], result.TotalCost);
                            CheckReconstruction(graph, result);
                        }
                        Assert.InRange(result.Statistics.NodesSettled, 1, nodeCount);
                        Assert.True(result.Statistics.SuccessfulRelaxations <= result.Statistics.RelaxationAttempts);
                        Assert.True(result.Statistics.RelaxationAttempts <= result.Statistics.EdgesExamined);
                        Assert.Equal(revision, graph.Revision);
                    }
                }
            }
        }
    }

    private static double[] BellmanFord(int count, List<(int From, int To, Route Route)> edges,
        int source, RouteMetric metric)
    {
        var costs = Enumerable.Repeat(double.PositiveInfinity, count).ToArray();
        costs[source] = 0;
        for (var pass = 0; pass < count - 1; pass++)
        {
            var changed = false;
            foreach (var edge in edges)
            {
                if (!edge.Route.Metrics.IsAvailable || double.IsPositiveInfinity(costs[edge.From])) continue;
                var candidate = costs[edge.From] + Cost(edge.Route, metric);
                if (candidate >= costs[edge.To]) continue;
                costs[edge.To] = candidate;
                changed = true;
            }
            if (!changed) break;
        }
        return costs;
    }

    private static void CheckReconstruction(GalaxyGraph graph, RouteSearchResult result)
    {
        Assert.Equal(result.OriginId, result.LocationIds[0]);
        Assert.Equal(result.DestinationId, result.LocationIds[^1]);
        Assert.Equal(result.RouteIds.Count + 1, result.LocationIds.Count);
        Assert.Equal(result.LocationIds.Count, result.LocationIds.Distinct().Count());
        double sum = 0;
        for (var index = 0; index < result.RouteIds.Count; index++)
        {
            var route = graph.GetRoute(result.RouteIds[index]);
            Assert.True(route.Metrics.IsAvailable);
            Assert.Equal(result.LocationIds[index], route.OriginId);
            Assert.Equal(result.LocationIds[index + 1], route.DestinationId);
            sum += Cost(route, result.Metric);
        }
        Assert.Equal(sum, result.TotalCost);
    }

    private static double Cost(Route route, RouteMetric metric) => metric switch
    {
        RouteMetric.Distance => route.Metrics.Distance,
        RouteMetric.TravelTime => route.Metrics.TravelTimeHours,
        RouteMetric.FuelConsumption => route.Metrics.FuelConsumption,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };
}
