using Chronos.Algorithms.Allocation;
using Chronos.Algorithms.Forecasting;
using Chronos.Algorithms.Infrastructure;
using Chronos.Algorithms.Scheduling;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Evaluation.Scenarios;

namespace Chronos.Evaluation.Planning;

/// <summary>Coordinates existing planning algorithms into one deterministic, conservation-checked workflow.</summary>
public static class AutonomousOperationsService
{
    private const long NoUnits = 0;

    public static AutonomousOperationsResult Run(ScenarioSnapshot scenario,
        AutonomousOperationsOptions? options = null, CancellationToken cancellationToken = default,
        Chronos.Algorithms.Simulation.ISimulationReplanningStrategy? replanningStrategy = null)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        options ??= AutonomousOperationsOptions.ForHorizon(scenario.HorizonHours);
        if (options.Forecast.HorizonHours > scenario.HorizonHours)
            throw new ArgumentException("Forecast horizon cannot exceed the scenario simulation horizon.", nameof(options));
        cancellationToken.ThrowIfCancellationRequested();

        var graph = scenario.GraphForExecution;
        var resourceTypes = scenario.Locations.SelectMany(location => location.Resources.Keys)
            .Distinct().Order().ToArray();
        var forecasts = new Dictionary<ForecastKey, ResourceForecast>();
        foreach (var location in scenario.Locations.OrderBy(location => location.Id))
        foreach (var resource in resourceTypes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (location.Resources.TryGetValue(resource, out var inventory))
                forecasts.Add(new(location.Id, resource), ResourceForecaster.Forecast(inventory, 0, options.Forecast));
        }

        var shortages = forecasts.Where(pair => RequiredQuantity(pair.Value) > 0)
            .OrderBy(pair => Deadline(pair.Value, scenario.HorizonHours))
            .ThenByDescending(pair => pair.Value.Inventory.Importance)
            .ThenBy(pair => pair.Key.LocationId)
            .ThenBy(pair => pair.Key.Resource)
            .Select(pair => pair.Key).ToList();

        var allocations = new List<ResourceAllocationPlan>();
        var supplyMissions = new List<GeneratedSupplyMission>();
        var unconverted = new List<UnconvertedAllocation>();
        long nextMissionId = NextMissionId(scenario);
        foreach (var resource in resourceTypes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var allocationPolicy = new AllocationPolicy(options.Forecast, options.QuantityQuantum,
                options.DistanceTicksPerUnit, options.RiskTicksPerUnit, options.ShortagePenaltyPerQuantum);
            var allocation = ResourceAllocator.Allocate(AllocationNetworkBuilder.Build(graph, resource, allocationPolicy));
            allocations.Add(allocation);
            Decompose(resource, allocation, scenario, options, supplyMissions, unconverted, ref nextMissionId);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var allMissions = scenario.Missions.Concat(supplyMissions.Select(item => item.Mission)).ToArray();
        var schedule = MissionScheduler.Schedule(graph, scenario.Spacecraft, allMissions, scenario.Scheduling);

        // Infrastructure is an explicit recommendation stage. Its selections are never applied to the simulated graph.
        var benefitPolicy = new InfrastructureBenefitPolicy(scenario.HorizonHours,
            new Dictionary<ResourceType, double> { [ResourceType.Food] = 0.1, [ResourceType.Energy] = 0.1 },
            populationValuePerUnit: 0.001, technologyValuePerLevel: 1, strategicValueWeight: 1);
        var infrastructure = InfrastructurePlanner.Plan(graph, scenario.Infrastructure,
            new InfrastructureOptimizationOptions(options.InfrastructureBudgetCredits,
                options.InfrastructureBudgetQuantumCredits), benefitPolicy);

        cancellationToken.ThrowIfCancellationRequested();
        var simulationScenario = new SimulationScenario(graph, scenario.Spacecraft, allMissions,
            scenario.Events, scenario.HorizonHours, scenario.Scheduling, scenario.Scoring);
        var selectedStrategy = replanningStrategy ?? new Chronos.Algorithms.Simulation.GlobalBaselineReplanningStrategy();
        var eventMissionLimit = options.EnableEventShortageReassessment
            ? Math.Min(options.MaximumEventGeneratedMissions,
                Math.Max(0, options.MaximumGeneratedMissions - supplyMissions.Count)) : 0;
        var reassessmentPolicy = options.EnableEventShortageReassessment
            ? new EventShortageReassessmentPolicy(options) : null;
        var simulation = SimulationEngine.Run(simulationScenario, selectedStrategy,
            reassessmentPolicy, new SimulationShortageReassessmentLimits(
                options.EnableEventShortageReassessment ? options.MaximumEventReassessments : 0,
                eventMissionLimit));

        return new(scenario.Name, scenario.Seed, scenario.GraphRevision, options.Forecast.HorizonHours,
            forecasts, shortages, allocations, supplyMissions, unconverted, schedule, infrastructure, simulation);
    }

