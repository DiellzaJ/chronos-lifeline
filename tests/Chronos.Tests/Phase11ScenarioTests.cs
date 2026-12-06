using Chronos.Algorithms.Routing;
using Chronos.Algorithms.Scheduling;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Evaluation.Scenarios;
using System.Text;

namespace Chronos.Tests;

public sealed class Phase11ScenarioTests
{
    [Fact]
    public void WorkspaceEditChangesWorkingSnapshotAndResetRestoresBaseline()
    {
        var workspace = new ScenarioWorkspace(Fixture());
        var route = workspace.Working.GetRoute(10);
        var changed = new Route(route.Id, route.OriginId, route.DestinationId,
            route.Metrics.WithAvailability(false), route.IsWormhole);

        var result = workspace.UpdateRoute(changed);

        Assert.True(result.Succeeded);
        Assert.True(result.Changed);
        Assert.True(workspace.IsDirty);
        Assert.False(workspace.Working.GetRoute(10).Metrics.IsAvailable);
        Assert.True(workspace.Baseline.GetRoute(10).Metrics.IsAvailable);
        var reset = workspace.Reset();
        Assert.True(reset.Succeeded);
        Assert.True(reset.Changed);
        Assert.False(workspace.IsDirty);
        Assert.True(workspace.Working.GetRoute(10).Metrics.IsAvailable);
    }

    [Fact]
    public void NoOpAndResetNoOpDoNotAdvanceRevisionOrMarkScenarioChanged()
    {
        var workspace = new ScenarioWorkspace(Fixture());
        var route = workspace.Working.GetRoute(10);

        var noOp = workspace.UpdateRoute(new Route(route.Id, route.OriginId, route.DestinationId,
            route.Metrics, route.IsWormhole));
        var resetNoOp = workspace.Reset();

        Assert.True(noOp.Succeeded);
        Assert.False(noOp.Changed);
        Assert.True(resetNoOp.Succeeded);
        Assert.False(resetNoOp.Changed);
        Assert.Equal(0, workspace.Revision);
        Assert.False(workspace.IsDirty);
    }

