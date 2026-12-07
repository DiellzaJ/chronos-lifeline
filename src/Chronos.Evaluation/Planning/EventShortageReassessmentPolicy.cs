using Chronos.Algorithms.Allocation;
using Chronos.Algorithms.Forecasting;
using Chronos.Algorithms.Scheduling;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;

namespace Chronos.Evaluation.Planning;

/// <summary>
/// Reforecasts the post-event working inventories and proposes only residual supply. The simulator
/// invokes it after the normal strategy has rebuilt a feasible plan, so assigned and in-flight cargo
/// can be treated as commitments without coupling shortage planning to PULSE.
/// </summary>
public sealed class EventShortageReassessmentPolicy : ISimulationShortageReassessmentPolicy
{
    private readonly AutonomousOperationsOptions _options;

    public EventShortageReassessmentPolicy(AutonomousOperationsOptions options) =>
        _options = options ?? throw new ArgumentNullException(nameof(options));

    public SimulationShortageReassessmentOutcome Reassess(SimulationShortageReassessmentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var remainingHours = Math.Max(0, request.EndTimeHours - request.NowHours);
        if (remainingHours == 0) return SimulationShortageReassessmentOutcome.None("No forecast horizon remains.");
        if (request.RemainingGeneratedMissionLimit == 0)
            return SimulationShortageReassessmentOutcome.None("Generated mission limit reached.");
        if (request.Spacecraft.Count == 0)
            return SimulationShortageReassessmentOutcome.None("No currently available spacecraft can carry a new supply mission.");

        var policy = new ForecastPolicy(remainingHours, _options.Forecast.LeadTimeHours,
            _options.Forecast.DelayBufferHours, _options.Forecast.SafetyStock,
            _options.Forecast.ProductionLossFraction, _options.Forecast.ConsumptionIncreaseFraction);
        var commitments = BuildCommitments(request);
        var activeDestinations = request.Missions
            .Where(mission => mission.State == MissionState.Pending &&
                request.ReassessmentGeneratedMissionIds.Contains(mission.Id))
            .Select(mission => (mission.DestinationId, mission.CargoType)).ToHashSet();
        var generated = new List<Mission>();
        var notes = new List<string>();
        var nextId = (long)request.ReservedMissionIds.DefaultIfEmpty(0).Max() + 1;

        foreach (var resource in request.Graph.Locations.SelectMany(location => location.Resources.Keys).Distinct().Order())
        {
            if (generated.Count >= request.RemainingGeneratedMissionLimit) break;
            var required = new Dictionary<int, double>();
            var available = new Dictionary<int, double>();
            var reservedStorage = new Dictionary<int, double>();
            foreach (var location in request.Graph.Locations.OrderBy(location => location.Id))
            {
                if (!location.Resources.TryGetValue(resource, out var inventory)) continue;
                var locationCommitments = commitments.Where(item => item.DestinationId == location.Id &&
                    item.Resource == resource && item.ArrivalOffsetHours <= remainingHours).ToArray();
                var reserveSpace = locationCommitments.Sum(item => item.Amount);
                reservedStorage[location.Id] = reserveSpace;
                var forecast = ResourceForecaster.Forecast(inventory, 0, policy);
                var outstanding = ProjectNeed(inventory, policy, locationCommitments, remainingHours);
                required[location.Id] = activeDestinations.Contains((location.Id, resource)) ? 0 : outstanding;

                var reservedOutbound = request.CurrentPlan?.Assignments
                    .Where(assignment => assignment.Mission.OriginId == location.Id && assignment.Mission.CargoType == resource)
                    .Sum(assignment => assignment.Mission.CargoAmount) ?? 0;
                var baselineSurplus = inventory.IsAvailable ? Math.Max(0, Math.Min(
                    inventory.Stock - policy.SafetyStock,
                    forecast.Projection.Stock - policy.SafetyStock)) : 0;
                available[location.Id] = Math.Max(0, baselineSurplus - reservedOutbound);
            }

            var allocationPolicy = new AllocationPolicy(policy, _options.QuantityQuantum,
                _options.DistanceTicksPerUnit, _options.RiskTicksPerUnit,
                _options.ShortagePenaltyPerQuantum);
            var plan = ResourceAllocator.Allocate(AllocationNetworkBuilder.Build(request.Graph, resource,
                allocationPolicy, requiredQuantityOverrides: required,
                availableSupplyOverrides: available, reservedStorageOverrides: reservedStorage));
            var candidates = Decompose(request, resource, plan, policy, remainingHours, ref nextId,
                request.RemainingGeneratedMissionLimit - generated.Count);
            if (candidates.Count == 0) continue;

            var preview = MissionScheduler.Schedule(request.Graph, request.Spacecraft,
                request.Missions.Concat(generated).Concat(candidates), request.Scheduling).Improved;
            var feasibleIds = preview.Assignments.Select(item => item.Mission.Id).ToHashSet();
            var accepted = candidates.Where(item => feasibleIds.Contains(item.Id)).ToArray();
            generated.AddRange(accepted);
            if (accepted.Length < candidates.Count)
                notes.Add($"{candidates.Count - accepted.Length} {resource} supply candidate(s) were omitted because the current fleet could not schedule them feasibly.");
        }

        return new(Array.AsReadOnly(generated.ToArray()), Array.AsReadOnly(notes.ToArray()));
    }

