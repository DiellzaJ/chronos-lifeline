using Chronos.Algorithms.Forecasting;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Evaluation.Planning;
using Chronos.Evaluation.Scenarios;

namespace Chronos.Tests;

public sealed class EventShortageReassessmentTests
{
    [Fact]
    public void ProductionLossAfterSimulationStartsCreatesAndExecutesOnlyResidualSupply()
    {
        var scenario = CreateScenario(initialProduction: 3, initialConsumption: 3,
            shipAvailable: true,
            events: [ResourceEvent(1, 1, 0, 3)], horizon: 6);

        var result = AutonomousOperationsService.Run(scenario, Options());

        Assert.Empty(result.SupplyMissions);
        var assessment = Assert.Single(result.Simulation.ShortageReassessments);
        var generatedId = Assert.Single(assessment.NewMissionIds);
        var execution = Assert.Single(result.Simulation.ExecutedMissions);
        Assert.Equal(generatedId, execution.MissionId);
        Assert.Equal(new[] { 1 }, execution.DispatchedRouteIds);
        Assert.Equal(MissionState.Completed, execution.FinalState);
        Assert.Equal(0, result.Simulation.Statistics.ResourceShortageUnits);
        Assert.Equal(5, execution.CargoAmount);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(20, false)]
    public void NoDonorOrAvailableShipLeavesEventShortageUnresolvedWithoutRescueClaim(double donorStock, bool shipAvailable)
    {
        var scenario = CreateScenario(initialProduction: 3, initialConsumption: 3,
            shipAvailable, donorStock, events: [ResourceEvent(1, 1, 0, 3)], horizon: 6);

        var result = AutonomousOperationsService.Run(scenario, Options());

        var assessment = Assert.Single(result.Simulation.ShortageReassessments);
        Assert.Empty(assessment.NewMissionIds);
        if (!shipAvailable)
            Assert.Contains(assessment.Notes, note => note.Contains("No currently available spacecraft", StringComparison.Ordinal));
        Assert.Empty(result.Simulation.ExecutedMissions);
        Assert.True(result.Simulation.Statistics.ResourceShortageUnits > 0);
    }

    [Fact]
    public void SameTimeRepeatedResourceEventsDoNotDuplicateSupplyMissions()
    {
        var events = new DynamicEvent[]
        {
            ResourceEvent(1, 1, 0, 3),
            ResourceEvent(2, 1, 0, 3)
        };
        var scenario = CreateScenario(initialProduction: 3, initialConsumption: 3,
            shipAvailable: true,
            events: events, horizon: 6);

        var result = AutonomousOperationsService.Run(scenario, Options());

        Assert.Equal(2, result.Simulation.ShortageReassessments.Count);
        Assert.Single(result.Simulation.ShortageReassessments.SelectMany(item => item.NewMissionIds));
        Assert.Single(result.Simulation.ExecutedMissions);
        Assert.Equal(0, result.Simulation.Statistics.ResourceShortageUnits);
    }

    [Fact]
    public void ConfiguredMissionLimitStopsEventGeneratedSupply()
    {
        var scenario = CreateScenario(initialProduction: 3, initialConsumption: 3,
            shipAvailable: true, events: [ResourceEvent(1, 1, 0, 3)], horizon: 6);
        var options = new AutonomousOperationsOptions(new ForecastPolicy(6),
            maximumGeneratedMissions: 10, maximumEventReassessments: 4,
            maximumEventGeneratedMissions: 0);

        var result = AutonomousOperationsService.Run(scenario, options);

        var assessment = Assert.Single(result.Simulation.ShortageReassessments);
        Assert.Empty(assessment.NewMissionIds);
        Assert.Contains(assessment.Notes, note => note.Contains("Generated mission limit", StringComparison.Ordinal));
        Assert.True(result.Simulation.Statistics.ResourceShortageUnits > 0);
    }

