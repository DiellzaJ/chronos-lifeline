using Chronos.Core.Domain;
using Chronos.Core.Examples;

namespace Chronos.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void ExampleHasExpectedStructureAndValidReferences()
    {
        var example = ExampleGalaxy.Create();
        Assert.Equal(4, example.Graph.LocationCount);
        Assert.Equal(4, example.Graph.RouteCount);
        Assert.Equal(3, example.Graph.Routes.Count(route => route.Metrics.IsAvailable));
        Assert.Equal(1, example.Graph.Locations.Count(node => node.Kind == LocationKind.Planet));
        Assert.Equal(2, example.Graph.Locations.Count(node => node.Kind == LocationKind.Colony));
        Assert.Equal(1, example.Graph.Locations.Count(node => node.Kind == LocationKind.Station));
        Assert.Empty(example.Graph.GetOutgoingRoutes(99));
        Assert.DoesNotContain(example.Graph.Routes, route => route.DestinationId == 99);
        var ship = Assert.Single(example.Spacecraft);
        Assert.Equal(ship.LocationId, example.Graph.GetLocation(ship.LocationId).Id);
        var mission = Assert.Single(example.Missions);
        Assert.Equal(mission.OriginId, example.Graph.GetLocation(mission.OriginId).Id);
        Assert.Equal(mission.DestinationId, example.Graph.GetLocation(mission.DestinationId).Id);
        var facility = Assert.Single(example.Infrastructure);
        Assert.Equal(facility.LocationId, example.Graph.GetLocation(facility.LocationId).Id);
        var collapse = Assert.IsType<RouteChangedEvent>(Assert.Single(example.Events));
        Assert.True(example.Graph.GetRoute(collapse.RouteId).IsWormhole);
        Assert.True(example.Graph.GetRoute(collapse.RouteId).Metrics.IsAvailable);
        Assert.False(collapse.NewMetrics.IsAvailable);
    }

    [Fact]
    public void ExampleIsReproducibleAndInstancesDoNotShareMutableGraphState()
    {
        var first = ExampleGalaxy.Create();
        var second = ExampleGalaxy.Create();
        Assert.Equal(first.Graph.Locations.Select(node => (node.Id, node.Name, node.Population)),
            second.Graph.Locations.Select(node => (node.Id, node.Name, node.Population)));
        Assert.Equal(first.Graph.Routes.Select(route => (route.Id, route.OriginId, route.DestinationId, route.Metrics.Distance)),
            second.Graph.Routes.Select(route => (route.Id, route.OriginId, route.DestinationId, route.Metrics.Distance)));
        first.Graph.SetRouteAvailability(100, false);
        Assert.True(second.Graph.GetRoute(100).Metrics.IsAvailable);
    }
}
