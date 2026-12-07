using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Core.Examples;
using Xunit;

namespace Chronos.Tests;

public sealed class SimulationEngineTests
{
    [Fact]
    public void ExampleCompletesCargoAndDoesNotMutateInputs()
    {
        var example = ExampleGalaxy.Create();
        var sourceBefore = example.Graph.GetLocation(10).Resources[ResourceType.Medicine].Stock;
        var result = SimulationEngine.Run(new SimulationScenario(example.Graph, example.Spacecraft,
            example.Missions, example.Events, 48));

        Assert.Equal(1, result.Statistics.DynamicEventsHandled);
        Assert.Equal(1, result.Statistics.MissionsDispatched);
        Assert.Equal(1, result.Statistics.MissionsCompleted);
        Assert.Equal(MissionState.Completed, Assert.Single(result.Missions).State);
        Assert.Equal(7.2, result.Galaxy.GetLocation(20).Resources[ResourceType.Medicine].Stock, 8);
        Assert.Equal(15, result.TransportTotals.Distance);
        Assert.Equal(15, result.TransportTotals.TravelTimeHours);
        Assert.Equal(25, result.TransportTotals.Fuel);
        Assert.Equal(0.1, result.TransportTotals.RiskExposure);
        Assert.Equal(30, result.TransportTotals.OperatingCostCredits);
        var execution = Assert.Single(result.ExecutedMissions);
        Assert.Equal(1, execution.MissionId);
        Assert.Equal(1, execution.SpacecraftId);
        Assert.Equal(new[] { 100 }, execution.DispatchedRouteIds);
        Assert.Equal(10, execution.CargoAmount);
        Assert.Equal(ResourceType.Medicine, execution.CargoType);
        Assert.Equal(MissionState.InTransit, execution.StateAtDispatch);
        Assert.Equal(MissionState.Completed, execution.FinalState);
        Assert.Equal(sourceBefore, example.Graph.GetLocation(10).Resources[ResourceType.Medicine].Stock);
        Assert.True(result.Score.Total is >= 0 and <= 100);
        Assert.NotEqual(example.Graph.Revision, result.Galaxy.Revision);
    }

    [Fact]
    public void ShipLossDuringFlightFailsMissionAndCargoIsNotDelivered()
    {
        var example = ExampleGalaxy.Create();
        var incident = new ShipIncidentEvent(10, 5, 1, 1, ShipIncident.Destroyed);
        var result = SimulationEngine.Run(new SimulationScenario(example.Graph, example.Spacecraft,
            example.Missions, [incident], 5));

        Assert.Equal(1, result.Statistics.MissionsDispatched);
        Assert.Equal(0, result.Statistics.MissionsCompleted);
        Assert.Equal(1, result.Statistics.MissionsFailed);
        Assert.Equal(MissionState.Failed, Assert.Single(result.Missions).State);
        Assert.Equal(MissionState.Failed, Assert.Single(result.ExecutedMissions).FinalState);
        Assert.Empty(result.AvailableSpacecraft);
        Assert.Equal(1.5, result.Galaxy.GetLocation(20).Resources[ResourceType.Medicine].Stock, 8);
    }

    [Fact]
    public void ArrivalAtSameTimeAsShipLossCompletesBeforeTheIncident()
    {
        var example = ExampleGalaxy.Create();
        var incident = new ShipIncidentEvent(10, 15, 1, 1, ShipIncident.Destroyed);
        var result = SimulationEngine.Run(new SimulationScenario(example.Graph, example.Spacecraft,
            example.Missions, [incident], 15));

        Assert.Equal(MissionState.Completed, Assert.Single(result.Missions).State);
        Assert.Equal(1, result.Statistics.MissionsCompleted);
        Assert.Equal(0, result.Statistics.MissionsFailed);
        Assert.Empty(result.AvailableSpacecraft);
    }

    [Fact]
    public void EventAtDispatchTimeInvalidatesOldProposalBeforeLaunch()
    {
        var example = ExampleGalaxy.Create();
        var block = new RouteChangedEvent(9, 0, 1, 100, RouteChangeReason.Blocked,
            example.Graph.GetRoute(100).Metrics.WithAvailability(false));
        var result = SimulationEngine.Run(new SimulationScenario(example.Graph, example.Spacecraft,
            example.Missions, [block], 48));

        Assert.Equal(0, result.Statistics.MissionsDispatched);
        Assert.Equal(MissionState.Pending, Assert.Single(result.Missions).State);
        Assert.Equal(1, result.Statistics.DynamicEventsHandled);
        Assert.Equal(2, result.Statistics.GlobalReplans);
    }

