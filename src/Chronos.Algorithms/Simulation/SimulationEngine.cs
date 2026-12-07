using System.Diagnostics;
using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Simulation;

/// <summary>
/// Deterministic discrete-event decision simulation. Dynamic changes trigger a full scheduler rerun;
/// only direct delivery legs are executable in this baseline.
/// </summary>
public static class SimulationEngine
{
    private enum QueueKind { Arrival, Dynamic, Dispatch }

    private sealed record QueueItem(QueueKind Kind, DynamicEvent? Event = null,
        MissionAssignment? Assignment = null, int Generation = 0);

    private sealed record Shipment(MissionAssignment Assignment, Spacecraft Ship, double FuelAfter);

    public static SimulationResult Run(SimulationScenario scenario) =>
        Run(scenario, new GlobalBaselineReplanningStrategy());

    public static SimulationResult Run(SimulationScenario scenario, ISimulationReplanningStrategy replanningStrategy)
        => Run(scenario, replanningStrategy, null, null);

    public static SimulationResult Run(SimulationScenario scenario, ISimulationReplanningStrategy replanningStrategy,
        ISimulationShortageReassessmentPolicy? shortagePolicy,
        SimulationShortageReassessmentLimits? shortageLimits)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(replanningStrategy);
        if (shortagePolicy is not null && shortageLimits is null)
            throw new ArgumentNullException(nameof(shortageLimits), "Shortage reassessment requires explicit work limits.");
        var started = Stopwatch.GetTimestamp();
        var graph = SimulationScenario.Clone(scenario.Galaxy);
        var ships = scenario.Spacecraft.ToDictionary(ship => ship.Id);
        var missions = scenario.Missions.ToDictionary(mission => mission.Id);
        var completedReliability = new Dictionary<int, double>();
        foreach (var mission in missions.Values.Where(item => item.State == MissionState.Completed))
            completedReliability[mission.Id] = 1;
        foreach (var mission in missions.Values.Where(item => item.State is MissionState.Assigned))
            missions[mission.Id] = CopyState(mission, MissionState.Pending);

        var initialPopulation = TotalPopulation(graph);
        var inFlight = new Dictionary<int, Shipment>();
        var queue = new PriorityQueue<QueueItem, (double Time, int Kind, int Id)>();
        foreach (var item in scenario.Events)
            queue.Enqueue(new(QueueKind.Dynamic, Event: item), (item.OccursAtHours, (int)QueueKind.Dynamic, item.Id));

        var checkpoints = new List<SimulationCheckpoint>();
        var replanningDiagnostics = new List<SimulationReplanningDiagnostic>();
        var executedMissions = new List<SimulationMissionExecution>();
        var shortageReassessments = new List<SimulationShortageReassessmentDiagnostic>();
        var reassessmentGeneratedMissionIds = new HashSet<int>();
        MissionScheduleResult? finalPlan = null;
        var now = 0d;
        var accountedHours = 0d;
        var generation = 0;
        var eventsHandled = 0;
        var replans = 0;
        var dispatched = 0;
        var completed = missions.Values.Count(item => item.State == MissionState.Completed);
        var failed = missions.Values.Count(item => item.State == MissionState.Failed);
        var unsupported = 0;
        var shortage = 0d;
        var waste = 0d;
        var transportDistance = 0d;
        var transportTravelTime = 0d;
        var transportFuel = 0d;
        var transportRisk = 0d;
        var transportOperatingCost = 0d;
        var replanTicks = 0L;
        var reassessmentCount = 0;
        var generatedByReassessment = 0;

