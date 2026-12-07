using Chronos.Algorithms.Routing;
using Chronos.Algorithms.Allocation;
using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Evaluation.Scenarios;
using Chronos.Core.Graph;
using Chronos.Web.Services;
using Chronos.Pulse;

namespace Chronos.Tests;

public sealed class Phase12WebTests
{
    [Theory]
    [InlineData(true, "available")]
    [InlineData(false, "blocked")]
    public void AvailabilitySelectionHasAnExplicitDisplayedAndBoundValue(bool available, string expected)
    {
        var choice = RouteAvailabilitySelection.ToValue(available);

        Assert.Equal(expected, choice);
        Assert.Equal(available, RouteAvailabilitySelection.IsAvailable(choice));
    }

    [Fact]
    public void BrowserSessionsOwnIndependentScenarioWorkspaces()
    {
        var first = new ScenarioSession();
        var second = new ScenarioSession();
        var route = first.Working.GetRoute(10);

        var changed = first.Workspace.UpdateRoute(new Route(route.Id, route.OriginId, route.DestinationId,
            route.Metrics.WithAvailability(false), route.IsWormhole));

        Assert.True(changed.Succeeded);
        Assert.False(first.Working.GetRoute(10).Metrics.IsAvailable);
        Assert.True(first.Baseline.GetRoute(10).Metrics.IsAvailable);
        Assert.True(second.Working.GetRoute(10).Metrics.IsAvailable);
    }

    [Fact]
    public void RouteLabAlgorithmPreferenceUsesExplicitValuesAndPersistsWithinItsScopedSessionOnly()
    {
        var first = new ScenarioSession();
        var second = new ScenarioSession();
        Assert.Equal("dijkstra", RouteLabAlgorithmSelection.ToValue(first.RouteLabAlgorithm));
        first.SetRouteLabAlgorithm("astar");
        first.LoadExample("food-shortage");

        Assert.Equal(RouteLabAlgorithm.AStar, first.RouteLabAlgorithm);
        Assert.Equal("astar", RouteLabAlgorithmSelection.ToValue(first.RouteLabAlgorithm));
        Assert.Equal(RouteLabAlgorithm.Dijkstra, second.RouteLabAlgorithm);
        Assert.Equal(0, first.Revision);
        Assert.Throws<ArgumentException>(() => first.SetRouteLabAlgorithm("invalid"));
    }

    [Theory]
    [InlineData("all", true)]
    [InlineData("active", false)]
    public void GalaxyRouteVisibilityUsesExplicitNonBooleanValues(string choice, bool showBlocked)
    {
        Assert.Equal(showBlocked, RouteVisibilitySelection.ShowsBlocked(choice));
        Assert.Equal(choice, RouteVisibilitySelection.ToValue(showBlocked));
    }