    private static void Decompose(ResourceType resource, ResourceAllocationPlan plan, ScenarioSnapshot scenario,
        AutonomousOperationsOptions options, List<GeneratedSupplyMission> output,
        List<UnconvertedAllocation> unconverted, ref long nextMissionId)
    {
        var remainingRoutes = plan.RouteFlows.ToDictionary(flow => flow.RouteId, flow => flow.Units);
        var remainingSupplies = plan.Exports.Where(item => item.Units > NoUnits)
            .ToDictionary(item => item.LocationId, item => item.Units);
        var remainingDemands = plan.Receipts.Where(item => item.ReceivedUnits > NoUnits)
            .ToDictionary(item => item.LocationId, item => item.ReceivedUnits);
        var routeFlows = plan.RouteFlows.Select(flow => (flow.RouteId, flow.OriginId, flow.DestinationId))
            .OrderBy(item => item.RouteId).ToArray();
        var outgoingRoutes = routeFlows.GroupBy(item => item.OriginId)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var quantum = plan.Network.Policy.QuantityQuantum;

        foreach (var destinationId in remainingDemands.Keys.Order().ToArray())
        {
            while (remainingDemands[destinationId] > 0)
            {
                var selected = FindPath(destinationId, remainingSupplies, remainingRoutes, outgoingRoutes);
                if (selected is null)
                {
                    var units = remainingDemands[destinationId];
                    unconverted.Add(new(resource, 0, destinationId, units * quantum,
                        SupplyMissionProposalIssue.UnmatchedFlow,
                        "Allocated receipt flow could not be paired with a donor-to-recipient route path."));
                    remainingDemands[destinationId] = NoUnits;
                    break;
                }

                var (sourceId, routeIds) = selected.Value;
                var amountUnits = Math.Min(remainingSupplies[sourceId], remainingDemands[destinationId]);
                foreach (var routeId in routeIds) amountUnits = Math.Min(amountUnits, remainingRoutes[routeId]);
                if (amountUnits <= 0) throw new InvalidOperationException("Flow decomposition selected an empty path.");
                remainingSupplies[sourceId] -= amountUnits;
                remainingDemands[destinationId] -= amountUnits;
                foreach (var routeId in routeIds) remainingRoutes[routeId] -= amountUnits;

                var quantity = amountUnits * quantum;
                if (sourceId == destinationId)
                {
                    unconverted.Add(new(resource, sourceId, destinationId, quantity,
                        SupplyMissionProposalIssue.SameLocationAllocation,
                        "The allocation starts and ends at the same inventory; no transport mission was created."));
                    continue;
                }

                var target = scenario.GetLocation(destinationId);
                var forecast = ResourceForecaster.Forecast(target.Resources[resource], 0, options.Forecast);
                var deadline = Deadline(forecast, scenario.HorizonHours);
                var priority = Priority(forecast, scenario.HorizonHours);
                var requiredCapabilities = options.RequiredCapabilities.GetValueOrDefault(resource);
                if (output.Count >= options.MaximumGeneratedMissions)
                {
                    unconverted.Add(new(resource, sourceId, destinationId, quantity,
                        SupplyMissionProposalIssue.MissionLimitReached,
                        $"The configured limit of {options.MaximumGeneratedMissions} generated missions was reached."));
                    continue;
                }
                if (nextMissionId > int.MaxValue) throw new OverflowException("Generated mission ID space is exhausted.");
                var mission = new Mission((int)nextMissionId, sourceId, destinationId, resource,
                    quantity, deadline, priority, target.Resources[resource].Importance, requiredCapabilities);
                output.Add(new(mission, new(scenario.Name, scenario.GraphRevision, resource, sourceId,
                    destinationId, quantity, routeIds.AsReadOnly(), forecast.StockoutAtHours,
                    forecast.DeliveryDeadlineHours)));
                nextMissionId++;
            }
        }
    }

    private static (int SourceId, List<int> RouteIds)? FindPath(int destinationId,
        Dictionary<int, long> supplies, Dictionary<int, long> routeUnits,
        Dictionary<int, (int RouteId, int OriginId, int DestinationId)[]> outgoingRoutes)
    {
        foreach (var sourceId in supplies.Where(pair => pair.Value > 0).Select(pair => pair.Key).Order())
        {
            if (sourceId == destinationId) return (sourceId, []);
            var visited = new HashSet<int> { sourceId };
            var predecessor = new Dictionary<int, (int Previous, int RouteId)>();
            var queue = new Queue<int>();
            queue.Enqueue(sourceId);
            while (queue.TryDequeue(out var current))
            {
                if (!outgoingRoutes.TryGetValue(current, out var candidates)) continue;
                foreach (var route in candidates)
                {
                    if (routeUnits[route.RouteId] <= 0) continue;
                    if (!visited.Add(route.DestinationId)) continue;
                    predecessor.Add(route.DestinationId, (current, route.RouteId));
                    if (route.DestinationId == destinationId)
                    {
                        var path = new List<int>();
                        var cursor = destinationId;
                        while (cursor != sourceId)
                        {
                            var step = predecessor[cursor];
                            path.Add(step.RouteId);
                            cursor = step.Previous;
                        }
                        path.Reverse();
                        return (sourceId, path);
                    }
                    queue.Enqueue(route.DestinationId);
                }
            }
        }
        return null;
    }

    private static double RequiredQuantity(ResourceForecast forecast) =>
        forecast.Projection.UnmetDemand + Math.Max(0, forecast.Policy.SafetyStock - forecast.Projection.Stock);

    private static double Deadline(ResourceForecast forecast, double horizon) =>
        Math.Max(0, Math.Min(horizon, Math.Min(forecast.StockoutAtHours ?? horizon,
            forecast.DeliveryDeadlineHours ?? horizon)));

    private static int Priority(ResourceForecast forecast, double horizon)
    {
        var time = forecast.TimeToStockoutHours ?? horizon;
        var urgency = horizon == 0 ? (time == 0 ? 1 : 0) : Math.Clamp(1 - time / horizon, 0, 1);
        return 1 + (int)Math.Round(9 * urgency, MidpointRounding.AwayFromZero);
    }

    private static long NextMissionId(ScenarioSnapshot scenario)
    {
        var max = scenario.Missions.Select(item => item.Id)
            .Concat(scenario.Events.OfType<MissionGeneratedEvent>().Select(item => item.Mission.Id))
            .DefaultIfEmpty(0).Max();
        return (long)max + 1;
    }
}