    private static List<CommittedSupply> BuildCommitments(SimulationShortageReassessmentRequest request)
    {
        var result = new List<CommittedSupply>();
        var missionStates = request.Missions.ToDictionary(item => item.Id, item => item.State);
        if (request.CurrentPlan is not null)
        foreach (var assignment in request.CurrentPlan.Assignments)
        {
            var mission = assignment.Mission;
            if (missionStates.GetValueOrDefault(mission.Id) != MissionState.Assigned ||
                mission.OriginId == mission.DestinationId) continue;
            result.Add(new(mission.DestinationId, mission.CargoType, mission.CargoAmount,
                Math.Max(0, assignment.ArrivalHours - request.NowHours)));
        }
        foreach (var delivery in request.InFlightDeliveries)
            result.Add(new(delivery.DestinationId, delivery.CargoType, delivery.CargoAmount,
                Math.Max(0, delivery.ArrivalHours - request.NowHours)));
        return result;
    }

    private static double ProjectNeed(ResourceInventory inventory, ForecastPolicy policy,
        IReadOnlyList<CommittedSupply> incoming, double horizon)
    {
        var stock = inventory.IsAvailable ? inventory.Stock : 0;
        var production = inventory.IsAvailable
            ? inventory.ProductionPerHour * (1 - policy.ProductionLossFraction) : 0;
        var consumption = inventory.ConsumptionPerHour * (1 + policy.ConsumptionIncreaseFraction);
        var now = 0d;
        var unmet = 0d;
        foreach (var delivery in incoming.Where(item => item.ArrivalOffsetHours <= horizon)
                     .OrderBy(item => item.ArrivalOffsetHours))
        {
            var at = Math.Clamp(delivery.ArrivalOffsetHours, now, horizon);
            Accrue(at - now);
            now = at;
            if (inventory.IsAvailable)
                stock = Math.Min(inventory.StorageCapacity, stock + delivery.Amount);
        }
        Accrue(horizon - now);
        return unmet + Math.Max(0, policy.SafetyStock - stock);

        void Accrue(double hours)
        {
            if (hours <= 0) return;
            var raw = stock + (production - consumption) * hours;
            unmet += Math.Max(0, -raw);
            stock = Math.Clamp(raw, 0, inventory.StorageCapacity);
        }
    }