    [Fact]
    public void InvalidScenarioEditRollsBackWithoutAdvancingRevision()
    {
        var workspace = new ScenarioWorkspace(Fixture(withEvent: true));
        var prior = workspace.Working;
        var revision = workspace.Revision;

        var result = workspace.SetHorizon(1);

        Assert.False(result.Succeeded);
        Assert.Contains("outside", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(revision, workspace.Revision);
        Assert.Same(prior, workspace.Working);
    }

    [Fact]
    public void ScenarioJsonRoundTripsEverySupportedEventAndDeterministically()
    {
        var graph = CreateGraph();
        var eventMission = new Mission(2, 1, 3, ResourceType.Food, 1, 20, 2, 1);
        var events = new DynamicEvent[]
        {
            new RouteChangedEvent(1, 1, 0.5, 12, RouteChangeReason.MetricsChanged, graph.GetRoute(12).Metrics),
            new ShipIncidentEvent(2, 2, 1, 5, ShipIncident.MechanicalFailure),
            new ResourceChangedEvent(3, 3, 0.5, 1, new(ResourceType.Food, 5, 20, 1, 1)),
            new PopulationChangedEvent(4, 4, 0.2, 1, 11),
            new ColonyDiscoveredEvent(5, 5, 0.8, new Location(4, "New", LocationKind.Colony, default, 0, 0, 0, 0, [])),
            new MissionGeneratedEvent(6, 6, 0.9, eventMission)
        };
        var scenario = new ScenarioSnapshot("Full roundtrip", 7, graph,
            [Ship()], [Mission()], [Infrastructure()], events, 24);

        var first = ScenarioJson.Serialize(scenario);
        var loaded = ScenarioJson.Parse(System.Text.Encoding.UTF8.GetString(first));
        var second = ScenarioJson.Serialize(loaded);

        Assert.Equal(first, second);
        Assert.Equal(6, loaded.Events.Count);
        Assert.IsType<RouteChangedEvent>(loaded.Events[0]);
        Assert.IsType<ShipIncidentEvent>(loaded.Events[1]);
        Assert.IsType<ResourceChangedEvent>(loaded.Events[2]);
        Assert.IsType<PopulationChangedEvent>(loaded.Events[3]);
        Assert.IsType<ColonyDiscoveredEvent>(loaded.Events[4]);
        Assert.IsType<MissionGeneratedEvent>(loaded.Events[5]);
        Assert.Equal(RouteChangeReason.MetricsChanged, Assert.IsType<RouteChangedEvent>(loaded.Events[0]).Reason);
    }

    [Fact]
    public void ScenarioJsonRejectsUnknownEventDiscriminatorAndMissingCollections()
    {
        var json = ScenarioJson.SerializeText(Fixture(withEvent: true));
        var withUnknown = json.Replace("\"type\": \"populationChanged\"", "\"type\": \"teleport\"", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => ScenarioJson.Parse(withUnknown));
        Assert.Throws<InvalidDataException>(() => ScenarioJson.Parse("{\"formatVersion\":1,\"name\":\"bad\"}"));
    }

    [Fact]
    public void ModifiedRouteIsUsedByActualDijkstraRunner()
    {
        var scenario = Fixture();
        var original = ScenarioExecutionService.Route(scenario, 1, 3, RouteMetric.Distance);
        var workspace = new ScenarioWorkspace(scenario);
        var route = workspace.Working.GetRoute(10);
        Assert.True(workspace.UpdateRoute(new Route(10, 1, 2, route.Metrics.WithAvailability(false))).Succeeded);

        var changed = ScenarioExecutionService.Route(workspace.Working, 1, 3, RouteMetric.Distance);

        Assert.Equal(new[] { 10, 11 }, original.RouteIds);
        Assert.Equal(new[] { 12 }, changed.RouteIds);
    }

    [Fact]
    public void InventoryEditChangesForecastAndFutureRouteEventLeavesInitialGraphUntouched()
    {
        var scenario = Fixture();
        var workspace = new ScenarioWorkspace(scenario);
        var location = workspace.Working.GetLocation(1);
        var oldFood = location.Resources[ResourceType.Food];
        var updatedFood = new ResourceInventory(ResourceType.Food, 0, oldFood.StorageCapacity,
            0, 2, oldFood.Importance, oldFood.IsAvailable);
        var updatedLocation = new Location(location.Id, location.Name, location.Kind, location.Position,
            location.Population, location.TechnologyLevel, location.DefenseLevel, location.StrategicImportance,
            location.Resources.Values.Where(x => x.Type != ResourceType.Food).Append(updatedFood));
        Assert.True(workspace.UpdateLocation(updatedLocation).Changed);
        var beforeForecast = ScenarioExecutionService.Forecast(scenario, 1, ResourceType.Food, 12);
        var afterForecast = ScenarioExecutionService.Forecast(workspace.Working, 1, ResourceType.Food, 12);

        Assert.NotEqual(beforeForecast.Projection.Stock, afterForecast.Projection.Stock);
        Assert.True(workspace.Working.GetRoute(10).Metrics.IsAvailable);
        Assert.Equal(new[] { 10, 11 }, ScenarioExecutionService.Route(workspace.Working, 1, 3, RouteMetric.Distance).RouteIds);

        var routeMetrics = workspace.Working.GetRoute(10).Metrics.WithAvailability(false);
        var scheduled = workspace.AddEvent(new RouteChangedEvent(100, 12, 1, 10, RouteChangeReason.Blocked, routeMetrics));

        Assert.True(scheduled.Changed);
        Assert.True(workspace.Working.GetRoute(10).Metrics.IsAvailable);
        Assert.Equal(new[] { 10, 11 }, ScenarioExecutionService.Route(workspace.Working, 1, 3, RouteMetric.Distance).RouteIds);
        var result = ScenarioExecutionService.Simulate(workspace.Working);
        Assert.Equal(1, result.Statistics.DynamicEventsHandled);
        Assert.Contains(result.Checkpoints, x => x.EventId == 100);
        Assert.True(workspace.Working.GetRoute(10).Metrics.IsAvailable);
    }

    [Fact]
    public void ShipCapacityReductionMakesPreviouslyFeasibleMissionUnscheduled()
    {
        var scenario = Fixture();
        var before = ScenarioExecutionService.Schedule(scenario).Improved;
        var workspace = new ScenarioWorkspace(scenario);
        Assert.True(workspace.UpdateSpacecraft(new Spacecraft(5, "Ship", 1, 3, 20, 20,
            1, 0, 1, 0)).Succeeded);

        var after = ScenarioExecutionService.Schedule(workspace.Working).Improved;

        Assert.Single(before.Assignments);
        Assert.Empty(after.Assignments);
        Assert.Equal(MissionScheduleFailure.NoFeasibleRoute, Assert.Single(after.Unscheduled).Reason);
    }

    [Fact]
    public void InsufficientCargoExampleIsNotBlockedByStockOrStorage()
    {
        var scenario = ScenarioExamples.CreateAll()["insufficient-ship-cargo"];
        var mission = Assert.Single(scenario.Missions);
        var ship = Assert.Single(scenario.Spacecraft);
        var source = scenario.GetLocation(mission.OriginId).Resources[mission.CargoType];
        var destination = scenario.GetLocation(mission.DestinationId).Resources[mission.CargoType];

        Assert.True(mission.CargoAmount > ship.CargoCapacity);
        Assert.True(source.Stock >= mission.CargoAmount);
        Assert.True(destination.Stock + mission.CargoAmount <= destination.StorageCapacity);
        Assert.Equal(MissionScheduleFailure.NoFeasibleRoute,
            Assert.Single(ScenarioExecutionService.Schedule(scenario).Improved.Unscheduled).Reason);
    }

    [Fact]
    public void SeparatePulsePreviewAppliesRouteEventAndReportsRepair()
    {
        var graph = CreateGraph();
        var ships = new[] { Ship(5, ShipCapabilities.Medical), Ship(6, ShipCapabilities.HazardShielding, location: 2) };
        var missions = new[] { Mission(1, 2, ResourceType.Food, ShipCapabilities.Medical),
            Mission(2, 3, ResourceType.Medicine, ShipCapabilities.HazardShielding, origin: 2) };
        var scenario = new ScenarioSnapshot("PULSE test", 1, graph, ships, missions, [],
            [new RouteChangedEvent(1, 0, 1, 10, RouteChangeReason.Blocked,
                graph.GetRoute(10).Metrics.WithAvailability(false))], 24);

        var result = ScenarioExecutionService.PulsePreview(scenario, 1);

        Assert.True(result.Diagnostics.UsedLocalizedRepair);
        Assert.Single(result.Plan.Assignments);
        Assert.True(result.Diagnostics.PreservedMissions == 1,
            $"seeded={result.Diagnostics.SeededMissions}; affected={result.Diagnostics.AffectedMissions}; preserved={result.Diagnostics.PreservedMissions}; fallback={result.Diagnostics.FallbackReason}; assigned={result.Plan.Assignments.Count}; previous={string.Join(';', MissionScheduler.Schedule(graph, ships, missions, new MissionSchedulingOptions()).Improved.Assignments.Select(a => $"{a.Mission.Id}/{a.SpacecraftId}/{string.Join(',', a.DeliveryLeg.RouteIds)}"))}");
        Assert.True(scenario.GetRoute(10).Metrics.IsAvailable); // preview used a clone
    }

    [Fact]
    public void InteractiveConsoleAcceptsEditsRunsAndStopsAtEof()
    {
        var output = new StringBuilder();
        using var input = new StringReader("route-availability 100 false\nrun route 10 20 distance\ncompare route 10 20 distance\nlist routes 0 1\n");
        using var writer = new StringWriter(output);

        var exitCode = InteractiveScenarioConsole.Run(input, writer);

        Assert.Equal(0, exitCode);
        Assert.Contains("Updated; revision 1", output.ToString());
        Assert.Contains("Unreachable", output.ToString());
        Assert.Contains("baseline: reachable=True", output.ToString());
        Assert.True(output.ToString().IndexOf("Input differences:", StringComparison.Ordinal) <
            output.ToString().IndexOf("baseline: reachable=", StringComparison.Ordinal));
        Assert.Contains("100: 10->20, available False", output.ToString());
    }

    private static ScenarioSnapshot Fixture(bool withEvent = false)
    {
        var graph = CreateGraph();
        return new ScenarioSnapshot("Fixture", 1, graph, [Ship()], [Mission()], [Infrastructure()],
            withEvent ? [new PopulationChangedEvent(99, 5, 0.2, 1, 10)] : [], 24);
    }

    private static GalaxyGraph CreateGraph()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Loc(1, 20)); graph.AddLocation(Loc(2, 0)); graph.AddLocation(Loc(3, 0));
        graph.AddRoute(new Route(10, 1, 2, new(1, 1, 1, 0.1, 20, 1)));
        graph.AddRoute(new Route(11, 2, 3, new(1, 1, 1, 0.1, 20, 1)));
        graph.AddRoute(new Route(12, 1, 3, new(10, 1, 1, 0.2, 20, 1)));
        return graph;
    }

    private static Location Loc(int id, double food) => new(id, $"L{id}", LocationKind.Planet,
        new(id, 0, 0), 10, 1, 1, 1, [new(ResourceType.Food, food, 100, 0, 0), new(ResourceType.Medicine, 20, 100, 0, 0)]);
    private static Spacecraft Ship(int id = 5, ShipCapabilities caps = ShipCapabilities.None, int location = 1) => new(id, $"S{id}", location, 10, 20, 20, 1, 0, 1, 0, caps);
    private static Mission Mission(int id = 1, int destination = 3, ResourceType type = ResourceType.Food,
        ShipCapabilities caps = ShipCapabilities.None, int origin = 1) => new(id, origin, destination,
        type, 5, 24, 3, 1, caps);
    private static Infrastructure Infrastructure() => new(1, "Farm", 1, InfrastructureKind.Farm,
        10, 2, 0, 0, 1, new Dictionary<ResourceType, double> { [ResourceType.Food] = 1 });
}
