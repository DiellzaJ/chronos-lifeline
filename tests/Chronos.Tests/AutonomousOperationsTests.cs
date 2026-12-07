using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Evaluation.Planning;
using Chronos.Evaluation.Scenarios;

namespace Chronos.Tests;

public sealed class AutonomousOperationsTests
{
    [Fact]
    public void PredictedFoodShortageCreatesSchedulesAndExecutesConservedSupplyMission()
    {
        var scenario = SupplyScenario(stockAtDonor: 20, routeAvailable: true, cargoCapacity: 10,
            fuel: 10, routeFuel: 1, routeTime: 1);

        var result = AutonomousOperationsService.Run(scenario);

        Assert.Contains(new ForecastKey(2, ResourceType.Food), result.CriticalShortages);
        var allocation = Assert.Single(result.Allocations);
        Assert.Equal(5d, allocation.Receipts.Single(x => x.LocationId == 2).ReceivedUnits * allocation.Network.Policy.QuantityQuantum);
        var generated = Assert.Single(result.SupplyMissions);
        Assert.Equal(1, generated.Mission.Id);
        Assert.Equal((1, 2, ResourceType.Food, 5d),
            (generated.Mission.OriginId, generated.Mission.DestinationId, generated.Mission.CargoType, generated.Mission.CargoAmount));
        Assert.Equal(new[] { 1 }, generated.Provenance.ProposedRouteIds);
        Assert.Equal(5d, generated.Provenance.AllocatedQuantity);
        Assert.Empty(result.UnscheduledGeneratedMissions);
        Assert.Equal(MissionState.Completed, Assert.Single(result.Simulation.Missions).State);
        Assert.Equal(1, result.Simulation.Statistics.MissionsCompleted);

        var donorStock = result.Simulation.Galaxy.GetLocation(1).Resources[ResourceType.Food].Stock;
        var destination = result.Simulation.Galaxy.GetLocation(2).Resources[ResourceType.Food];
        Assert.Equal(15d, donorStock);
        Assert.Equal(0d, destination.Stock);
        Assert.Equal(0d, result.Simulation.Statistics.ResourceShortageUnits);
    }

    [Fact]
    public void MissingDonorLeavesShortageVisibleWithoutFabricatingSupply()
    {
        var result = AutonomousOperationsService.Run(SupplyScenario(stockAtDonor: 0,
            routeAvailable: true, cargoCapacity: 10, fuel: 10, routeFuel: 1, routeTime: 1));

        Assert.Empty(result.SupplyMissions);
        Assert.True(Assert.Single(result.Allocations).Receipts.Single(x => x.LocationId == 2).UnmetQuantity > 0);
        Assert.Equal(0, result.Simulation.Statistics.MissionsCompleted);
        Assert.True(result.Simulation.Statistics.ResourceShortageUnits > 0);
    }

    [Fact]
    public void BlockedOrMissingRouteLeavesReceiptUnmetAndCreatesNoMission()
    {
        var scenario = SupplyScenario(stockAtDonor: 20, routeAvailable: false,
            cargoCapacity: 10, fuel: 10, routeFuel: 1, routeTime: 1);

        var result = AutonomousOperationsService.Run(scenario);

        Assert.Empty(result.SupplyMissions);
        Assert.True(Assert.Single(result.Allocations).Receipts.Single(x => x.LocationId == 2).UnmetQuantity > 0);
        Assert.Empty(result.Scheduling.Improved.Assignments);
    }

    [Theory]
    [InlineData(2, 10, 1)] // Cargo capacity is insufficient for the generated request.
    [InlineData(10, 0, 1)] // Ship has no fuel for the route.
    [InlineData(10, 10, 8)] // Arrival misses the predicted stockout deadline.
    public void InfeasibleTransportConstraintsRemainUnscheduled(int cargoCapacity, double fuel, double routeTime)
    {
        var result = AutonomousOperationsService.Run(SupplyScenario(stockAtDonor: 20,
            routeAvailable: true, cargoCapacity, fuel, routeFuel: 1, routeTime));

        Assert.Single(result.SupplyMissions);
        Assert.Empty(result.Scheduling.Improved.Assignments);
        Assert.Single(result.UnscheduledGeneratedMissions);
        Assert.NotEqual(MissionState.Completed, result.Simulation.Missions.Single().State);
    }

    [Fact]
    public void InfrastructureRecommendationsAreReportedButNotAppliedToSimulation()
    {
        var scenario = SupplyScenario(stockAtDonor: 20, routeAvailable: true,
            cargoCapacity: 10, fuel: 10, routeFuel: 1, routeTime: 1);
        var before = scenario.GetLocation(2).Resources[ResourceType.Food].ProductionPerHour;

        var result = AutonomousOperationsService.Run(scenario,
            new AutonomousOperationsOptions(new Chronos.Algorithms.Forecasting.ForecastPolicy(10),
                infrastructureBudgetCredits: 100));

        Assert.NotEmpty(result.InfrastructureRecommendations.DynamicProgramming.Selections);
        Assert.Equal(before, result.Simulation.Galaxy.GetLocation(2).Resources[ResourceType.Food].ProductionPerHour);
    }

