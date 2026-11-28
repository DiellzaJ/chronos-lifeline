using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Pulse;
using Xunit;

namespace Chronos.Tests;

public sealed class PulseReplannerTests
{
    [Fact]
    public void RouteEventRepairsOnlyDependentMissionAndRetainsIndependentAssignment()
    {
        var (graph, ships, missions) = IndependentFixture();
        var previous = MissionScheduler.Schedule(graph, ships, missions).Improved;
        Assert.Equal(2, previous.Assignments.Count);
        var retained = previous.Assignments.Single(item => item.Mission.Id == 2);
        var changed = graph.GetRoute(100).Metrics;
        var item = new RouteChangedEvent(7, 0, 0.5, 100, RouteChangeReason.MetricsChanged,
            new RouteMetrics(changed.Distance, changed.TravelTimeHours, changed.FuelConsumption,
                0.4, changed.MaximumCapacity, changed.Reliability));
        graph.UpdateRouteMetrics(item.RouteId, item.NewMetrics);

        var result = PulseReplanner.Replan(graph, ships, missions, previous, item, 0);

        Assert.True(result.Diagnostics.UsedLocalizedRepair);
        Assert.Equal(PulseFallbackReason.None, result.Diagnostics.FallbackReason);
        Assert.Equal(1, result.Diagnostics.SeededMissions);
        Assert.Equal(1, result.Diagnostics.AffectedMissions);
        Assert.Equal(1, result.Diagnostics.PreservedMissions);
        Assert.Contains(result.Plan.Assignments, assignment => assignment.Mission.Id == 2 &&
            assignment.SpacecraftId == retained.SpacecraftId &&
            assignment.DeliveryLeg.RouteIds.SequenceEqual(retained.DeliveryLeg.RouteIds));
        Assert.Contains(result.Plan.Assignments, assignment => assignment.Mission.Id == 1);
        Assert.Equal(graph.Revision, result.Plan.GraphRevision);
    }

    [Fact]
    public void DependencyClosureIncludesSameShipChainAndRegretPrioritizesFamineMission()
    {
        var (graph, ships, missions) = SharedShipFixture();
        var previous = MissionScheduler.ScheduleFirstFeasible(graph, ships, missions,
            new MissionSchedulingOptions(maxImprovementAttempts: 0));
        Assert.Equal(new[] { 1, 2 }, previous.Assignments.OrderBy(item => item.DepartureHours)
            .Select(item => item.Mission.Id));
        var replacement = graph.GetLocation(1).Resources[ResourceType.Medicine];
        var item = new ResourceChangedEvent(4, 0, 0.2, 1, replacement);
        var options = new PulseRepairOptions(new MissionSchedulingOptions(maxImprovementAttempts: 0));

        var result = PulseReplanner.Replan(graph, ships, missions, previous, item, 0, options);

        Assert.True(result.Diagnostics.UsedLocalizedRepair);
        Assert.Equal(1, result.Diagnostics.SeededMissions);
        Assert.Equal(2, result.Diagnostics.AffectedMissions);
        Assert.True(result.Diagnostics.TotalRegretPoints > 0);
        Assert.Equal(2, result.Plan.Assignments.Count);
        Assert.Equal(2, result.Plan.Assignments.OrderBy(item => item.DepartureHours).First().Mission.Id);
    }

    [Fact]
    public void ExceedingClosureLimitFallsBackToCompleteReoptimization()
    {
        var (graph, ships, missions) = SharedShipFixture();
        var previous = MissionScheduler.ScheduleFirstFeasible(graph, ships, missions,
            new MissionSchedulingOptions(maxImprovementAttempts: 0));
        var resource = graph.GetLocation(1).Resources[ResourceType.Medicine];
        var item = new ResourceChangedEvent(5, 0, 0, 1, resource);

        var result = PulseReplanner.Replan(graph, ships, missions, previous, item, 0,
            new PulseRepairOptions(new MissionSchedulingOptions(maxImprovementAttempts: 0),
                maximumAffectedMissions: 8, maximumDependencyExpansions: 1));

        Assert.False(result.Diagnostics.UsedLocalizedRepair);
        Assert.Equal(PulseFallbackReason.DependencyBudgetExceeded, result.Diagnostics.FallbackReason);
        Assert.Equal(2, result.Plan.Assignments.Count);
    }