    private List<Mission> Decompose(SimulationShortageReassessmentRequest request,
        ResourceType resource, ResourceAllocationPlan plan, ForecastPolicy policy, double horizon,
        ref long nextId, int missionLimit)
    {
        var result = new List<Mission>();
        if (missionLimit <= 0) return result;
        var routeRemaining = plan.RouteFlows.ToDictionary(item => item.RouteId, item => item.Units);
        var supplyRemaining = plan.Exports.Where(item => item.Units > 0).ToDictionary(item => item.LocationId, item => item.Units);
        var demandRemaining = plan.Receipts.Where(item => item.ReceivedUnits > 0).ToDictionary(item => item.LocationId, item => item.ReceivedUnits);
        var routes = plan.RouteFlows.GroupBy(item => item.OriginId)
            .ToDictionary(group => group.Key, group => group.OrderBy(item => item.RouteId).ToArray());
        var quantum = plan.Network.Policy.QuantityQuantum;
        var capacity = request.Spacecraft.Max(ship => ship.CargoCapacity);

        foreach (var destination in demandRemaining.Keys.Order().ToArray())
        {
            while (demandRemaining[destination] > 0 && result.Count < missionLimit)
            {
                var selected = FindPath(destination, supplyRemaining, routeRemaining, routes);
                if (selected is null) break;
                var (source, routeIds) = selected.Value;
                var units = Math.Min(Math.Min(supplyRemaining[source], demandRemaining[destination]),
                    AllocationUnits(capacity, quantum));
                foreach (var routeId in routeIds) units = Math.Min(units, routeRemaining[routeId]);
                if (units <= 0) break;
                supplyRemaining[source] -= units;
                demandRemaining[destination] -= units;
                foreach (var routeId in routeIds) routeRemaining[routeId] -= units;

                if (nextId > int.MaxValue) throw new OverflowException("Generated mission ID space is exhausted.");
                var target = request.Graph.GetLocation(destination);
                var inventory = target.Resources[resource];
                var forecast = ResourceForecaster.Forecast(inventory, 0, policy);
                var deadlineOffset = Math.Max(0, Math.Min(horizon,
                    Math.Min(forecast.StockoutAtHours ?? horizon, forecast.DeliveryDeadlineHours ?? horizon)));
                var priority = horizon <= 0 ? 1 : 1 + (int)Math.Round(9 * Math.Clamp(
                    1 - (forecast.TimeToStockoutHours ?? horizon) / horizon, 0, 1), MidpointRounding.AwayFromZero);
                result.Add(new((int)nextId++, source, destination, resource, units * quantum,
                    request.NowHours + deadlineOffset, priority, inventory.Importance,
                    _options.RequiredCapabilities.GetValueOrDefault(resource)));
            }
        }
        return result;

        static long AllocationUnits(double amount, double quantum)
        {
            var units = amount / quantum;
            return units >= long.MaxValue ? long.MaxValue : (long)Math.Floor(units);
        }
    }

    private static (int Source, List<int> RouteIds)? FindPath(int destination,
        Dictionary<int, long> supplies, Dictionary<int, long> routeUnits,
        Dictionary<int, ResourceRouteFlow[]> outgoing)
    {
        foreach (var source in supplies.Where(item => item.Value > 0).Select(item => item.Key).Order())
        {
            if (source == destination) return (source, []);
            var seen = new HashSet<int> { source };
            var prior = new Dictionary<int, ResourceRouteFlow>();
            var queue = new Queue<int>();
            queue.Enqueue(source);
            while (queue.TryDequeue(out var current))
            {
                if (!outgoing.TryGetValue(current, out var candidates)) continue;
                foreach (var route in candidates)
                {
                    if (routeUnits.GetValueOrDefault(route.RouteId) <= 0 || !seen.Add(route.DestinationId)) continue;
                    prior.Add(route.DestinationId, route);
                    if (route.DestinationId == destination)
                    {
                        var path = new List<int>();
                        var cursor = destination;
                        while (cursor != source)
                        {
                            var step = prior[cursor];
                            path.Add(step.RouteId);
                            cursor = step.OriginId;
                        }
                        path.Reverse();
                        return (source, path);
                    }
                    queue.Enqueue(route.DestinationId);
                }
            }
        }
        return null;
    }

    private sealed record CommittedSupply(int DestinationId, ResourceType Resource,
        double Amount, double ArrivalOffsetHours);
}
