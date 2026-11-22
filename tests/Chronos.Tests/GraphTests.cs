using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class GraphTests
{
    private static Location Location(int id) => new(id, $"Node {id}", LocationKind.Planet, default, 0, 0, 0, 0, []);
    private static RouteMetrics Metrics(bool available = true) => new(1, 2, 3, 0.1, 4, 0.9, available);

    [Fact]
    public void EmptyGraphHasNoImplicitVerticesOrRoutes()
    {
        var graph = new GalaxyGraph();
        Assert.Equal(0, graph.LocationCount);
        Assert.Equal(0, graph.RouteCount);
        Assert.Equal(0, graph.Revision);
        Assert.Empty(graph.Locations);
        Assert.Empty(graph.Routes);
        Assert.Throws<KeyNotFoundException>(() => graph.GetLocation(0));
        Assert.Throws<KeyNotFoundException>(() => graph.GetRoute(0));
        Assert.Throws<KeyNotFoundException>(() => graph.GetOutgoingRoutes(0));
    }

    [Fact]
    public void EdgesAreDirectedAndDisconnectedVerticesAreAllowed()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(10));
        graph.AddLocation(Location(20));
        graph.AddLocation(Location(30));
        graph.AddRoute(new Route(100, 10, 20, Metrics()));
        Assert.Equal(20, Assert.Single(graph.GetOutgoingRoutes(10)).DestinationId);
        Assert.Empty(graph.GetOutgoingRoutes(20));
        Assert.Empty(graph.GetOutgoingRoutes(30));
        Assert.Equal(3, graph.LocationCount);
        Assert.Equal(1, graph.RouteCount);
    }

    [Fact]
    public void SparseIdsSelfLoopsParallelAndZeroCostEdgesArePreserved()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(0));
        graph.AddLocation(Location(int.MaxValue));
        graph.AddRoute(new Route(int.MaxValue, 0, int.MaxValue, new(0, 0, 0, 0, 0, 0)));
        graph.AddRoute(new Route(0, 0, 0, Metrics()));
        graph.AddRoute(new Route(7, 0, int.MaxValue, Metrics(false)));
        Assert.Equal(new[] { int.MaxValue, 0, 7 }, graph.GetOutgoingRoutes(0).Select(route => route.Id));
        Assert.Equal(0, graph.GetRoute(int.MaxValue).Metrics.Distance);
        Assert.Equal(0, graph.GetRoute(int.MaxValue).Metrics.TravelTimeHours);
        Assert.Equal(0, graph.GetRoute(int.MaxValue).Metrics.FuelConsumption);
        Assert.Equal(int.MaxValue, graph.GetLocation(int.MaxValue).Id);
        Assert.Empty(graph.GetOutgoingRoutes(int.MaxValue));
    }

    [Fact]
    public void UpdatesPreserveIdentityEndpointsAndAdjacencyWhileReplacingAllWeights()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(0));
        graph.AddLocation(Location(1));
        var old = new Route(10, 0, 1, Metrics(), isWormhole: true);
        graph.AddRoute(old);
        var outgoing = graph.GetOutgoingRoutes(0);
        var replacement = new RouteMetrics(6, 7, 8, 0.4, 9, 0.5, false);
        graph.UpdateRouteMetrics(10, replacement);
        var updated = graph.GetRoute(10);
        Assert.NotSame(old, updated);
        Assert.Equal(10, updated.Id);
        Assert.Equal(0, updated.OriginId);
        Assert.Equal(1, updated.DestinationId);
        Assert.True(updated.IsWormhole);
        Assert.Same(replacement, updated.Metrics);
        Assert.Same(updated, Assert.Single(outgoing));
        Assert.True(old.Metrics.IsAvailable);
        Assert.Equal(1, old.Metrics.Distance);
        Assert.Equal(4, graph.Revision);
        Assert.Equal(1, graph.RouteCount);
        Assert.Empty(graph.GetOutgoingRoutes(1));
    }

    [Fact]
    public void AvailabilityCanBeToggledWithoutDroppingTheRouteOrChangingWeights()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(0));
        graph.AddRoute(new Route(0, 0, 0, Metrics()));
        graph.SetRouteAvailability(0, false);
        Assert.False(Assert.Single(graph.GetOutgoingRoutes(0)).Metrics.IsAvailable);
        graph.SetRouteAvailability(0, true);
        var restored = Assert.Single(graph.GetOutgoingRoutes(0)).Metrics;
        Assert.True(restored.IsAvailable);
        Assert.Equal(1, restored.Distance);
        Assert.Equal(2, restored.TravelTimeHours);
        Assert.Equal(3, restored.FuelConsumption);
        Assert.Equal(0.1, restored.Risk);
        Assert.Equal(4, restored.MaximumCapacity);
        Assert.Equal(0.9, restored.Reliability);
        graph.SetRouteAvailability(0, true);
        Assert.Equal(5, graph.Revision);
        Assert.Equal(1, graph.RouteCount);
    }

    [Fact]
    public void LocationSnapshotCanBeReplacedWithoutLosingOutgoingRouteIds()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(0));
        graph.AddLocation(Location(1));
        graph.AddRoute(new Route(8, 0, 1, Metrics()));
        var before = graph.Revision;
        var replacement = new Location(0, "Changed", LocationKind.Colony, new(1, 2, 3), 50,
            1, 2, 3, []);

        graph.UpdateLocation(replacement);

        Assert.Same(replacement, graph.GetLocation(0));
        Assert.Equal(8, Assert.Single(graph.GetOutgoingRoutes(0)).Id);
        Assert.Equal(before + 1, graph.Revision);
        Assert.Equal(1, graph.GetRoute(8).DestinationId);
    }

    [Fact]
    public void DuplicateIdsDoNotOverwriteOrAdvanceRevision()
    {
        var graph = new GalaxyGraph();
        var location = Location(0);
        var route = new Route(0, 0, 0, Metrics());
        graph.AddLocation(location);
        graph.AddRoute(route);
        Assert.Throws<ArgumentException>(() => graph.AddLocation(Location(0)));
        Assert.Throws<ArgumentException>(() => graph.AddRoute(new Route(0, 0, 0, Metrics(false))));
        Assert.Same(location, graph.GetLocation(0));
        Assert.Same(route, graph.GetRoute(0));
        Assert.Single(graph.GetOutgoingRoutes(0));
        Assert.Equal(2, graph.Revision);
    }

    [Fact]
    public void MissingEndpointsRejectTheWholeInsertion()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(0));
        Assert.Throws<KeyNotFoundException>(() => graph.AddRoute(new Route(5, 0, 1, Metrics())));
        Assert.Throws<KeyNotFoundException>(() => graph.AddRoute(new Route(5, 1, 0, Metrics())));
        Assert.Empty(graph.Routes);
        Assert.Empty(graph.GetOutgoingRoutes(0));
        Assert.Equal(1, graph.Revision);
        graph.AddLocation(Location(1));
        graph.AddRoute(new Route(5, 0, 1, Metrics()));
        Assert.Equal(5, Assert.Single(graph.GetOutgoingRoutes(0)).Id);
    }

    [Fact]
    public void InvalidAndMissingUpdatesLeaveGraphUnchanged()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(0));
        graph.AddRoute(new Route(0, 0, 0, Metrics()));
        var original = graph.GetRoute(0);
        Assert.Throws<ArgumentNullException>(() => graph.UpdateRouteMetrics(0, null!));
        Assert.Throws<KeyNotFoundException>(() => graph.UpdateRouteMetrics(1, Metrics()));
        Assert.Throws<KeyNotFoundException>(() => graph.SetRouteAvailability(1, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.GetLocation(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.GetRoute(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.GetOutgoingRoutes(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.UpdateRouteMetrics(-1, Metrics()));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.SetRouteAvailability(-1, false));
        Assert.Throws<ArgumentNullException>(() => graph.AddLocation(null!));
        Assert.Throws<ArgumentNullException>(() => graph.AddRoute(null!));
        Assert.Same(original, graph.GetRoute(0));
        Assert.Equal(2, graph.Revision);
        Assert.Single(graph.GetOutgoingRoutes(0));
    }

    [Fact]
    public void MixedUpdatesAgreeWithAnIndependentFlatEdgeList()
    {
        const int nodeCount = 20;
        const int edgeCount = 100;
        var random = new Random(104729);
        var graph = new GalaxyGraph();
        for (var id = 0; id < nodeCount; id++) graph.AddLocation(Location(id));
        var reference = new List<(int Id, int From, int To, double Distance, bool Available)>();
        for (var id = 0; id < edgeCount; id++)
        {
            var from = random.Next(nodeCount);
            var to = random.Next(nodeCount);
            var distance = random.Next(100);
            graph.AddRoute(new Route(id, from, to, new(distance, 0, 0, 0, 1, 1)));
            reference.Add((id, from, to, distance, true));
        }
        for (var step = 0; step < 300; step++)
        {
            var id = random.Next(edgeCount);
            var previous = reference[id];
            if (step % 2 == 0)
            {
                var distance = random.Next(100);
                graph.UpdateRouteMetrics(id, new(distance, 0, 0, 0, 1, 1, previous.Available));
                reference[id] = (id, previous.From, previous.To, distance, previous.Available);
            }
            else
            {
                graph.SetRouteAvailability(id, !previous.Available);
                reference[id] = (id, previous.From, previous.To, previous.Distance, !previous.Available);
            }
            for (var node = 0; node < nodeCount; node++)
            {
                var expected = reference.Where(edge => edge.From == node);
                var actual = graph.GetOutgoingRoutes(node).Select(route =>
                    (route.Id, route.OriginId, route.DestinationId, route.Metrics.Distance, route.Metrics.IsAvailable));
                Assert.Equal(expected, actual);
            }
        }
        Assert.Equal(nodeCount + edgeCount + 300, graph.Revision);
    }

    [Fact]
    public void LargerFixtureKeepsEveryEdgeInExactlyOneOutgoingList()
    {
        const int nodeCount = 2000;
        const int edgeCount = 10000;
        var graph = new GalaxyGraph();
        for (var id = 0; id < nodeCount; id++) graph.AddLocation(Location(id * 1000));
        for (var id = 0; id < edgeCount; id++)
            graph.AddRoute(new Route(id, (id % nodeCount) * 1000, ((id + 1) % nodeCount) * 1000, Metrics()));
        var seen = new HashSet<int>();
        foreach (var node in graph.Locations)
        {
            foreach (var route in graph.GetOutgoingRoutes(node.Id))
            {
                Assert.Equal(node.Id, route.OriginId);
                Assert.True(seen.Add(route.Id));
                Assert.Same(route, graph.GetRoute(route.Id));
                Assert.Equal(route.DestinationId, graph.GetLocation(route.DestinationId).Id);
            }
        }
        Assert.Equal(edgeCount, seen.Count);
        Assert.Equal(nodeCount, graph.LocationCount);
        Assert.Equal(edgeCount, graph.RouteCount);
    }
}