    [Fact]
    public void OversizedAffectedSetFallsBackInsteadOfTruncatingTheRepair()
    {
        var (graph, ships, missions) = SharedShipFixture();
        var previous = MissionScheduler.ScheduleFirstFeasible(graph, ships, missions,
            new MissionSchedulingOptions(maxImprovementAttempts: 0));
        var resource = graph.GetLocation(1).Resources[ResourceType.Medicine];
        var item = new ResourceChangedEvent(6, 0, 0, 1, resource);

        var result = PulseReplanner.Replan(graph, ships, missions, previous, item, 0,
            new PulseRepairOptions(new MissionSchedulingOptions(maxImprovementAttempts: 0),
                maximumAffectedMissions: 1, maximumDependencyExpansions: 8));

        Assert.False(result.Diagnostics.UsedLocalizedRepair);
        Assert.Equal(PulseFallbackReason.AffectedSetTooLarge, result.Diagnostics.FallbackReason);
        Assert.Equal(2, result.Plan.Assignments.Count);
    }

    [Fact]
    public void AnyPreviouslyUnscheduledPendingMissionForcesGlobalFallback()
    {
        var (graph, ships, missions) = IndependentFixture();
        graph.AddLocation(Location(4, []));
        var missing = new Mission(3, 1, 4, ResourceType.Water, 1, 20, 0, 1);
        var all = missions.Append(missing).ToArray();
        var previous = MissionScheduler.Schedule(graph, ships, all).Improved;
        Assert.Contains(previous.Unscheduled, item => item.Mission.Id == 3);
        var item = new PopulationChangedEvent(9, 1, 0.1, 2, 5);

        var result = PulseReplanner.Replan(graph, ships, all, previous, item, 1);

        Assert.False(result.Diagnostics.UsedLocalizedRepair);
        Assert.Equal(PulseFallbackReason.NewOrUnscheduledMission, result.Diagnostics.FallbackReason);
    }

    [Fact]
    public void ComparisonReportsGreedyGlobalAndPulseQualityRuntimeAndManagedAllocation()
    {
        var (graph, ships, missions) = IndependentFixture();
        var previous = MissionScheduler.Schedule(graph, ships, missions).Improved;
        var metrics = graph.GetRoute(100).Metrics;
        var item = new RouteChangedEvent(10, 0, 0.3, 100, RouteChangeReason.MetricsChanged,
            new RouteMetrics(metrics.Distance + 1, metrics.TravelTimeHours, metrics.FuelConsumption,
                metrics.Risk, metrics.MaximumCapacity, metrics.Reliability));
        graph.UpdateRouteMetrics(item.RouteId, item.NewMetrics);

        var result = PulseReplanner.Compare(graph, ships, missions, previous, item, 0);

        Assert.Equal(2, result.BlindGreedyPlan.Assignments.Count);
        Assert.Equal(2, result.FullReoptimizationPlan.Assignments.Count);
        Assert.Equal(2, result.PulsePlan.Plan.Assignments.Count);
        Assert.True(result.BlindGreedyMetrics.ManagedAllocatedBytes > 0);
        Assert.True(result.FullReoptimizationMetrics.ManagedAllocatedBytes > 0);
        Assert.True(result.PulseMetrics.ManagedAllocatedBytes > 0);
        Assert.True(result.BlindGreedyMetrics.Elapsed >= TimeSpan.Zero);
        Assert.True(result.FullReoptimizationMetrics.Elapsed >= TimeSpan.Zero);
        Assert.True(result.PulseMetrics.Elapsed >= TimeSpan.Zero);
    }

    [Fact]
    public void NoAffectedDependencyKeepsPlanAndRefreshesGraphRevision()
    {
        var (graph, ships, missions) = IndependentFixture();
        var previous = MissionScheduler.Schedule(graph, ships, missions).Improved;
        var discoveredLocation = new Location(99, "Colony 99", LocationKind.Colony,
            default, 0, 0, 0, 0, []);
        graph.AddLocation(discoveredLocation);
        var discovered = new ColonyDiscoveredEvent(2, 1, 0, discoveredLocation);

        var result = PulseReplanner.Replan(graph, ships, missions, previous, discovered, 0);

        Assert.True(result.Diagnostics.UsedLocalizedRepair);
        Assert.Equal(previous.Assignments.Count, result.Plan.Assignments.Count);
        Assert.Empty(result.Plan.Assignments.Except(previous.Assignments));
        Assert.Equal(graph.Revision, result.Plan.GraphRevision);
        Assert.Equal(0, result.Diagnostics.AffectedMissions);
    }

    [Fact]
    public void NoOpValidationRejectsRetainedAssignmentWhoseRouteMetricsBecameInfeasible()
    {
        var (graph, ships, missions) = IndependentFixture();
        var previous = MissionScheduler.Schedule(graph, ships, missions).Improved;
        var metrics = graph.GetRoute(200).Metrics;
        graph.UpdateRouteMetrics(200, new RouteMetrics(metrics.Distance, 200, metrics.FuelConsumption,
            metrics.Risk, metrics.MaximumCapacity, metrics.Reliability));
        var discoveredLocation = new Location(99, "Colony 99", LocationKind.Colony,
            default, 0, 0, 0, 0, []);
        graph.AddLocation(discoveredLocation);

        var result = PulseReplanner.Replan(graph, ships, missions, previous,
            new ColonyDiscoveredEvent(13, 1, 0, discoveredLocation), 0);

        Assert.False(result.Diagnostics.UsedLocalizedRepair);
        Assert.Equal(PulseFallbackReason.MergedPlanInvalid, result.Diagnostics.FallbackReason);
        Assert.DoesNotContain(result.Plan.Assignments, assignment => assignment.Mission.Id == 2);
        Assert.Contains(result.Plan.Unscheduled, item => item.Mission.Id == 2);
    }