    [Fact]
    public void InFlightDeliveryIsCountedOnceWhenReassessingNewShortage()
    {
        var scenario = CreateScenario(initialProduction: 2, initialConsumption: 2,
            shipAvailable: true,
            missions: [new Mission(7, 1, 2, ResourceType.Food, 5, 10, 5, 1)],
            events: [ResourceEvent(1, 0.5, 0, 2)], horizon: 6);

        var result = AutonomousOperationsService.Run(scenario, Options());

        Assert.Empty(result.Simulation.ShortageReassessments.SelectMany(item => item.NewMissionIds));
        Assert.Single(result.Simulation.ExecutedMissions);
        Assert.Equal(MissionState.Completed, Assert.Single(result.Simulation.ExecutedMissions).FinalState);
        Assert.Equal(0, result.Simulation.Statistics.ResourceShortageUnits);
    }

    [Fact]
    public void AssignedDeliveryReducesOnlyItsCoveredPartOfTheNewNeed()
    {
        var scenario = CreateScenario(initialProduction: 3, initialConsumption: 3,
            shipAvailable: true, spacecraftCount: 2,
            missions: [new Mission(5, 1, 2, ResourceType.Food, 3, 10, 5, 1)],
            events: [ResourceEvent(1, 0, 0, 4)], horizon: 6);

        var result = AutonomousOperationsService.Run(scenario, Options());

        var generatedId = Assert.Single(result.Simulation.ShortageReassessments.Single().NewMissionIds);
        Assert.Equal(7, result.Simulation.Missions.Single(mission => mission.Id == generatedId).CargoAmount);
        Assert.Equal(2, result.Simulation.ExecutedMissions.Count);
        Assert.Equal(4, result.Simulation.Statistics.ResourceShortageUnits);
    }

    [Fact]
    public void ExistingStrategyApisRemainUnchangedWhenNoReassessmentPolicyIsProvided()
    {
        var scenario = CreateScenario(initialProduction: 3, initialConsumption: 3,
            shipAvailable: true,
            events: [new RouteChangedEvent(2, 1, 0, 1, RouteChangeReason.MetricsChanged,
                new RouteMetrics(1, 1, 1, 0, 10, 1))], horizon: 6).ToSimulationScenario();

        var baseline = Chronos.Algorithms.Simulation.SimulationEngine.Run(scenario);
        var improved = Chronos.Algorithms.Simulation.SimulationEngine.Run(scenario,
            new Chronos.Algorithms.Simulation.FullImprovedReplanningStrategy());

        Assert.Equal(Chronos.Algorithms.Simulation.SimulationReplanningStrategyKind.GlobalBaseline,
            baseline.ReplanningStrategy);
        Assert.Equal(Chronos.Algorithms.Simulation.SimulationReplanningStrategyKind.FullImproved,
            improved.ReplanningStrategy);
        Assert.Empty(baseline.ShortageReassessments);
        Assert.Empty(improved.ShortageReassessments);
    }

    private static AutonomousOperationsOptions Options() => new(new ForecastPolicy(6),
        maximumGeneratedMissions: 12, maximumEventReassessments: 4,
        maximumEventGeneratedMissions: 4);

    private static ResourceChangedEvent ResourceEvent(int id, double time, double production, double consumption) =>
        new(id, time, 0, 2, new ResourceInventory(ResourceType.Food, 10, 20,
            production, consumption, 1));

    private static ScenarioSnapshot CreateScenario(double initialProduction, double initialConsumption,
        bool shipAvailable, double donorStock = 20,
        IEnumerable<Mission>? missions = null, IEnumerable<DynamicEvent>? events = null, double horizon = 6,
        int spacecraftCount = 1)
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(new Location(1, "Donor", LocationKind.Planet, new(0, 0, 0), 100,
            1, 1, 1, [new(ResourceType.Food, donorStock, 20, 0, 0)]));
        graph.AddLocation(new Location(2, "Colony", LocationKind.Colony, new(1, 0, 0), 100,
            1, 1, 1, [new(ResourceType.Food, 10, 20, initialProduction, initialConsumption, 1)]));
        graph.AddRoute(new Route(1, 1, 2, new(1, 1, 1, 0, 20, 1)));
        var ships = shipAvailable
            ? Enumerable.Range(1, spacecraftCount).Select(id =>
                new Spacecraft(id, $"Supply ship {id}", 1, 10, 10, 10, 1, 0, 1, 0)).ToArray()
            : [];
        var dynamicEvents = events?.ToArray() ?? [];
        return new ScenarioSnapshot("event-reassessment", 13, graph, ships, missions ?? [], [],
            dynamicEvents, horizon);
    }
}