    [Fact]
    public void GalaxyRouteVisibilityRejectsUnknownChoiceInsteadOfSilentlyShowingBlankSelection()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RouteVisibilitySelection.ShowsBlocked(""));
        Assert.Throws<ArgumentOutOfRangeException>(() => RouteVisibilitySelection.ShowsBlocked("blocked"));
    }

    [Theory]
    [InlineData(RouteMetric.Distance, RouteHeuristic.ZeroUnsafeGeometry)]
    [InlineData(RouteMetric.FuelConsumption, RouteHeuristic.ZeroNoDistanceWeight)]
    public void RouteLabRunnerDispatchesTheSelectedImplementationAndKeepsItsIdentity(RouteMetric metric, RouteHeuristic astarHeuristic)
    {
        var scenario = ScenarioExamples.CreateAll()["route-blocked"];

        var dijkstra = RouteLabRun.Execute(scenario, 1, 3, metric, RouteLabAlgorithm.Dijkstra);
        var astar = RouteLabRun.Execute(scenario, 1, 3, metric, RouteLabAlgorithm.AStar);

        Assert.Equal(RouteLabAlgorithm.Dijkstra, dijkstra.Algorithm);
        Assert.Equal(RouteLabAlgorithm.AStar, astar.Algorithm);
        Assert.Equal(RouteHeuristic.ZeroDisabled, dijkstra.Result.Heuristic);
        Assert.Equal(astarHeuristic, astar.Result.Heuristic);
        Assert.Equal(dijkstra.Result.TotalCost, astar.Result.TotalCost);
        Assert.True(dijkstra.Result.IsReachable);
        Assert.True(astar.Result.IsReachable);
    }

    [Fact]
    public void ResourceChoicesReflectModeledInventoriesAtLocationAndAcrossGalaxy()
    {
        var snapshot = ScenarioExamples.CreateAll()["food-shortage"];

        Assert.Equal(new[] { ResourceType.Food, ResourceType.Medicine }, ScenarioResourceChoices.ForLocation(snapshot, 3));
        Assert.DoesNotContain(ResourceType.Energy, ScenarioResourceChoices.ForAllocation(snapshot));
        Assert.Empty(ScenarioResourceChoices.ForLocation(snapshot, int.MaxValue));
    }

    [Fact]
    public void EmptyAllocationDemandIsNotPresentedAsDemandSatisfied()
    {
        var snapshot = ScenarioExamples.CreateAll()["route-blocked"];
        var plan = ScenarioExecutionService.Allocate(snapshot, ResourceType.Energy, 48);

        Assert.Empty(plan.Network.Demands);
        Assert.True(plan.AllDemandSatisfied);
        Assert.Equal(AllocationOutcome.NoModeledDemand, AllocationOutcomeClassifier.Classify(plan));
    }

    [Theory]
    [InlineData(MissionScheduleFailure.NoFeasibleRoute)]
    [InlineData(MissionScheduleFailure.SearchInconclusive)]
    public void SchedulingUiDoesNotInventSpecificFailureDiagnosis(MissionScheduleFailure reason)
    {
        var explanation = ScheduleFailureExplanation.Describe(reason);

        Assert.Contains(reason == MissionScheduleFailure.NoFeasibleRoute ? "does not identify a single" : "inconclusive", explanation);
    }

    [Fact]
    public void ScenarioRefreshSignalAndCustomImportResetBothComparisonSnapshots()
    {
        var session = new ScenarioSession();
        var scenarioChanges = 0;
        session.ScenarioChanged += () => scenarioChanges++;
        var before = session.Working;
        var route = before.GetRoute(10);
        Assert.True(session.Workspace.UpdateRoute(new Route(route.Id, route.OriginId, route.DestinationId,
            route.Metrics.WithAvailability(false), route.IsWormhole)).Succeeded);
        session.NotifyChanged();
        var after = session.Working;
        Assert.Equal(before.GraphRevision, after.GraphRevision);
        Assert.NotSame(before, after);
        Assert.False(GalaxyGraphProjection.Create(after).Edges.Single(x => x.Id == 10).Available);
        session.LoadCustomScenario(ScenarioExamples.CreateAll()["food-shortage"]);
        Assert.Equal(2, scenarioChanges);
        Assert.Equal(session.Baseline.Name, session.Working.Name);
        Assert.False(session.IsDirty);
        Assert.Equal("custom", session.ExampleKey);
    }

    [Fact]
    public void GraphProjectionPreservesDirectedParallelRouteIdsAndBoundsLargeViews()
    {
        var graphData = new GalaxyGraph();
        graphData.AddLocation(new Location(1,"A",LocationKind.Planet,new(0,0,0),10,1,0,1,Array.Empty<ResourceInventory>()));
        graphData.AddLocation(new Location(2,"B",LocationKind.Colony,new(1,0,0),5,1,0,1,Array.Empty<ResourceInventory>()));
        graphData.AddRoute(new Route(10,1,2,new(1,1,1,0,5,.9,false)));
        graphData.AddRoute(new Route(11,1,2,new(2,1,1,0,5,.9)));
        graphData.AddRoute(new Route(12,2,1,new(3,1,1,0,5,.9)));
        var snapshot=new ScenarioSnapshot("parallel",1,graphData,Array.Empty<Spacecraft>(),Array.Empty<Mission>(),Array.Empty<Infrastructure>(),Array.Empty<DynamicEvent>(),24);
        var graph = GalaxyGraphProjection.Create(snapshot, nodeLimit: 2, edgeLimit: 2);

        Assert.Equal(2, graph.Nodes.Count);
        Assert.Equal(2, graph.Edges.Count);
        Assert.True(graph.IsTruncated);
        Assert.All(graph.Edges, x => Assert.Equal(1, x.Source));
        Assert.Equal(10, graph.Edges[0].Id);
        Assert.Equal(11, graph.Edges[1].Id);
        Assert.False(graph.Edges[0].Available);
    }

    [Fact]
    public void ParallelRouteVisualizationProjectionKeepsExactDijkstraRouteIdentity()
    {
        var graphData = new GalaxyGraph();
        graphData.AddLocation(new Location(2, "Haven", LocationKind.Colony, new(2, 0, 0), 10, 1, 0, 1, []));
        graphData.AddLocation(new Location(3, "Frontier", LocationKind.Planet, new(3, 0, 0), 10, 1, 0, 1, []));
        graphData.AddLocation(new Location(4, "New Colony", LocationKind.Colony, new(4, 0, 0), 10, 1, 0, 1, []));
        graphData.AddRoute(new Route(1, 4, 2, new(2, 2, 1, 0, 20, 1)));
        graphData.AddRoute(new Route(5, 4, 2, new(3, 3, 1, 0, 20, 1)));
        graphData.AddRoute(new Route(11, 2, 3, new(3, 3, 1, 0, 20, 1)));
        var snapshot = new ScenarioSnapshot("parallel-route-visualization", 1, graphData,
            Array.Empty<Spacecraft>(), Array.Empty<Mission>(), Array.Empty<Infrastructure>(),
            Array.Empty<DynamicEvent>(), 24);

        var result = RouteLabRun.Execute(snapshot, 4, 3, RouteMetric.Distance, RouteLabAlgorithm.Dijkstra);
        var projection = GalaxyGraphProjection.Create(snapshot);
        var parallelRoutes = projection.Edges.Where(x => x.Source == 4 && x.Target == 2).ToArray();

        Assert.Equal(new[] { 1, 11 }, result.Result.RouteIds);
        Assert.Equal(5d, result.Result.TotalCost);
        Assert.Equal(new[] { 1, 5 }, parallelRoutes.Select(x => x.Id));
        Assert.Equal(new[] { 2d, 3d }, parallelRoutes.Select(x => x.Distance));
    }

    [Fact]
    public void WebRoutingAdapterReturnsExistingAlgorithmResult()
    {
        var session = new ScenarioSession();
        var service = new ChronosWebService(session);
        var result = service.Route(session.Working, 1, 3, RouteMetric.Distance);

        Assert.True(result.IsReachable);
        Assert.Equal(5, result.TotalCost);
        Assert.Equal(new[] { 10, 11 }, result.RouteIds);
    }

    [Fact]
    public void WebAdapterReexecutesAgainstWorkingSnapshotForBaselineComparison()
    {
        var session = new ScenarioSession();
        var service = new ChronosWebService(session);
        var old = session.Working.GetRoute(10);
        var edit = session.Workspace.UpdateRoute(new Route(old.Id, old.OriginId, old.DestinationId,
            old.Metrics.WithAvailability(false), old.IsWormhole));
        Assert.True(edit.Succeeded);
        var baseline = service.Route(session.Baseline, 1, 3, RouteMetric.Distance);
        var working = service.Route(session.Working, 1, 3, RouteMetric.Distance);
        Assert.Equal(5, baseline.TotalCost);
        Assert.Equal(8, working.TotalCost);
        Assert.Equal(new[] { 12 }, working.RouteIds);
    }

    [Fact]
    public void WebSessionPagesAndAlgorithmAdapterObserveTheSameWorkingSnapshot()
    {
        var session = new ScenarioSession();
        var service = new ChronosWebService(session);
        var route = session.Working.GetRoute(10);
        Assert.True(session.Workspace.UpdateRoute(new Route(route.Id, route.OriginId, route.DestinationId,
            route.Metrics.WithAvailability(false), route.IsWormhole)).Changed);
        var sameWorkingSnapshot = session.Working;

        Assert.Same(session, service.Session);
        Assert.Same(sameWorkingSnapshot, session.Working);
        Assert.Equal(1, session.Working.Routes.Count(x => !x.Metrics.IsAvailable));
        Assert.False(GalaxyGraphProjection.Create(session.Working).Edges.Single(x => x.Id == 10).Available);
        var result = service.Route(session.Working, 1, 3, RouteMetric.Distance);
        Assert.Equal(8, result.TotalCost);
        Assert.Equal(new[] { 12 }, result.RouteIds);
    }

    [Fact]
    public void ScenarioJsonWebAdapterRoundTripsCompleteExample()
    {
        var service = new ChronosWebService(new ScenarioSession());
        var source = ScenarioExamples.CreateAll()["emergency-mission"];
        var serialized = service.SerializeScenario(source);
        var loaded = service.ParseScenario(serialized);
        Assert.Equal(source.Name, loaded.Name);
        Assert.Equal(source.Events.Count, loaded.Events.Count);
        Assert.Equal(source.Missions.Count, loaded.Missions.Count);
        Assert.Equal(serialized, service.SerializeScenario(loaded));
    }

    [Fact]
    public void PulseWebAdapterReturnsIndependentPreviewDiagnostics()
    {
        var service = new ChronosWebService(new ScenarioSession());
        var scenario = ScenarioExamples.CreateAll()["route-blocked"];
        var preview = service.Pulse(scenario, scenario.Events.Single().Id);
        Assert.IsType<PulseRepairResult>(preview);
        Assert.True(preview.Diagnostics.Elapsed >= TimeSpan.Zero);
    }
}