        void Replan(int? eventId = null, string eventType = "initial")
        {
            generation++;
            foreach (var mission in missions.Values.Where(item => item.State == MissionState.Assigned).ToArray())
                missions[mission.Id] = CopyState(mission, MissionState.Pending);

            var availableShips = ships.Values.Select(ship => new Spacecraft(ship.Id, ship.Name,
                ship.LocationId, ship.CargoCapacity, ship.FuelCapacity, ship.CurrentFuel, ship.Speed,
                Math.Max(now, ship.AvailableAtHours), ship.Reliability, ship.OperatingCostPerHour,
                ship.Capabilities)).ToArray();
            var replanStarted = Stopwatch.GetTimestamp();
            var priorPlan = finalPlan;
            var activeBefore = priorPlan?.Assignments.ToDictionary(item => item.Mission.Id);
            var outcome = replanningStrategy.Replan(new SimulationReplanningRequest(graph,
                availableShips, missions.Values.OrderBy(item => item.Id).ToArray(), priorPlan,
                eventId.HasValue ? scenario.Events.First(item => item.Id == eventId.Value) : null,
                now, scenario.Scheduling));
            finalPlan = outcome.Plan;
            replans++;
            var elapsed = Stopwatch.GetElapsedTime(replanStarted);
            replanTicks = checked(replanTicks + elapsed.Ticks);
            var changed = CountChangedAssignments(activeBefore, finalPlan.Assignments);
            var feasible = !finalPlan.Unscheduled.Any(item =>
                item.Mission.State is MissionState.Pending or MissionState.Assigned);
            replanningDiagnostics.Add(new(replanningStrategy.Kind, eventId,
                eventType, now, outcome.AffectedMissions, outcome.PreservedMissions,
                changed, outcome.UsedLocalizedRepair, outcome.UsedFullReplan,
                outcome.FallbackReason, feasible, elapsed,
                finalPlan.Assignments.Select(ToAssignmentSnapshot).ToArray()));
            foreach (var assignment in finalPlan.Assignments)
                missions[assignment.Mission.Id] = CopyState(assignment.Mission, MissionState.Assigned);

            // This Phase 8 baseline executes direct delivery legs. Positioning-leg support is
            // intentionally deferred so an empty reposition cannot be mistaken for cargo transit.
            foreach (var assignment in finalPlan.Assignments)
            {
                if (assignment.PositioningLeg is not null)
                {
                    unsupported++;
                    continue;
                }
                var id = assignment.Mission.Id;
                queue.Enqueue(new(QueueKind.Dispatch, Assignment: assignment, Generation: generation),
                    (assignment.DepartureHours, (int)QueueKind.Dispatch, id));
            }
            if (eventId.HasValue)
                checkpoints.Add(new(eventId.Value, eventType, now, finalPlan.Assignments.Count,
                    finalPlan.Unscheduled.Count, graph.Revision, elapsed));
        }

