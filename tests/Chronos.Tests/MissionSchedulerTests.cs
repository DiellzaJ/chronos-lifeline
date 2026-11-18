using Chronos.Algorithms.Routing;
using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Examples;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class MissionSchedulerTests
{
    [Fact]
    public void ExampleMissionGetsAFeasibleScheduleWithoutMutatingSnapshots()
    {
        var example = ExampleGalaxy.Create();
        var originalFuel = example.Spacecraft[0].CurrentFuel;
        var originalStock = example.Graph.GetLocation(10).Resources[ResourceType.Medicine].Stock;
        var report = MissionScheduler.Schedule(example.Graph, example.Spacecraft, example.Missions);
        var assignment = Assert.Single(report.Improved.Assignments);
        Assert.Equal(1, assignment.SpacecraftId);
        Assert.Equal(new[] { 100 }, assignment.DeliveryLeg.RouteIds);
        Assert.Equal(15, assignment.ArrivalHours);
        Assert.InRange(assignment.ArrivalHours, 0, assignment.Mission.DeadlineHours);
        Assert.Empty(report.Improved.Unscheduled);
        Assert.Equal(originalFuel, example.Spacecraft[0].CurrentFuel);
        Assert.Equal(originalStock, example.Graph.GetLocation(10).Resources[ResourceType.Medicine].Stock);
    }

    [Fact]
    public void ShipCanRepositionEmptyThenDeliverWithCombinedFuelAndDeadlineChecks()
    {
        var graph = GraphWithInventories([0, 1, 2], sourceStock: 10);
        graph.AddRoute(new(1, 1, 0, new(1, 1, 2, 0, 0, 1)));
        graph.AddRoute(new(2, 0, 2, new(1, 1, 3, 0, 5, 1)));
        var ship = Ship(4, 1, fuel: 5);
        var mission = Mission(1, 0, 2, 4, deadline: 3);
        var scheduled = MissionScheduler.Schedule(graph, [ship], [mission], Options()).Improved;
        var assignment = Assert.Single(scheduled.Assignments);
        Assert.Equal(new[] { 1 }, assignment.PositioningLeg!.RouteIds);
        Assert.Equal(new[] { 2 }, assignment.DeliveryLeg.RouteIds);
        Assert.Equal(1, assignment.DepartureHours);
        Assert.Equal(2, assignment.ArrivalHours);
        Assert.Equal(5, assignment.DeliveryLeg.Totals.Fuel + assignment.PositioningLeg.Totals.Fuel);
        Assert.Equal(0.99, assignment.Reliability);

        var insufficientFuel = MissionScheduler.Schedule(graph, [Ship(4, 1, fuel: 4)], [mission], Options()).Improved;
        Assert.Empty(insufficientFuel.Assignments);
        Assert.Equal(MissionScheduleFailure.NoFeasibleRoute, Assert.Single(insufficientFuel.Unscheduled).Reason);
    }

    [Fact]
    public void SequentialMissionsAdvanceShipTimeLocationAndFuel()
    {
        var graph = GraphWithInventories([0, 1], sourceStock: 20);
        graph.AddRoute(new(1, 0, 1, new(1, 1, 2, 0, 5, 1)));
        graph.AddRoute(new(2, 1, 0, new(1, 1, 2, 0, 5, 1)));
        var ship = Ship(1, 0, fuel: 10);
        var missions = new[] { Mission(1, 0, 1, 1, deadline: 3), Mission(2, 0, 1, 1, deadline: 5) };
        var assignments = MissionScheduler.Schedule(graph, [ship], missions, Options(maxImprovementAttempts: 0)).Improved.Assignments;
        Assert.Equal(2, assignments.Count);
        Assert.Equal(0, assignments[0].DepartureHours);
        Assert.Equal(1, assignments[0].ArrivalHours);
        Assert.Equal(2, assignments[1].DepartureHours);
        Assert.Equal(3, assignments[1].ArrivalHours);
        Assert.Equal(new[] { 1 }, assignments[0].DeliveryLeg.RouteIds);
        Assert.Equal(new[] { 2 }, assignments[1].PositioningLeg!.RouteIds);
        Assert.Equal(new[] { 1 }, assignments[1].DeliveryLeg.RouteIds);
        Assert.Equal(6, assignments.Sum(assignment => assignment.DeliveryLeg.Totals.Fuel +
            (assignment.PositioningLeg?.Totals.Fuel ?? 0)));
    }

    [Fact]
    public void MinimumReliabilityAppliesToRepositionAndDeliveryTogether()
    {
        var graph = GraphWithInventories([0, 1, 2], sourceStock: 10);
        graph.AddRoute(new(1, 1, 0, new(1, 1, 1, 0, 0, 0.8)));
        graph.AddRoute(new(2, 0, 2, new(1, 1, 1, 0, 5, 0.8)));
        var mission = Mission(1, 0, 2, 1);
        var ship = Ship(1, 1, fuel: 10);
        var strict = MissionScheduler.Schedule(graph, [ship], [mission],
            new MissionSchedulingOptions(minimumReliability: 0.7)).Improved;
        Assert.Empty(strict.Assignments);
        var permissive = MissionScheduler.Schedule(graph, [ship], [mission],
            new MissionSchedulingOptions(minimumReliability: 0.6)).Improved;
        Assert.Equal(0.99 * 0.8 * 0.8, Assert.Single(permissive.Assignments).Reliability);
    }

    [Fact]
    public void SourceStockAndDestinationStorageAreReservedAcrossMissions()
    {
        var graph = GraphWithInventories([0, 1], sourceStock: 10, destinationCapacity: 10);
        graph.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        var ships = new[] { Ship(1, 0, fuel: 10), Ship(2, 0, fuel: 10) };
        var missions = new[] { Mission(1, 0, 1, 6), Mission(2, 0, 1, 6) };
        var result = MissionScheduler.Schedule(graph, ships, missions, Options(maxImprovementAttempts: 0)).Improved;
        Assert.Single(result.Assignments);
        Assert.Equal(6, result.Assignments[0].ReservedCargo);
        Assert.Equal(MissionScheduleFailure.InsufficientSourceStock, Assert.Single(result.Unscheduled).Reason);
    }

    [Fact]
    public void DestinationCapacityCanBeTheLimitingReservation()
    {
        var graph = GraphWithInventories([0, 1], sourceStock: 20, destinationCapacity: 10);
        graph.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        var result = MissionScheduler.Schedule(graph, [Ship(1, 0, fuel: 10), Ship(2, 0, fuel: 10)],
            [Mission(1, 0, 1, 6), Mission(2, 0, 1, 6)], Options(maxImprovementAttempts: 0)).Improved;
        Assert.Single(result.Assignments);
        Assert.Equal(MissionScheduleFailure.InsufficientDestinationStorage, Assert.Single(result.Unscheduled).Reason);
    }

    [Fact]
    public void BestFitAssignmentImprovesOnFirstFeasibleShipBaseline()
    {
        var graph = GraphWithInventories([0, 1], sourceStock: 10);
        graph.AddRoute(new(1, 0, 1, new(10, 1, 1, 0, 10, 1)));
        var slow = Ship(1, 0, fuel: 10, speed: 1);
        var fast = Ship(2, 0, fuel: 10, speed: 10);
        var report = MissionScheduler.Schedule(graph, [fast, slow], [Mission(1, 0, 1, 1)], Options(maxImprovementAttempts: 0));
        Assert.Equal(1, Assert.Single(report.FirstFeasibleBaseline.Assignments).SpacecraftId);
        Assert.Equal(2, Assert.Single(report.Improved.Assignments).SpacecraftId);
        Assert.True(report.Improved.TotalRouteScore < report.FirstFeasibleBaseline.TotalRouteScore);
    }

    [Fact]
    public void FeasibleAssignmentsExposeTruncatedRouteSearchAlternatives()
    {
        var graph = GraphWithInventories([0, 1], sourceStock: 10);
        graph.AddRoute(new(1, 0, 1, new(1, 1, 5, 0, 10, 1)));
        graph.AddRoute(new(2, 0, 1, new(5, 5, 1, 0, 10, 1)));
        var routeOptions = new RouteSearchOptions(maxLabelsPerVertex: 8, maxGeneratedLabels: 100,
            maxExpandedLabels: 100, maxRoutes: 1);
        var result = MissionScheduler.Schedule(graph, [Ship(1, 0, fuel: 10)], [Mission(1, 0, 1, 1)],
            new MissionSchedulingOptions(new RouteObjective(distanceWeight: 0, timeWeight: 1), routeOptions,
                maxImprovementAttempts: 0)).Improved;
        Assert.True(Assert.Single(result.Assignments).RouteSearchIncomplete);
    }

    [Fact]
    public void BoundedOrderRepairCanPromoteHigherUtilityMissionAndRechecksReservations()
    {
        var graph = GraphWithInventories([0, 1, 2], sourceStock: 1);
        graph.GetLocation(2); // Both destinations carry the same resource and have independent storage.
        graph.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        graph.AddRoute(new(2, 0, 2, new(1, 1, 1, 0, 10, 1)));
        var ships = new[] { Ship(1, 0, fuel: 10), Ship(2, 0, fuel: 10) };
        var urgent = Mission(1, 0, 1, 1, priority: 10, importance: 1);
        var valuable = Mission(2, 0, 2, 1, priority: 1, importance: 100);
        var report = MissionScheduler.Schedule(graph, ships, [urgent, valuable], Options(maxImprovementAttempts: 8));
        Assert.Equal(1, Assert.Single(report.FirstFeasibleBaseline.Assignments).Mission.Id);
        Assert.Equal(2, Assert.Single(report.Improved.Assignments).Mission.Id);
        Assert.Equal(200, report.Improved.TotalMissionUtility);
        Assert.True(report.Improved.Statistics.ImprovementAttempts > 0);
        Assert.True(report.Improved.Statistics.AcceptedImprovements > 0);
        Assert.Equal(MissionScheduleFailure.InsufficientSourceStock, Assert.Single(report.Improved.Unscheduled).Reason);
    }

    [Fact]
    public void HardShipRouteAndMissionConstraintsProduceExplicitUnscheduledReasons()
    {
        var graph = GraphWithInventories([0, 1], sourceStock: 20);
        graph.AddRoute(new(1, 0, 1, new(10, 1, 20, 0, 4, 1)));
        var cargoTooLarge = Mission(1, 0, 1, 5);
        var lowFuel = MissionScheduler.Schedule(graph, [Ship(1, 0, fuel: 19)], [cargoTooLarge], Options()).Improved;
        Assert.Equal(MissionScheduleFailure.NoFeasibleRoute, Assert.Single(lowFuel.Unscheduled).Reason);
        var lowCapacity = MissionScheduler.Schedule(graph, [Ship(1, 0, fuel: 30, cargoCapacity: 4)], [cargoTooLarge], Options()).Improved;
        Assert.Equal(MissionScheduleFailure.NoFeasibleRoute, Assert.Single(lowCapacity.Unscheduled).Reason);
        var noShip = MissionScheduler.Schedule(graph, [], [cargoTooLarge], Options()).Improved;
        Assert.Equal(MissionScheduleFailure.NoCapableShip, Assert.Single(noShip.Unscheduled).Reason);
        var wrongState = new Mission(2, 0, 1, ResourceType.Food, 1, 100, 1, 1, state: MissionState.Completed);
        var skipped = MissionScheduler.Schedule(graph, [Ship(1, 0, fuel: 30)], [wrongState], Options()).Improved;
        Assert.Equal(MissionScheduleFailure.NotAwaitingExecution, Assert.Single(skipped.Unscheduled).Reason);
    }

    [Fact]
    public void CapabilitiesUnavailableRoutesAndDeadlinesAreRespected()
    {
        var graph = GraphWithInventories([0, 1], sourceStock: 20);
        graph.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        var medical = new Mission(1, 0, 1, ResourceType.Food, 1, 10, 1, 1, ShipCapabilities.Medical);
        var incapable = MissionScheduler.Schedule(graph, [Ship(1, 0, fuel: 10)], [medical], Options()).Improved;
        Assert.Equal(MissionScheduleFailure.NoCapableShip, Assert.Single(incapable.Unscheduled).Reason);
        graph.SetRouteAvailability(1, false);
        var unavailable = MissionScheduler.Schedule(graph,
            [new Spacecraft(1, "S1", 0, 10, 100, 10, 10, 0, 0.99, 1, ShipCapabilities.Medical)],
            [medical], Options()).Improved;
        Assert.Equal(MissionScheduleFailure.NoFeasibleRoute, Assert.Single(unavailable.Unscheduled).Reason);
        graph.SetRouteAvailability(1, true);
        var late = MissionScheduler.Schedule(graph,
            [new Spacecraft(1, "S1", 0, 10, 100, 10, 10, 0, 0.99, 1, ShipCapabilities.Medical)],
            [new Mission(2, 0, 1, ResourceType.Food, 1, 0.5, 1, 1)], Options()).Improved;
        Assert.Equal(MissionScheduleFailure.NoFeasibleRoute, Assert.Single(late.Unscheduled).Reason);
    }

    [Fact]
    public void MissingUnavailableAndInsufficientInventoriesAreHardFailures()
    {
        var graph = GraphWithInventories([0, 1], sourceStock: 0);
        graph.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        var mission = Mission(1, 0, 1, 1);
        Assert.Equal(MissionScheduleFailure.InsufficientSourceStock,
            Assert.Single(MissionScheduler.Schedule(graph, [Ship(1, 0, fuel: 10)], [mission], Options()).Improved.Unscheduled).Reason);
        var unavailable = GraphWithInventories([0, 1], sourceStock: 5, sourceAvailable: false);
        unavailable.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        Assert.Equal(MissionScheduleFailure.SourceUnavailable,
            Assert.Single(MissionScheduler.Schedule(unavailable, [Ship(1, 0, fuel: 10)], [mission], Options()).Improved.Unscheduled).Reason);
        var missingDestination = new GalaxyGraph();
        missingDestination.AddLocation(Location(0, 5, 10));
        missingDestination.AddLocation(Location(1, 0, 10, includeResource: false));
        missingDestination.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        Assert.Equal(MissionScheduleFailure.MissingDestinationInventory,
            Assert.Single(MissionScheduler.Schedule(missingDestination, [Ship(1, 0, fuel: 10)], [mission], Options()).Improved.Unscheduled).Reason);
    }

    [Fact]
    public void ResultsAreDeterministicReadOnlyAndValidateInputs()
    {
        var graph = GraphWithInventories([0, 1], sourceStock: 10);
        graph.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        var ships = new[] { Ship(2, 0, fuel: 10), Ship(1, 0, fuel: 10) };
        var missions = new[] { Mission(2, 0, 1, 1), Mission(1, 0, 1, 1) };
        var first = MissionScheduler.Schedule(graph, ships, missions, Options(maxImprovementAttempts: 0)).Improved;
        var second = MissionScheduler.Schedule(graph, ships, missions, Options(maxImprovementAttempts: 0)).Improved;
        Assert.Equal(first.Assignments.Select(item => (item.Mission.Id, item.SpacecraftId)),
            second.Assignments.Select(item => (item.Mission.Id, item.SpacecraftId)));
        Assert.Throws<NotSupportedException>(() => ((IList<MissionAssignment>)first.Assignments).Clear());
        Assert.Throws<ArgumentException>(() => MissionScheduler.Schedule(graph, [ships[0], ships[0]], missions));
        Assert.Throws<ArgumentException>(() => MissionScheduler.Schedule(graph, ships, [missions[0], missions[0]]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MissionSchedulingOptions(minimumReliability: 1.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MissionSchedulingOptions(maxImprovementAttempts: -1));
        Assert.Throws<ArgumentNullException>(() => MissionScheduler.Schedule(null!, ships, missions));
    }

    private static GalaxyGraph GraphWithInventories(int[] ids, double sourceStock, double destinationCapacity = 20,
        bool sourceAvailable = true)
    {
        var graph = new GalaxyGraph();
        foreach (var id in ids)
            graph.AddLocation(id == ids[0]
                ? Location(id, sourceStock, 100, sourceAvailable)
                : Location(id, 0, destinationCapacity));
        return graph;
    }

    private static Location Location(int id, double food, double capacity, bool available = true, bool includeResource = true) =>
        new(id, $"P{id}", LocationKind.Planet, default, 0, 0, 0, 1,
            includeResource ? [new(ResourceType.Food, food, capacity, 0, 0, 1, available)] : []);

    private static Spacecraft Ship(int id, int location, double fuel, double speed = 10, double cargoCapacity = 10) =>
        new(id, $"S{id}", location, cargoCapacity, 100, fuel, speed, 0, 0.99, 1);

    private static Mission Mission(int id, int origin, int destination, double cargo, double deadline = 100,
        int priority = 1, double importance = 1) =>
        new(id, origin, destination, ResourceType.Food, cargo, deadline, priority, importance);

    private static MissionSchedulingOptions Options(int maxImprovementAttempts = 4) =>
        new(new RouteObjective(distanceWeight: 0, timeWeight: 1, timeScaleHours: 1),
            new RouteSearchOptions(maxLabelsPerVertex: 8, maxGeneratedLabels: 1000,
                maxExpandedLabels: 1000, maxRoutes: 4), maxImprovementAttempts: maxImprovementAttempts);
}
