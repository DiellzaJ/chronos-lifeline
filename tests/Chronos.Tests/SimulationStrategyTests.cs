using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Pulse;

namespace Chronos.Tests;

public sealed class SimulationStrategyTests
{
    [Fact]
    public void PulseRepairsBlockedAssignedMissionAndSimulationDispatchesRepairedPlan()
    {
        var scenario = RepairScenario();
        var result = SimulationEngine.Run(scenario, new PulseSimulationReplanningStrategy());

        Assert.Equal(SimulationReplanningStrategyKind.PulseWithFallback, result.ReplanningStrategy);
        var eventDiagnostic = Assert.Single(result.ReplanningDiagnostics,
            item => item.EventId == 44);
        Assert.True(eventDiagnostic.UsedLocalizedRepair);
        Assert.False(eventDiagnostic.UsedFullReplan);
        Assert.Null(eventDiagnostic.FallbackReason);
        Assert.Equal(1, eventDiagnostic.AffectedMissions);
        Assert.Equal(1, result.ReplanningSummary.LocalizedRepairs);
        Assert.Equal(new[] { 103, 104 }, eventDiagnostic.Assignments.Single().DeliveryRouteIds);
        Assert.Equal(MissionState.Completed, Assert.Single(result.Missions).State);
        Assert.Equal(1, result.Statistics.MissionsDispatched);
        Assert.Equal(0, result.Statistics.MissionsFailed);
        Assert.False(result.Galaxy.GetRoute(101).Metrics.IsAvailable);
        Assert.Equal(5, result.Galaxy.GetLocation(3).Resources[ResourceType.Medicine].Stock);
    }

    [Fact]
    public void PulseUsesGlobalFallbackForANewlyGeneratedMission()
    {
        var scenario = RepairScenario(includeInitialMission: false, includeRouteEvent: false);
        var generated = new Mission(2, 1, 3, ResourceType.Medicine, 5, 10, 5, 1);
        var eventItem = new MissionGeneratedEvent(45, 0, 1, generated);
        var withEvent = new SimulationScenario(scenario.Galaxy, scenario.Spacecraft,
            scenario.Missions, [eventItem], 10, scenario.Scheduling, scenario.Scoring);
        var result = SimulationEngine.Run(withEvent, new PulseSimulationReplanningStrategy());

        var diagnostic = Assert.Single(result.ReplanningDiagnostics, item => item.EventId == 45);
        Assert.False(diagnostic.UsedLocalizedRepair);
        Assert.True(diagnostic.UsedFullReplan);
        Assert.Equal(nameof(PulseFallbackReason.NewOrUnscheduledMission), diagnostic.FallbackReason);
        Assert.Equal(MissionState.Completed, Assert.Single(result.Missions).State);
    }

    [Fact]
    public void DefaultApiRemainsGlobalBaselineAndImprovedStrategyIsExplicit()
    {
        var scenario = RepairScenario();
        var baseline = SimulationEngine.Run(scenario);
        var improved = SimulationEngine.Run(scenario, new FullImprovedReplanningStrategy());

        Assert.Equal(SimulationReplanningStrategyKind.GlobalBaseline, baseline.ReplanningStrategy);
        Assert.All(baseline.ReplanningDiagnostics, item => Assert.True(item.UsedFullReplan));
        Assert.Equal(SimulationReplanningStrategyKind.FullImproved, improved.ReplanningStrategy);
        Assert.All(improved.ReplanningDiagnostics, item => Assert.True(item.UsedFullReplan));
    }

    private static SimulationScenario RepairScenario(bool includeInitialMission = true,
        bool includeRouteEvent = true)
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(new Location(1, "Sol", LocationKind.Planet, new(0, 0, 0), 100,
            1, 1, 1, [new(ResourceType.Medicine, 20, 20, 0, 0)]));
        graph.AddLocation(new Location(2, "Primary relay", LocationKind.Station, new(1, 0, 0), 10,
            1, 1, 1, []));
        graph.AddLocation(new Location(3, "Frontier", LocationKind.Colony, new(2, 0, 0), 20,
            1, 1, 1, [new(ResourceType.Medicine, 0, 20, 0, 0)]));
        graph.AddLocation(new Location(4, "Alternate relay", LocationKind.Station, new(1, 2, 0), 10,
            1, 1, 1, []));
        graph.AddRoute(new Route(101, 1, 2, new(1, 1, 1, 0.01, 10, 0.99)));
        graph.AddRoute(new Route(102, 2, 3, new(1, 1, 1, 0.01, 10, 0.99)));
        graph.AddRoute(new Route(103, 1, 4, new(3, 2, 2, 0.02, 10, 0.98)));
        graph.AddRoute(new Route(104, 4, 3, new(3, 2, 2, 0.02, 10, 0.98)));
        var ship = new Spacecraft(1, "Lifeline", 1, 10, 20, 20, 1, 0, 0.99, 0);
        var missions = includeInitialMission
            ? new[] { new Mission(1, 1, 3, ResourceType.Medicine, 5, 10, 5, 1) }
            : [];
        var events = includeRouteEvent
            ? new DynamicEvent[]
            {
                new RouteChangedEvent(44, 0, 1, 101, RouteChangeReason.Blocked,
                    graph.GetRoute(101).Metrics.WithAvailability(false))
            }
            : [];
        return new SimulationScenario(graph, [ship], missions, events, 10);
    }
}