        Replan();
        while (queue.TryDequeue(out var item, out var priority))
        {
            if (priority.Time > scenario.EndTimeHours) break;
            Advance(graph, priority.Time, inFlight.Values, ref accountedHours, ref shortage, ref waste);
            now = priority.Time;
            switch (item.Kind)
            {
                case QueueKind.Dynamic:
                    ApplyEvent(item.Event!, graph, ships, missions, inFlight,
                        ref failed, ref eventsHandled);
                    Replan(item.Event!.Id, item.Event.GetType().Name);
                    if (shortagePolicy is not null && ShouldReassessShortage(item.Event) &&
                        reassessmentCount < shortageLimits!.MaximumReassessments)
                    {
                        reassessmentCount++;
                        var reservedIds = missions.Keys.Concat(scenario.Events.OfType<MissionGeneratedEvent>()
                            .Select(generated => generated.Mission.Id)).ToHashSet();
                        var inFlightDeliveries = inFlight.Values.Select(shipment => new SimulationInFlightDelivery(
                            shipment.Assignment.Mission.Id, shipment.Ship.Id,
                            shipment.Assignment.Mission.DestinationId, shipment.Assignment.Mission.CargoType,
                            shipment.Assignment.Mission.CargoAmount, shipment.Assignment.ArrivalHours)).ToArray();
                        var remainingGeneratedLimit = Math.Max(0,
                            shortageLimits.MaximumGeneratedMissions - generatedByReassessment);
                        var availableForReassessment = ships.Values.OrderBy(ship => ship.Id).Select(ship =>
                            new Spacecraft(ship.Id, ship.Name, ship.LocationId, ship.CargoCapacity,
                                ship.FuelCapacity, ship.CurrentFuel, ship.Speed,
                                Math.Max(now, ship.AvailableAtHours), ship.Reliability,
                                ship.OperatingCostPerHour, ship.Capabilities)).ToArray();
                        var reassessment = shortagePolicy.Reassess(new(graph,
                            availableForReassessment,
                            missions.Values.OrderBy(mission => mission.Id).ToArray(), finalPlan,
                            inFlightDeliveries, item.Event, now, scenario.EndTimeHours, reservedIds,
                            reassessmentGeneratedMissionIds, reassessmentCount,
                            remainingGeneratedLimit, scenario.Scheduling));
                        var newIds = new List<int>();
                        foreach (var mission in reassessment.NewMissions)
                        {
                            if (remainingGeneratedLimit <= newIds.Count)
                                throw new InvalidOperationException("Shortage policy exceeded the configured generated-mission limit.");
                            if (mission.State != MissionState.Pending || reservedIds.Contains(mission.Id))
                                throw new InvalidOperationException($"Shortage policy returned non-pending or duplicate mission {mission.Id}.");
                            _ = graph.GetLocation(mission.OriginId);
                            _ = graph.GetLocation(mission.DestinationId);
                            missions.Add(mission.Id, mission);
                            reservedIds.Add(mission.Id);
                            reassessmentGeneratedMissionIds.Add(mission.Id);
                            newIds.Add(mission.Id);
                        }
                        generatedByReassessment += newIds.Count;
                        shortageReassessments.Add(new(item.Event.Id, now, reassessmentCount,
                            Array.AsReadOnly(newIds.ToArray()), Array.AsReadOnly(reassessment.Notes.ToArray())));
                        if (newIds.Count > 0)
                            Replan(item.Event.Id, "ShortageReassessment");
                    }
                    else if (shortagePolicy is not null && ShouldReassessShortage(item.Event))
                    {
                        shortageReassessments.Add(new(item.Event.Id, now, reassessmentCount,
                            Array.AsReadOnly(Array.Empty<int>()),
                            Array.AsReadOnly(new[] { "Configured event reassessment limit reached; this event was not reassessed." })));
                    }
                    break;
                case QueueKind.Dispatch:
                    if (item.Generation != generation || !ships.TryGetValue(item.Assignment!.SpacecraftId, out var ship))
                        break;
                    if (!TryDispatch(item.Assignment, ship, graph, inFlight, missions))
                    {
                        missions[item.Assignment.Mission.Id] = CopyState(item.Assignment.Mission, MissionState.Failed);
                        failed++;
                        Replan();
                        break;
                    }
                    ships.Remove(ship.Id);
                    dispatched++;
                    var deliveryTotals = item.Assignment.DeliveryLeg.Totals;
                    transportDistance = SumFinite(transportDistance, deliveryTotals.Distance);
                    transportTravelTime = SumFinite(transportTravelTime, deliveryTotals.TravelTimeHours);
                    transportFuel = SumFinite(transportFuel, deliveryTotals.Fuel);
                    transportRisk = SumFinite(transportRisk, deliveryTotals.RiskExposure);
                    transportOperatingCost = SumFinite(transportOperatingCost,
                        deliveryTotals.TravelTimeHours * ship.OperatingCostPerHour);
                    executedMissions.Add(new(item.Assignment.Mission.Id, ship.Id, now,
                        item.Assignment.ArrivalHours,
                        Array.AsReadOnly(item.Assignment.DeliveryLeg.RouteIds.ToArray()),
                        item.Assignment.Mission.CargoType, item.Assignment.Mission.CargoAmount,
                        MissionState.InTransit, MissionState.InTransit,
                        new(deliveryTotals.Distance, deliveryTotals.TravelTimeHours, deliveryTotals.Fuel,
                            deliveryTotals.RiskExposure,
                            deliveryTotals.TravelTimeHours * ship.OperatingCostPerHour)));
                    queue.Enqueue(new(QueueKind.Arrival, Assignment: item.Assignment, Generation: item.Generation),
                        (item.Assignment.ArrivalHours, (int)QueueKind.Arrival, item.Assignment.Mission.Id));
                    break;
                case QueueKind.Arrival:
                    if (!inFlight.ContainsKey(item.Assignment!.SpacecraftId)) break;
                    if (Complete(item.Assignment!, graph, ships, inFlight, missions, out var reliability))
                    {
                        completed++;
                        completedReliability[item.Assignment.Mission.Id] = reliability;
                    }
                    else
                    {
                        missions[item.Assignment!.Mission.Id] = CopyState(item.Assignment.Mission, MissionState.Failed);
                        failed++;
                    }
                    Replan();
                    break;
            }
        }

