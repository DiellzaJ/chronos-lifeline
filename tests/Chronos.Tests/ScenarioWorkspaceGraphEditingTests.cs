using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Evaluation.Scenarios;
using Chronos.Web.Services;

namespace Chronos.Tests;

public sealed class ScenarioWorkspaceGraphEditingTests
{
    [Fact]
    public void AddingLocationAndRouteCommitsAtomicallyAndKeepsBaselineIndependent()
    {
        var baseline = ScenarioExamples.CreateAll()["route-blocked"];
        var workspace = new ScenarioWorkspace(baseline);
        var initialLocations = workspace.Working.LocationCount;
        workspace.RecordRun(new object());

        var locationEdit = workspace.AddLocation(Location(4, "New Haven"));
        var routeEdit = workspace.AddRoute(Route(20, 3, 4, new(6, 3, 4, .1, 20, .95)));

        Assert.True(locationEdit.Succeeded);
        Assert.True(locationEdit.Changed);
        Assert.Equal(1, locationEdit.Revision);
        Assert.True(routeEdit.Succeeded);
        Assert.Equal(2, routeEdit.Revision);
        Assert.True(workspace.IsDirty);
        Assert.Null(workspace.LastRunResult);
        Assert.Equal(initialLocations, workspace.Baseline.LocationCount);
        Assert.DoesNotContain(workspace.Baseline.Locations, x => x.Id == 4);
        Assert.Contains(workspace.Working.Locations, x => x.Id == 4);
        Assert.DoesNotContain(workspace.Baseline.Routes, x => x.Id == 20);
        Assert.Equal(4, workspace.Working.GetOutgoingRoutes(3).Single().DestinationId);
        Assert.Equal(20, workspace.Working.GetOutgoingRoutes(3).Last().Id);
    }

    [Fact]
    public void FailedOrNonPositiveGraphAdditionsLeaveWorkingSnapshotAndRevisionUnchanged()
    {
        var workspace = new ScenarioWorkspace(ScenarioExamples.CreateAll()["route-blocked"]);
        var before = workspace.Working;

        var duplicateLocation = workspace.AddLocation(Location(1, "Duplicate"));
        var zeroLocationId = workspace.AddLocation(Location(0, "Zero"));
        var duplicateRoute = workspace.AddRoute(Route(10, 1, 3, new(1, 1, 1, 0, 10, 1)));
        var missingEndpoint = workspace.AddRoute(Route(20, 1, 999, new(1, 1, 1, 0, 10, 1)));
        var zeroRouteId = workspace.AddRoute(Route(0, 1, 3, new(1, 1, 1, 0, 10, 1)));

        Assert.All(new[] { duplicateLocation, zeroLocationId, duplicateRoute, missingEndpoint, zeroRouteId },
            result => Assert.False(result.Succeeded));
        Assert.Equal(0, workspace.Revision);
        Assert.False(workspace.IsDirty);
        Assert.Same(before, workspace.Working);
        Assert.Equal(before.LocationCount, workspace.Working.LocationCount);
        Assert.Equal(before.RouteCount, workspace.Working.RouteCount);
    }

    [Fact]
    public void AddedDirectedParallelRoutesAreUsedWhenActiveAndIgnoredWhenBlocked()
    {
        var workspace = new ScenarioWorkspace(ScenarioExamples.CreateAll()["route-blocked"]);
        Assert.True(workspace.AddLocation(Location(4, "Connected" )).Succeeded);
        Assert.True(workspace.AddLocation(Location(5, "Isolated")).Succeeded);
        Assert.True(workspace.AddRoute(Route(20, 1, 3, new(1, 1, 1, 0, 20, 1))).Succeeded);
        Assert.True(workspace.AddRoute(Route(21, 1, 3, new(0, 0, 0, 0, 20, 1, false))).Succeeded);
        Assert.True(workspace.AddRoute(Route(22, 3, 4, new(1, 1, 1, 0, 20, 1))).Succeeded);
        Assert.True(workspace.AddRoute(Route(23, 3, 4, new(0, 0, 0, 0, 20, 1, false))).Succeeded);

        var dijkstra = RouteLabRun.Execute(workspace.Working, 1, 4, RouteMetric.Distance, RouteLabAlgorithm.Dijkstra);
        var astar = RouteLabRun.Execute(workspace.Working, 1, 4, RouteMetric.Distance, RouteLabAlgorithm.AStar);
        var isolatedDijkstra = RouteLabRun.Execute(workspace.Working, 1, 5, RouteMetric.Distance, RouteLabAlgorithm.Dijkstra);
        var isolatedAStar = RouteLabRun.Execute(workspace.Working, 1, 5, RouteMetric.Distance, RouteLabAlgorithm.AStar);

        Assert.Equal(RouteLabAlgorithm.Dijkstra, dijkstra.Algorithm);
        Assert.Equal(RouteLabAlgorithm.AStar, astar.Algorithm);
        Assert.Equal(new[] { 20, 22 }, dijkstra.Result.RouteIds);
        Assert.Equal(new[] { 20, 22 }, astar.Result.RouteIds);
        Assert.Equal(2d, dijkstra.Result.TotalCost!.Value);
        Assert.Equal(dijkstra.Result.TotalCost, astar.Result.TotalCost);
        Assert.Contains(workspace.Working.Routes, x => x.Id == 21 && !x.Metrics.IsAvailable);
        Assert.Contains(workspace.Working.Routes, x => x.Id == 23 && !x.Metrics.IsAvailable);
        Assert.False(isolatedDijkstra.Result.IsReachable);
        Assert.False(isolatedAStar.Result.IsReachable);
        Assert.DoesNotContain(workspace.Working.GetOutgoingRoutes(3), x => x.DestinationId == 1);
    }

    [Fact]
    public void AddedTopologyIsIncludedInScenarioJsonV1RoundTrip()
    {
        var workspace = new ScenarioWorkspace(ScenarioExamples.CreateAll()["route-blocked"]);
        var addedLocation = Location(40, "Outer Reach");
        var addedRoute = Route(50, 3, 40, new(2.5, 4, 3, .2, 60, .88, false), wormhole: true);
        Assert.True(workspace.AddLocation(addedLocation).Succeeded);
        Assert.True(workspace.AddRoute(addedRoute).Succeeded);

        var roundTrip = ScenarioJson.Parse(ScenarioJson.SerializeText(workspace.Working));

        Assert.Equal(addedLocation.Name, roundTrip.GetLocation(40).Name);
        var importedRoute = roundTrip.GetRoute(50);
        Assert.Equal(3, importedRoute.OriginId);
        Assert.Equal(40, importedRoute.DestinationId);
        Assert.True(importedRoute.IsWormhole);
        Assert.False(importedRoute.Metrics.IsAvailable);
        Assert.Equal(.88, importedRoute.Metrics.Reliability);
        Assert.Equal(50, roundTrip.GetOutgoingRoutes(3).Single(x => x.Id == 50).Id);
    }

    private static Location Location(int id, string name) => new(id, name, LocationKind.Colony,
        new(id * 5, 0, 0), 10, 1, .1, 1, [new(ResourceType.Food, 0, 100, 1, .5)]);

    private static Route Route(int id, int origin, int destination, RouteMetrics metrics, bool wormhole = false) =>
        new(id, origin, destination, metrics, wormhole);
}