    [Fact]
    public void ForecastStressChangesForecastAssumptionsButNotInitialSimulationRates()
    {
        var scenario = SupplyScenario(stockAtDonor: 20, routeAvailable: true,
            cargoCapacity: 10, fuel: 10, routeFuel: 1, routeTime: 1);
        var baseline = AutonomousOperationsService.Run(scenario,
            new AutonomousOperationsOptions(new Chronos.Algorithms.Forecasting.ForecastPolicy(10)));
        var stressed = AutonomousOperationsService.Run(scenario,
            new AutonomousOperationsOptions(new Chronos.Algorithms.Forecasting.ForecastPolicy(10,
                productionLossFraction: 0.5, consumptionIncreaseFraction: 0.5)));

        Assert.NotEqual(baseline.Forecasts[new(2, ResourceType.Food)].Projection.UnmetDemand,
            stressed.Forecasts[new(2, ResourceType.Food)].Projection.UnmetDemand);
        var original = scenario.GetLocation(2).Resources[ResourceType.Food];
        var simulated = stressed.Simulation.Galaxy.GetLocation(2).Resources[ResourceType.Food];
        Assert.Equal(original.ProductionPerHour, simulated.ProductionPerHour);
        Assert.Equal(original.ConsumptionPerHour, simulated.ConsumptionPerHour);
    }

    [Fact]
    public void DeterministicAutonomousRescueFixtureUsesActualForecastAllocationAndSimulation()
    {
        var scenario = ScenarioExamples.CreateAll()["autonomous-rescue"];

        var result = AutonomousOperationsService.Run(scenario);

        Assert.Contains(new ForecastKey(3, ResourceType.Food), result.CriticalShortages);
        var proposal = Assert.Single(result.SupplyMissions);
        Assert.Equal((1, 3, 7d), (proposal.Mission.OriginId, proposal.Mission.DestinationId, proposal.Mission.CargoAmount));
        Assert.Equal(new[] { 10, 11 }, proposal.Provenance.ProposedRouteIds);
        Assert.Equal(new[] { 10, 11 }, result.Scheduling.Improved.Assignments
            .Single(item => item.Mission.Id == proposal.Mission.Id).DeliveryLeg.RouteIds);
        Assert.Equal(MissionState.Completed, result.Simulation.Missions.Single().State);
        var execution = Assert.Single(result.Simulation.ExecutedMissions);
        Assert.Equal(proposal.Mission.Id, execution.MissionId);
        Assert.Equal(new[] { 13, 11 }, execution.DispatchedRouteIds);
        Assert.Equal(MissionState.InTransit, execution.StateAtDispatch);
        Assert.Equal(MissionState.Completed, execution.FinalState);
        Assert.Equal(ResourceType.Food, execution.CargoType);
        Assert.Equal(proposal.Mission.CargoAmount, execution.CargoAmount);
        Assert.Equal(result.Simulation.TransportTotals.Distance, execution.TransportTotals.Distance);
        Assert.Equal(1, result.Simulation.Statistics.MissionsDispatched);
        Assert.Equal(1, result.Simulation.Statistics.DynamicEventsHandled);
        Assert.True(result.Simulation.Galaxy.GetRoute(10).Metrics.IsAvailable == false);
        Assert.Equal(0d, result.Simulation.Statistics.ResourceShortageUnits);
    }

    private static ScenarioSnapshot SupplyScenario(double stockAtDonor, bool routeAvailable,
        double cargoCapacity, double fuel, double routeFuel, double routeTime)
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(new Location(1, "Donor", LocationKind.Planet, new(0, 0, 0), 100,
            1, 1, 1, [new(ResourceType.Food, stockAtDonor, 20, 0, 0)]));
        graph.AddLocation(new Location(2, "Colony", LocationKind.Colony, new(1, 0, 0), 100,
            1, 1, 1, [new(ResourceType.Food, 5, 20, 0, 1)]));
        graph.AddRoute(new Route(1, 1, 2, new(1, routeTime, routeFuel, 0.05, 20, 0.95, routeAvailable)));
        var ship = new Spacecraft(1, "Supply", 1, cargoCapacity, 10, fuel, 1, 0, 0.99, 0);
        var farm = new Infrastructure(1, "Colony farm", 2, InfrastructureKind.Farm,
            50, 2, 0, 0, 10, new Dictionary<ResourceType, double> { [ResourceType.Food] = 2 });
        return new ScenarioSnapshot("autonomous-food-supply", 7, graph, [ship], [], [farm], [], 10);
    }
}
