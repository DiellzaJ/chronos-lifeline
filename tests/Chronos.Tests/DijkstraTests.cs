using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class DijkstraTests
{
    [Fact]
    public void ReconstructsCheapestPathInsteadOfFirstDiscoveredDestination()
    {
        var graph = Graph(0, 1, 2, 3);
        Add(graph, 10, 0, 3, 20);
        Add(graph, 11, 0, 1, 2);
        Add(graph, 12, 1, 2, 3);
        Add(graph, 13, 2, 3, 4);
        var result = DijkstraRouter.FindShortestPath(graph, 0, 3);
        Assert.True(result.IsReachable);
        Assert.Equal(9, result.TotalCost);
        Assert.Equal(new[] { 0, 1, 2, 3 }, result.LocationIds);
        Assert.Equal(new[] { 11, 12, 13 }, result.RouteIds);
        Assert.Equal(graph.Revision, result.GraphRevision);
        Assert.Equal(RouteMetric.Distance, result.Metric);
        Assert.Equal(0, result.OriginId);
        Assert.Equal(3, result.DestinationId);
        Assert.Equal(4, result.Statistics.NodesSettled);
        Assert.Equal(4, result.Statistics.EdgesExamined);
        Assert.Equal(4, result.Statistics.RelaxationAttempts);
        Assert.Equal(4, result.Statistics.SuccessfulRelaxations);
        Assert.True(result.Statistics.Elapsed >= TimeSpan.Zero);
    }

    [Theory]
    [InlineData(RouteMetric.Distance, 10, 1)]
    [InlineData(RouteMetric.TravelTime, 11, 2)]
    [InlineData(RouteMetric.FuelConsumption, 12, 3)]
    public void EachObjectiveUsesItsOwnUnits(RouteMetric metric, int expectedRoute, double expectedCost)
    {
        var graph = Graph(0, 1);
        graph.AddRoute(new Route(10, 0, 1, new(1, 10, 10, 0, 100, 1)));
        graph.AddRoute(new Route(11, 0, 1, new(10, 2, 10, 0, 100, 1)));
        graph.AddRoute(new Route(12, 0, 1, new(10, 10, 3, 0, 100, 1)));
        var result = DijkstraRouter.FindShortestPath(graph, 0, 1, metric);
        Assert.Equal(expectedCost, result.TotalCost);
        Assert.Equal(expectedRoute, Assert.Single(result.RouteIds));
        Assert.Equal(metric, result.Metric);
    }

    [Fact]
    public void UnavailableEdgesAreSkippedAndReverseEdgesAreNotAssumed()
    {
        var graph = Graph(0, 1, 2);
        Add(graph, 0, 0, 2, 0, available: false);
        Add(graph, 1, 0, 1, 2);
        Add(graph, 2, 1, 2, 3);
        var forward = DijkstraRouter.FindShortestPath(graph, 0, 2);
        Assert.Equal(new[] { 1, 2 }, forward.RouteIds);
        Assert.Equal(5, forward.TotalCost);
        Assert.Equal(3, forward.Statistics.EdgesExamined);
        Assert.Equal(2, forward.Statistics.RelaxationAttempts);
        var reverse = DijkstraRouter.FindShortestPath(graph, 2, 0);
        Assert.False(reverse.IsReachable);
        Assert.Null(reverse.TotalCost);
        Assert.Empty(reverse.RouteIds);
        Assert.Empty(reverse.LocationIds);
    }

    [Fact]
    public void ZeroCostCyclesSelfLoopsAndParallelEdgesDoNotBreakPredecessors()
    {
        var graph = Graph(0, 1, 2);
        Add(graph, 0, 0, 0, 0);
        Add(graph, 1, 0, 1, 9);
        Add(graph, 2, 0, 1, 0);
        Add(graph, 3, 1, 0, 0);
        Add(graph, 4, 1, 2, 0);
        var result = DijkstraRouter.FindShortestPath(graph, 0, 2);
        Assert.Equal(0, result.TotalCost);
        Assert.Equal(new[] { 2, 4 }, result.RouteIds);
        Assert.Equal(new[] { 0, 1, 2 }, result.LocationIds);
        Assert.Equal(3, result.Statistics.NodesSettled);
    }

    [Fact]
    public void SourceEqualsDestinationIsAZeroCostEmptyRoute()
    {
        var graph = Graph(int.MaxValue);
        var result = DijkstraRouter.FindShortestPath(graph, int.MaxValue, int.MaxValue);
        Assert.True(result.IsReachable);
        Assert.Equal(0, result.TotalCost);
        Assert.Equal(new[] { int.MaxValue }, result.LocationIds);
        Assert.Empty(result.RouteIds);
        Assert.Equal(1, result.Statistics.NodesSettled);
        Assert.Equal(0, result.Statistics.EdgesExamined);
        Assert.Equal(0, result.Statistics.RelaxationAttempts);
    }

    [Fact]
    public void DisconnectedTargetDrainsQueueAndDiscardsStaleLabels()
    {
        var graph = Graph(0, 1, 2, 99);
        Add(graph, 0, 0, 1, 10);
        Add(graph, 1, 0, 2, 1);
        Add(graph, 2, 2, 1, 1);
        var result = DijkstraRouter.FindShortestPath(graph, 0, 99);
        Assert.False(result.IsReachable);
        Assert.Equal(3, result.Statistics.NodesSettled);
        Assert.Equal(3, result.Statistics.SuccessfulRelaxations);
        Assert.Equal(1, result.Statistics.StaleQueueEntries);
        Assert.Empty(result.RouteIds);
    }

    [Fact]
    public void EqualCostTiesAreRepeatableWithLocationIdThenFirstDiscovery()
    {
        var graph = Graph(0, 1, 2, 3);
        Add(graph, 0, 0, 2, 1);
        Add(graph, 1, 0, 1, 1);
        Add(graph, 2, 1, 3, 1);
        Add(graph, 3, 2, 3, 1);
        Add(graph, 4, 1, 3, 1);
        for (var repetition = 0; repetition < 5; repetition++)
            Assert.Equal(new[] { 1, 2 }, DijkstraRouter.FindShortestPath(graph, 0, 3).RouteIds);
    }

    [Fact]
    public void LaterSearchSeesRouteEditsAndOldResultStaysAnOldSnapshot()
    {
        var graph = Graph(0, 1, 2);
        Add(graph, 0, 0, 2, 1);
        Add(graph, 1, 0, 1, 2);
        Add(graph, 2, 1, 2, 2);
        var before = DijkstraRouter.FindShortestPath(graph, 0, 2);
        graph.SetRouteAvailability(0, false);
        var after = DijkstraRouter.FindShortestPath(graph, 0, 2);
        Assert.Equal(1, before.TotalCost);
        Assert.Equal(new[] { 0 }, before.RouteIds);
        Assert.Equal(4, after.TotalCost);
        Assert.Equal(new[] { 1, 2 }, after.RouteIds);
        Assert.True(after.GraphRevision > before.GraphRevision);
        graph.SetRouteAvailability(0, true);
        graph.UpdateRouteMetrics(0, new(10, 0, 0, 0, 1, 1));
        Assert.Equal(4, DijkstraRouter.FindShortestPath(graph, 0, 2).TotalCost);
        graph.SetRouteAvailability(2, false);
        graph.SetRouteAvailability(0, false);
        Assert.False(DijkstraRouter.FindShortestPath(graph, 0, 2).IsReachable);
        Assert.Equal(after.GraphRevision, before.GraphRevision + 1);
        var routes = Assert.IsAssignableFrom<IList<int>>(before.RouteIds);
        Assert.Throws<NotSupportedException>(() => routes.Clear());
        var locations = Assert.IsAssignableFrom<IList<int>>(before.LocationIds);
        Assert.Throws<NotSupportedException>(() => locations.Clear());
    }

    [Fact]
    public void InvalidRequestsAreRejectedWithoutChangingTheGraph()
    {
        var graph = Graph(0);
        Assert.Throws<ArgumentNullException>(() => DijkstraRouter.FindShortestPath(null!, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => DijkstraRouter.FindShortestPath(graph, 0, 0, (RouteMetric)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => DijkstraRouter.FindShortestPath(graph, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => DijkstraRouter.FindShortestPath(graph, 0, -1));
        Assert.Throws<KeyNotFoundException>(() => DijkstraRouter.FindShortestPath(graph, 1, 0));
        Assert.Throws<KeyNotFoundException>(() => DijkstraRouter.FindShortestPath(graph, 0, 1));
        Assert.Throws<KeyNotFoundException>(() => DijkstraRouter.FindShortestPath(new GalaxyGraph(), 0, 0));
        Assert.Equal(1, graph.Revision);
    }

    [Fact]
    public void AccumulationOverflowIsReportedInsteadOfReturningUnreachable()
    {
        var graph = Graph(0, 1, 2);
        Add(graph, 0, 0, 1, double.MaxValue);
        Add(graph, 1, 1, 2, double.MaxValue);
        Assert.Throws<OverflowException>(() => DijkstraRouter.FindShortestPath(graph, 0, 2));
        Assert.Equal(double.MaxValue, DijkstraRouter.FindShortestPath(graph, 0, 1).TotalCost);
    }

    [Fact]
    public void BaselineDoesNotClaimShipOrCapacityFeasibility()
    {
        var graph = Graph(0, 1);
        graph.AddRoute(new Route(0, 0, 1, new(0, 0, 0, 1, 0, 0), isWormhole: true));
        Assert.True(DijkstraRouter.FindShortestPath(graph, 0, 1).IsReachable);
    }

    [Fact]
    public void ReconstructsSparseMaximalIdsWithoutIdSizedArrays()
    {
        var graph = Graph(0, 700, int.MaxValue);
        Add(graph, int.MaxValue, 0, 700, 0.25);
        Add(graph, 0, 700, int.MaxValue, 0.5);
        var result = DijkstraRouter.FindShortestPath(graph, 0, int.MaxValue);
        Assert.Equal(0.75, result.TotalCost);
        Assert.Equal(new[] { int.MaxValue, 0 }, result.RouteIds);
        Assert.Equal(new[] { 0, 700, int.MaxValue }, result.LocationIds);
    }

    [Fact]
    public void EarlyExitDoesNotExploreEdgesLeavingTheDestination()
    {
        var graph = Graph(0, 1, 2);
        Add(graph, 0, 0, 1, 1);
        Add(graph, 1, 1, 2, 1);
        var result = DijkstraRouter.FindShortestPath(graph, 0, 1);
        Assert.Equal(2, result.Statistics.NodesSettled);
        Assert.Equal(1, result.Statistics.EdgesExamined);
    }

    private static GalaxyGraph Graph(params int[] ids)
    {
        var graph = new GalaxyGraph();
        foreach (var id in ids)
            graph.AddLocation(new Location(id, $"Node {id}", LocationKind.Planet, default, 0, 0, 0, 0, []));
        return graph;
    }

    private static void Add(GalaxyGraph graph, int id, int from, int to, double cost, bool available = true) =>
        graph.AddRoute(new Route(id, from, to, new(cost, cost, cost, 0, 100, 1, available)));
}