    [Fact]
    public void ExistingInTransitCargoReservesDestinationStorageDuringLocalRepair()
    {
        var (graph, ships, missions) = IndependentFixture();
        var previous = MissionScheduler.Schedule(graph, ships, missions).Improved;
        var transit = new Mission(99, 1, 2, ResourceType.Medicine, 100, 100, 0, 1,
            state: MissionState.InTransit);
        var current = missions.Append(transit).ToArray();
        var destination = graph.GetLocation(2);
        var changedInventory = destination.Resources[ResourceType.Medicine];
        var item = new ResourceChangedEvent(12, 0, 0, 2, changedInventory);

        var result = PulseReplanner.Replan(graph, ships, current, previous, item, 0);

        Assert.True(result.Diagnostics.UsedLocalizedRepair);
        Assert.DoesNotContain(result.Plan.Assignments, value => value.Mission.Id == 1);
        Assert.Contains(result.Plan.Assignments, value => value.Mission.Id == 2);
        Assert.Contains(result.Plan.Unscheduled, value => value.Mission.Id == 1 &&
            value.Reason == MissionScheduleFailure.InsufficientDestinationStorage);
        Assert.Equal(MissionState.InTransit, Assert.Single(result.Plan.Unscheduled,
            value => value.Mission.Id == 99).Mission.State);
    }

    [Fact]
    public void InputValidationRejectsInvalidBudgetsAndTime()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PulseRepairOptions(maximumAffectedMissions: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PulseRepairOptions(maximumDependencyExpansions: 0));
        var (graph, ships, missions) = IndependentFixture();
        Assert.Throws<ArgumentOutOfRangeException>(() => PulseReplanner.Replan(graph, ships, missions,
            null, null, double.NaN));
    }

    private static (GalaxyGraph Graph, Spacecraft[] Ships, Mission[] Missions) IndependentFixture()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(1,
        [new(ResourceType.Food, 50, 100, 0, 0), new(ResourceType.Medicine, 50, 100, 0, 0)]));
        graph.AddLocation(Location(2, [new(ResourceType.Medicine, 0, 100, 0, 0)]));
        graph.AddLocation(Location(3, [new(ResourceType.Food, 0, 100, 0, 0)]));
        graph.AddRoute(new Route(100, 1, 2, Metrics()));
        graph.AddRoute(new Route(200, 1, 3, Metrics()));
        var ships = new[] { Ship(10), Ship(11) };
        var missions = new[]
        {
            new Mission(1, 1, 2, ResourceType.Medicine, 5, 100, 10, 1),
            new Mission(2, 1, 3, ResourceType.Food, 5, 100, 2, 1)
        };
        return (graph, ships, missions);
    }

    private static (GalaxyGraph Graph, Spacecraft[] Ships, Mission[] Missions) SharedShipFixture()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(Location(1,
        [new(ResourceType.Medicine, 50, 100, 0, 0), new(ResourceType.Food, 50, 100, 0, 0)]));
        graph.AddLocation(Location(2, [new(ResourceType.Medicine, 10, 100, 0, 0)]));
        graph.AddLocation(Location(3, [new(ResourceType.Food, 0, 100, 0, 1)]));
        graph.AddRoute(new Route(100, 1, 2, Metrics()));
        graph.AddRoute(new Route(101, 2, 1, Metrics()));
        graph.AddRoute(new Route(200, 1, 3, Metrics()));
        graph.AddRoute(new Route(201, 3, 1, Metrics()));
        var ships = new[] { Ship(10) };
        var missions = new[]
        {
            new Mission(1, 1, 2, ResourceType.Medicine, 5, 100, 10, 0.1),
            new Mission(2, 1, 3, ResourceType.Food, 5, 40, 2, 1)
        };
        return (graph, ships, missions);
    }

    private static Location Location(int id, IEnumerable<ResourceInventory> resources) =>
        new(id, $"Location {id}", LocationKind.Planet, default, 10, 1, 1, 1, resources);

    private static Spacecraft Ship(int id) => new(id, $"Ship {id}", 1, 50, 100, 100, 1, 0, 1, 0);

    private static RouteMetrics Metrics() => new(1, 1, 1, 0.1, 50, 0.99);
}