    [Fact]
    public void NewMissionIsAddedAndGloballyReplannedAtEvent()
    {
        var example = ExampleGalaxy.Create();
        var generated = new Mission(8, 10, 20, ResourceType.Medicine, 5, 40, 10, 2,
            ShipCapabilities.Medical);
        var item = new MissionGeneratedEvent(11, 20, 1, generated);
        var result = SimulationEngine.Run(new SimulationScenario(example.Graph, example.Spacecraft,
            example.Missions, [item], 48));

        Assert.Equal(2, result.Missions.Count);
        Assert.Contains(result.Checkpoints, checkpoint => checkpoint.EventId == 11 && checkpoint.AtHours == 20);
        Assert.Equal(3, result.Statistics.GlobalReplans);
    }

    [Fact]
    public void ResourceFlowBetweenEventsCountsShortageAndCapsWaste()
    {
        var graph = ExampleGalaxy.Create().Graph;
        var original = graph.GetLocation(20);
        var changed = new ResourceInventory(ResourceType.Food, 1, 5, 2, 3);
        var item = new ResourceChangedEvent(12, 0, 0.5, 20, changed);
        var result = SimulationEngine.Run(new SimulationScenario(graph, [], [], [item], 2));

        // One stock plus four produced minus six demanded leaves zero and one unmet unit.
        Assert.Equal(1, result.Statistics.ResourceShortageUnits);
        Assert.Equal(0, result.Galaxy.GetLocation(20).Resources[ResourceType.Food].Stock);
        Assert.Equal(original.Resources[ResourceType.Food].Stock, graph.GetLocation(20).Resources[ResourceType.Food].Stock);
    }

    [Fact]
    public void ReservedIncomingCargoPreventsPassiveProductionFromOverfillingStorage()
    {
        var example = ExampleGalaxy.Create();
        var result = SimulationEngine.Run(new SimulationScenario(example.Graph, example.Spacecraft,
            example.Missions, [], 48));

        var destination = result.Galaxy.GetLocation(20).Resources[ResourceType.Medicine];
        Assert.True(destination.Stock <= destination.StorageCapacity);
        Assert.Equal(7.2, destination.Stock, 8);
        Assert.True(result.Statistics.ResourceWasteUnits >= 0);
    }

    [Fact]
    public void PopulationAndColonyEventsUpdateOnlySimulationCopy()
    {
        var example = ExampleGalaxy.Create();
        var originalPopulation = example.Graph.GetLocation(20).Population;
        var updated = new PopulationChangedEvent(20, 2, 0.4, 20, 150);
        var colony = new Location(77, "New Dawn", LocationKind.Colony, new(4, 4, 0), 5, 0, 0, 1, []);
        var discovered = new ColonyDiscoveredEvent(21, 3, 0.8, colony);
        var result = SimulationEngine.Run(new SimulationScenario(example.Graph, [], [], [updated, discovered], 5));

        Assert.Equal(150, result.Galaxy.GetLocation(20).Population);
        Assert.Equal(5, result.Galaxy.GetLocation(77).Population);
        Assert.Equal(originalPopulation, example.Graph.GetLocation(20).Population);
    }

    [Fact]
    public void InvalidScenarioAndScoringWeightsAreRejected()
    {
        var example = ExampleGalaxy.Create();
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationScenario(example.Graph,
            example.Spacecraft, example.Missions, [], double.NaN));
        Assert.Throws<ArgumentException>(() => new SimulationScenario(example.Graph,
            example.Spacecraft, example.Missions, [example.Events[0]], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationScoringPolicy(0, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationScoringPolicy(-1, 0, 0, 1));
    }

    [Fact]
    public void ScoringWeightsAreNormalizedAndScoreRemainsBounded()
    {
        var policy = new SimulationScoringPolicy(2, 2, 2, 2);
        Assert.Equal(0.25, policy.PopulationWeight);
        var example = ExampleGalaxy.Create();
        var result = SimulationEngine.Run(new SimulationScenario(example.Graph, example.Spacecraft,
            example.Missions, [], 0, scoring: policy));
        Assert.True(double.IsFinite(result.Score.Total));
        Assert.InRange(result.Score.Total, 0, 100);
    }
}
