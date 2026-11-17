using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class AStarTests
{
    [Fact]
    public void ValidatedGeometryFindsSameCostWithFewerSettledNodesOnTheDetourFixture()
    {
        var graph = Detour();
        var baseline = DijkstraRouter.FindShortestPath(graph, 0, 99);
        var astar = AStarRouter.FindShortestPath(graph, 0, 99);
        Assert.Equal(baseline.TotalCost, astar.TotalCost);
        Assert.Equal(new[] { 0 }, astar.RouteIds);
        Assert.Equal(RouteHeuristic.ValidatedEuclidean, astar.Heuristic);
        Assert.Equal(3, baseline.Statistics.NodesSettled);
        Assert.Equal(2, astar.Statistics.NodesSettled);
        Assert.Equal(3, astar.HeuristicVerticesChecked);
        Assert.Equal(2, astar.HeuristicEdgesChecked);
    }

    [Fact]
    public void WormholesAndInconsistentGeometryUseZeroBounds()
    {
        var graph = Detour();
        graph.AddRoute(new Route(2, 0, 99, new(1, 1, 1, 0, 10, 1), isWormhole: true));
        var wormhole = AStarRouter.FindShortestPath(graph, 0, 99);
        Assert.Equal(RouteHeuristic.ZeroWormhole, wormhole.Heuristic);
        Assert.Equal(1, wormhole.TotalCost);
        graph.SetRouteAvailability(2, false);
        Assert.Equal(RouteHeuristic.ValidatedEuclidean, AStarRouter.FindShortestPath(graph, 0, 99).Heuristic);
        graph.UpdateRouteMetrics(0, new(1, 1, 1, 0, 10, 1));
        var unsafeGeometry = AStarRouter.FindShortestPath(graph, 0, 99);
        Assert.Equal(RouteHeuristic.ZeroUnsafeGeometry, unsafeGeometry.Heuristic);
        Assert.Equal(1, unsafeGeometry.TotalCost);
    }

    [Theory]
    [InlineData(RouteMetric.TravelTime)]
    [InlineData(RouteMetric.FuelConsumption)]
    public void NoUnjustifiedTimeOrFuelHeuristicIsAssumed(RouteMetric metric)
    {
        var graph = Detour();
        var result = AStarRouter.FindShortestPath(graph, 0, 99, metric);
        Assert.Equal(RouteHeuristic.ZeroNoDistanceWeight, result.Heuristic);
        Assert.Equal(DijkstraRouter.FindShortestPath(graph, 0, 99, metric).TotalCost, result.TotalCost);
    }

    [Fact]
    public void NonFiniteGeometryFallsBackInsteadOfRejectingFiniteRouteWeights()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(new(0, "A", LocationKind.Planet, new(double.MaxValue, 0, 0), 0, 0, 0, 0, []));
        graph.AddLocation(new(1, "B", LocationKind.Planet, new(-double.MaxValue, 0, 0), 0, 0, 0, 0, []));
        graph.AddRoute(new(0, 0, 1, new(1, 1, 1, 0, 10, 1)));
        var result = AStarRouter.FindShortestPath(graph, 0, 1);
        Assert.Equal(RouteHeuristic.ZeroUnsafeGeometry, result.Heuristic);
        Assert.Equal(1, result.TotalCost);
    }

    [Fact]
    public void EmptyInvalidUnreachableAndSelfRequestsFollowBaselineContract()
    {
        var graph = Detour();
        Assert.False(AStarRouter.FindShortestPath(graph, 99, 0).IsReachable);
        var self = AStarRouter.FindShortestPath(graph, 99, 99);
        Assert.Equal(0, self.TotalCost);
        Assert.Empty(self.RouteIds);
        Assert.Equal(new[] { 99 }, self.LocationIds);
        Assert.Throws<ArgumentNullException>(() => AStarRouter.FindShortestPath(null!, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => AStarRouter.FindShortestPath(graph, 0, 99, (RouteMetric)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => AStarRouter.FindShortestPath(graph, -1, 99));
        Assert.Throws<KeyNotFoundException>(() => AStarRouter.FindShortestPath(new GalaxyGraph(), 0, 0));
    }

    [Theory]
    [InlineData(104729)]
    [InlineData(1729)]
    [InlineData(42)]
    public void MatchesDijkstraOnGeometricallyConsistentSeededGraphs(int seed)
    {
        var random = new Random(seed);
        var graph = new GalaxyGraph();
        for (var node = 0; node < 12; node++)
            graph.AddLocation(new(node, $"Node {node}", LocationKind.Planet, new(node, 0, 0), 0, 0, 0, 0, []));
        for (var edge = 0; edge < 60; edge++)
        {
            var from = random.Next(12);
            var to = random.Next(12);
            var distance = Math.Abs(from - to) + random.Next(4);
            graph.AddRoute(new(edge, from, to, new(distance, 1, 1, 0, 10, 1, random.Next(4) != 0)));
        }
        for (var from = 0; from < 12; from++)
        for (var to = 0; to < 12; to++)
        {
            var result = AStarRouter.FindShortestPath(graph, from, to);
            Assert.Equal(DijkstraRouter.FindShortestPath(graph, from, to).TotalCost, result.TotalCost);
            Assert.Equal(RouteHeuristic.ValidatedEuclidean, result.Heuristic);
        }
    }

    internal static GalaxyGraph Detour()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(new(0, "Origin", LocationKind.Planet, new(0, 0, 0), 0, 0, 0, 0, []));
        graph.AddLocation(new(1, "Detour", LocationKind.Station, new(-1, 0, 0), 0, 0, 0, 0, []));
        graph.AddLocation(new(99, "Destination", LocationKind.Colony, new(10, 0, 0), 0, 0, 0, 0, []));
        graph.AddRoute(new(0, 0, 99, new(10, 10, 10, 0, 10, 1)));
        graph.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        return graph;
    }
}