        Advance(graph, scenario.EndTimeHours, inFlight.Values, ref accountedHours, ref shortage, ref waste);
        now = scenario.EndTimeHours;
        var score = Score(graph, missions.Values, initialPopulation, scenario.Scoring, completedReliability);
        var elapsedTotal = Stopwatch.GetElapsedTime(started);
        var stats = new SimulationStatistics(eventsHandled, replans, dispatched, completed, failed,
            unsupported, shortage, waste, elapsedTotal, TimeSpan.FromTicks(replanTicks));
        var replanningSummary = new SimulationReplanningSummary(
            replanningDiagnostics.Count(item => item.UsedFullReplan),
            replanningDiagnostics.Count(item => item.UsedLocalizedRepair),
            replanningDiagnostics.Count(item => item.FallbackReason is not null),
            replanningDiagnostics.Count(item => item.Feasible),
            replanningDiagnostics.Count(item => !item.Feasible),
            TimeSpan.FromTicks(replanningDiagnostics.Sum(item => item.Elapsed.Ticks)));
        var finalStates = missions.ToDictionary(item => item.Key, item => item.Value.State);
        var finalizedExecutions = executedMissions.Select(item => item with
        {
            FinalState = finalStates.GetValueOrDefault(item.MissionId, MissionState.Failed)
        }).ToArray();
        return new SimulationResult(graph, ships.Values, missions.Values, checkpoints, finalPlan, score, stats,
            replanningStrategy.Kind, replanningDiagnostics, replanningSummary,
            new(transportDistance, transportTravelTime, transportFuel, transportRisk, transportOperatingCost),
            finalizedExecutions, shortageReassessments);
    }

    private static bool ShouldReassessShortage(DynamicEvent item) =>
        item is ResourceChangedEvent or ColonyDiscoveredEvent;

    private static int CountChangedAssignments(Dictionary<int, MissionAssignment>? previous,
        IEnumerable<MissionAssignment> current)
    {
        if (previous is null) return current.Count();
        var changed = 0;
        foreach (var assignment in current)
        {
            if (!previous.TryGetValue(assignment.Mission.Id, out var old) ||
                old.SpacecraftId != assignment.SpacecraftId ||
                !old.DeliveryLeg.RouteIds.SequenceEqual(assignment.DeliveryLeg.RouteIds) ||
                !NullableRouteIdsEqual(old.PositioningLeg, assignment.PositioningLeg) ||
                old.DepartureHours != assignment.DepartureHours ||
                old.ArrivalHours != assignment.ArrivalHours)
                changed++;
        }
        return changed;

        static bool NullableRouteIdsEqual(ScheduleLeg? left, ScheduleLeg? right) =>
            left is null ? right is null : right is not null && left.RouteIds.SequenceEqual(right.RouteIds);
    }

    private static SimulationAssignmentSnapshot ToAssignmentSnapshot(MissionAssignment assignment) => new(
        assignment.Mission.Id, assignment.SpacecraftId,
        Array.AsReadOnly(assignment.PositioningLeg?.RouteIds.ToArray() ?? []),
        Array.AsReadOnly(assignment.DeliveryLeg.RouteIds.ToArray()),
        assignment.DepartureHours, assignment.ArrivalHours);

    private static void ApplyEvent(DynamicEvent item, GalaxyGraph graph, Dictionary<int, Spacecraft> ships,
        Dictionary<int, Mission> missions, Dictionary<int, Shipment> inFlight,
        ref int failed, ref int eventsHandled)
    {
        switch (item)
        {
            case RouteChangedEvent route:
                graph.UpdateRouteMetrics(route.RouteId, route.NewMetrics);
                break;
            case ShipIncidentEvent incident:
                ships.Remove(incident.SpacecraftId);
                if (inFlight.Remove(incident.SpacecraftId, out var lost))
                {
                    missions[lost.Assignment.Mission.Id] = CopyState(lost.Assignment.Mission, MissionState.Failed);
                    failed++;
                }
                break;
            case ResourceChangedEvent resource:
                ReplaceInventory(graph, resource.LocationId, resource.NewInventory);
                break;
            case PopulationChangedEvent population:
                var location = graph.GetLocation(population.LocationId);
                graph.UpdateLocation(CopyLocation(location, population.NewPopulation, location.Resources.Values));
                break;
            case ColonyDiscoveredEvent colony:
                graph.AddLocation(colony.Colony);
                break;
            case MissionGeneratedEvent generated:
                missions.Add(generated.Mission.Id, generated.Mission);
                break;
            default:
                throw new NotSupportedException($"Unsupported event type {item.GetType().Name}.");
        }
        eventsHandled++;
    }

    private static bool TryDispatch(MissionAssignment assignment, Spacecraft ship, GalaxyGraph graph,
        Dictionary<int, Shipment> inFlight, Dictionary<int, Mission> missions)
    {
        var mission = missions[assignment.Mission.Id];
        if (mission.State != MissionState.Assigned || assignment.ArrivalHours > mission.DeadlineHours)
            return false;
        var source = graph.GetLocation(mission.OriginId);
        if (!source.Resources.TryGetValue(mission.CargoType, out var inventory) || !inventory.IsAvailable ||
            inventory.Stock < mission.CargoAmount)
            return false;
        var fuelAfter = ship.CurrentFuel - assignment.DeliveryLeg.Totals.Fuel;
        if (!double.IsFinite(fuelAfter) || fuelAfter < 0) return false;
        if (mission.OriginId != mission.DestinationId)
        {
            var destination = graph.GetLocation(mission.DestinationId);
            if (!destination.Resources.TryGetValue(mission.CargoType, out var receiving) || !receiving.IsAvailable)
                return false;
            var alreadyIncoming = inFlight.Values.Where(value => value.Assignment.Mission.DestinationId == mission.DestinationId &&
                    value.Assignment.Mission.CargoType == mission.CargoType)
                .Sum(value => value.Assignment.Mission.CargoAmount);
            if (inventory.Stock - mission.CargoAmount < 0 ||
                receiving.Stock + alreadyIncoming + mission.CargoAmount > receiving.StorageCapacity)
                return false;
        }
        ReplaceInventory(graph, mission.OriginId, new ResourceInventory(inventory.Type,
            inventory.Stock - mission.CargoAmount, inventory.StorageCapacity, inventory.ProductionPerHour,
            inventory.ConsumptionPerHour, inventory.Importance, inventory.IsAvailable));
        inFlight.Add(ship.Id, new Shipment(assignment, ship, fuelAfter));
        missions[mission.Id] = CopyState(mission, MissionState.InTransit);
        return true;
    }

    private static bool Complete(MissionAssignment assignment, GalaxyGraph graph,
        Dictionary<int, Spacecraft> ships, Dictionary<int, Shipment> inFlight, Dictionary<int, Mission> missions,
        out double reliability)
    {
        reliability = 0;
        var shipId = assignment.SpacecraftId;
        if (!inFlight.Remove(shipId, out var shipment)) return false;
        var mission = assignment.Mission;
        var destination = graph.GetLocation(mission.DestinationId);
        var original = shipment.Ship;
        ships[shipId] = new Spacecraft(original.Id, original.Name, mission.DestinationId,
            original.CargoCapacity, original.FuelCapacity, shipment.FuelAfter, original.Speed,
            assignment.ArrivalHours, original.Reliability, original.OperatingCostPerHour, original.Capabilities);
        if (!destination.Resources.TryGetValue(mission.CargoType, out var inventory) || !inventory.IsAvailable ||
            inventory.Stock + mission.CargoAmount > inventory.StorageCapacity)
            return false;
        ReplaceInventory(graph, mission.DestinationId, new ResourceInventory(inventory.Type,
            inventory.Stock + mission.CargoAmount, inventory.StorageCapacity, inventory.ProductionPerHour,
            inventory.ConsumptionPerHour, inventory.Importance, inventory.IsAvailable));
        missions[mission.Id] = CopyState(mission, MissionState.Completed);
        reliability = assignment.Reliability;
        return true;
    }

    private static void Advance(GalaxyGraph graph, double targetHours, IEnumerable<Shipment> shipments,
        ref double accountedHours, ref double shortage, ref double waste)
    {
        var delta = targetHours - accountedHours;
        if (delta < 0) throw new InvalidOperationException("Simulation event queue moved backwards.");
        if (delta == 0) return;
        var reservations = new Dictionary<(int Location, ResourceType Type), double>();
        foreach (var shipment in shipments)
        {
            var key = (shipment.Assignment.Mission.DestinationId, shipment.Assignment.Mission.CargoType);
            reservations[key] = reservations.GetValueOrDefault(key) + shipment.Assignment.Mission.CargoAmount;
        }
        foreach (var location in graph.Locations.ToArray())
        {
            var resources = new List<ResourceInventory>(location.Resources.Count);
            foreach (var inventory in location.Resources.Values)
            {
                if (!inventory.IsAvailable)
                {
                    shortage = Finite(shortage + inventory.ConsumptionPerHour * delta);
                    resources.Add(inventory);
                    continue;
                }
                var supply = Finite(inventory.Stock + inventory.ProductionPerHour * delta);
                var demand = Finite(inventory.ConsumptionPerHour * delta);
                var rawEnd = supply - demand;
                var incoming = reservations.GetValueOrDefault((location.Id, inventory.Type));
                var usableCapacity = Math.Max(0, inventory.StorageCapacity - incoming);
                var ending = Math.Clamp(rawEnd, 0, usableCapacity);
                shortage = Finite(shortage + Math.Max(0, demand - supply));
                waste = Finite(waste + Math.Max(0, rawEnd - usableCapacity));
                resources.Add(new ResourceInventory(inventory.Type, ending, inventory.StorageCapacity,
                    inventory.ProductionPerHour, inventory.ConsumptionPerHour, inventory.Importance, true));
            }
            graph.UpdateLocation(CopyLocation(location, location.Population, resources));
        }
        accountedHours = targetHours;
    }

    private static SimulationScore Score(GalaxyGraph graph, IEnumerable<Mission> missions,
        long initialPopulation, SimulationScoringPolicy policy, IReadOnlyDictionary<int, double> reliabilityByMission)
    {
        var population = TotalPopulation(graph);
        var survival = initialPopulation == 0 ? 1 : Math.Clamp((double)population / initialPopulation, 0, 1);
        var inventories = graph.Locations.SelectMany(location => location.Resources.Values).ToArray();
        var security = inventories.Length == 0 ? 1 : inventories.Average(item => !item.IsAvailable || item.StorageCapacity == 0
            ? 0 : Math.Clamp(item.Stock / item.StorageCapacity, 0, 1));
        var allMissions = missions.ToArray();
        var totalUtility = allMissions.Sum(MissionScheduleResult.Utility);
        var completedUtility = allMissions.Where(item => item.State == MissionState.Completed)
            .Sum(MissionScheduleResult.Utility);
        if (!double.IsFinite(totalUtility) || !double.IsFinite(completedUtility))
            throw new OverflowException("Simulation mission score exceeded the finite double range.");
        var missionCompletion = totalUtility > 0 ? Math.Clamp(completedUtility / totalUtility, 0, 1)
            : allMissions.Length == 0 ? 1 : (double)allMissions.Count(item => item.State == MissionState.Completed) / allMissions.Length;
        var completedMissions = allMissions.Where(item => item.State == MissionState.Completed).ToArray();
        var reliability = completedMissions.Length == 0
            ? allMissions.Length == 0 ? 1 : 0
            : completedMissions.Average(item => reliabilityByMission.GetValueOrDefault(item.Id));
        var total = Math.Clamp(100 * (policy.PopulationWeight * survival + policy.ResourceSecurityWeight * security +
            policy.MissionCompletionWeight * missionCompletion + policy.ReliabilityWeight * reliability), 0, 100);
        return new(total, survival, security, missionCompletion, reliability);
    }

    private static void ReplaceInventory(GalaxyGraph graph, int locationId, ResourceInventory replacement)
    {
        var location = graph.GetLocation(locationId);
        var resources = location.Resources.Values.Where(item => item.Type != replacement.Type).Append(replacement);
        graph.UpdateLocation(CopyLocation(location, location.Population, resources));
    }

    private static Location CopyLocation(Location old, long population, IEnumerable<ResourceInventory> resources) =>
        new(old.Id, old.Name, old.Kind, old.Position, population, old.TechnologyLevel,
            old.DefenseLevel, old.StrategicImportance, resources);

    private static Mission CopyState(Mission mission, MissionState state) => new(mission.Id,
        mission.OriginId, mission.DestinationId, mission.CargoType, mission.CargoAmount,
        mission.DeadlineHours, mission.Priority, mission.Importance, mission.RequiredCapabilities, state);

    private static long TotalPopulation(GalaxyGraph graph) => graph.Locations.Aggregate(0L,
        (total, location) => checked(total + location.Population));

    private static double Finite(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("Simulation accounting exceeded the finite double range.");

    private static double SumFinite(double total, double amount) => Finite(total + amount);
}
