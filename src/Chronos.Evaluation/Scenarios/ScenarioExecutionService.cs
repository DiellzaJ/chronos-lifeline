using Chronos.Algorithms.Allocation;
using Chronos.Algorithms.Forecasting;
using Chronos.Algorithms.Infrastructure;
using Chronos.Algorithms.Routing;
using Chronos.Algorithms.Scheduling;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Core.Examples;
using Chronos.Pulse;

namespace Chronos.Evaluation.Scenarios;

public enum ScenarioRunMode { Route, Forecast, Allocate, Schedule, Infrastructure, Simulate }

/// <summary>Thin adapters that run the existing Phase 2–9 algorithms over a scenario snapshot.</summary>
public static class ScenarioExecutionService
{
    public static RouteSearchResult Route(ScenarioSnapshot scenario, int originId, int destinationId,
        RouteMetric metric, bool useAStar = false)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        return useAStar ? AStarRouter.FindShortestPath(scenario.GraphForExecution, originId, destinationId, metric)
            : DijkstraRouter.FindShortestPath(scenario.GraphForExecution, originId, destinationId, metric);
    }

    public static ResourceForecast Forecast(ScenarioSnapshot scenario, int locationId, ResourceType resource,
        double horizonHours, double leadHours = 0, double bufferHours = 0, double safetyStock = 0)
    {
        var location = scenario.GetLocation(locationId);
        if (!location.Resources.TryGetValue(resource, out var inventory))
            throw new ArgumentException($"Location {locationId} has no modeled {resource} inventory.");
        return ResourceForecaster.Forecast(inventory, 0, new ForecastPolicy(horizonHours, leadHours, bufferHours, safetyStock));
    }

    public static ResourceAllocationPlan Allocate(ScenarioSnapshot scenario, ResourceType resource,
        double horizonHours, double quantityQuantum = 1)
    {
        var policy = new AllocationPolicy(new ForecastPolicy(horizonHours), quantityQuantum,
            distanceTicksPerUnit: 1, riskTicksPerUnit: 10, shortagePenaltyPerQuantum: 100);
        return ResourceAllocator.Allocate(AllocationNetworkBuilder.Build(scenario.GraphForExecution, resource, policy));
    }

    public static MissionSchedulingReport Schedule(ScenarioSnapshot scenario) => MissionScheduler.Schedule(
        scenario.GraphForExecution, scenario.Spacecraft, scenario.Missions, scenario.Scheduling);

    public static InfrastructurePlanningReport Infrastructure(ScenarioSnapshot scenario, double budgetCredits,
        double quantumCredits = 10, double? planningHorizonHours = null)
    {
        var policy = new InfrastructureBenefitPolicy(planningHorizonHours ?? scenario.HorizonHours,
            new Dictionary<ResourceType, double> { [ResourceType.Food] = 0.1, [ResourceType.Energy] = 0.1 },
            populationValuePerUnit: 0.001, technologyValuePerLevel: 1, strategicValueWeight: 1);
        return InfrastructurePlanner.Plan(scenario.GraphForExecution, scenario.Infrastructure,
            new InfrastructureOptimizationOptions(budgetCredits, quantumCredits), policy);
    }

    public static SimulationResult Simulate(ScenarioSnapshot scenario) =>
        SimulationEngine.Run(scenario.ToSimulationScenario());

    /// <summary>Independent PULSE preview; event is applied to a private graph before its post-event API call.</summary>
    public static PulseRepairResult PulsePreview(ScenarioSnapshot scenario, int eventId)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        var trigger = scenario.Events.SingleOrDefault(item => item.Id == eventId)
            ?? throw new ArgumentException($"Unknown event ID {eventId}.");
        var preGraph = scenario.CopyGraph();
        var beforeShips = scenario.Spacecraft.Select(ship => new Spacecraft(ship.Id, ship.Name, ship.LocationId,
            ship.CargoCapacity, ship.FuelCapacity, ship.CurrentFuel, ship.Speed,
            Math.Max(trigger.OccursAtHours, ship.AvailableAtHours), ship.Reliability,
            ship.OperatingCostPerHour, ship.Capabilities)).ToList();
        var beforeMissions = scenario.Missions.ToList();
        foreach (var prior in scenario.Events.Where(item => item.OccursAtHours < trigger.OccursAtHours ||
                     item.OccursAtHours == trigger.OccursAtHours && item.Id < trigger.Id))
            ApplyPreviewEvent(prior, preGraph, beforeShips, beforeMissions);
        var options = scenario.Scheduling;
        var previous = MissionScheduler.Schedule(preGraph, beforeShips, beforeMissions, options).Improved;
        var postGraph = ScenarioSnapshot.CloneGraph(preGraph);
        var ships = beforeShips.ToList();
        var missions = beforeMissions.ToList();
        ApplyPreviewEvent(trigger, postGraph, ships, missions);
        return PulseReplanner.Replan(postGraph, ships, missions, previous, trigger,
            trigger.OccursAtHours, new PulseRepairOptions(options));
    }

    private static void ApplyPreviewEvent(DynamicEvent trigger, Chronos.Core.Graph.GalaxyGraph graph,
        List<Spacecraft> ships, List<Mission> missions)
    {
        switch (trigger)
        {
            case RouteChangedEvent route: graph.UpdateRouteMetrics(route.RouteId, route.NewMetrics); break;
            case ResourceChangedEvent resource:
                ReplaceLocation(graph, resource.LocationId, location => new Location(location.Id, location.Name,
                    location.Kind, location.Position, location.Population, location.TechnologyLevel, location.DefenseLevel,
                    location.StrategicImportance, location.Resources.Values.Where(x => x.Type != resource.NewInventory.Type).Append(resource.NewInventory)));
                break;
            case PopulationChangedEvent population:
                ReplaceLocation(graph, population.LocationId, location => new Location(location.Id, location.Name,
                    location.Kind, location.Position, population.NewPopulation, location.TechnologyLevel,
                    location.DefenseLevel, location.StrategicImportance, location.Resources.Values));
                break;
            case ShipIncidentEvent incident: ships.RemoveAll(x => x.Id == incident.SpacecraftId); break;
            case ColonyDiscoveredEvent colony: graph.AddLocation(colony.Colony); break;
            case MissionGeneratedEvent generated: missions.Add(generated.Mission); break;
            default: throw new NotSupportedException($"PULSE preview cannot apply {trigger.GetType().Name}.");
        }
    }

    private static void ReplaceLocation(Chronos.Core.Graph.GalaxyGraph graph, int locationId, Func<Location, Location> edit)
    {
        var old = graph.GetLocation(locationId);
        graph.UpdateLocation(edit(old));
    }
}
