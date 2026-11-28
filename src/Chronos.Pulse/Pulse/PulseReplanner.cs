using System.Diagnostics;
using Chronos.Algorithms.Forecasting;
using Chronos.Algorithms.Scheduling;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Pulse;

/// <summary>
/// PULSE: regret-ranked, dependency-closed schedule repair with hard-constraint validation
/// and deterministic full-replanning fallback.
/// </summary>
public static class PulseReplanner
{
    private const double UrgencyHorizonHours = 24;

    /// <summary>
    /// Replans against a post-event graph/state snapshot. <paramref name="triggeringEvent"/>
    /// identifies changed dependencies; its payload must already be applied to <paramref name="graph"/>.
    /// </summary>
    public static PulseRepairResult Replan(GalaxyGraph graph, IEnumerable<Spacecraft> spacecraft,
        IEnumerable<Mission> missions, MissionScheduleResult? previousPlan, DynamicEvent? triggeringEvent,
        double nowHours, PulseRepairOptions? options = null)
        => ReplanCore(graph, spacecraft, missions, previousPlan, triggeringEvent, nowHours, options, null);

    private static PulseRepairResult ReplanCore(GalaxyGraph graph, IEnumerable<Spacecraft> spacecraft,
        IEnumerable<Mission> missions, MissionScheduleResult? previousPlan, DynamicEvent? triggeringEvent,
        double nowHours, PulseRepairOptions? options, GalaxyGraph? planningGraphOverride)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(spacecraft);
        ArgumentNullException.ThrowIfNull(missions);
        if (!double.IsFinite(nowHours) || nowHours < 0) throw new ArgumentOutOfRangeException(nameof(nowHours));
        options ??= new PulseRepairOptions();
        var started = Stopwatch.GetTimestamp();
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var ships = NormalizeAvailability(spacecraft.ToArray(), nowHours);
        var currentMissions = missions.ToArray();
        EnsureUnique(ships.Select(item => item.Id), "spacecraft");
        EnsureUnique(currentMissions.Select(item => item.Id), "mission");
        foreach (var ship in ships) _ = graph.GetLocation(ship.LocationId);
        var active = currentMissions.Where(item => item.State is MissionState.Pending or MissionState.Assigned)
            .ToDictionary(item => item.Id);
        var planningGraph = planningGraphOverride ?? ApplyInTransitReservations(graph, currentMissions);

        PulseRepairResult Finish(MissionScheduleResult plan, bool localized, PulseFallbackReason reason,
            int seeded, int affected, int preserved, int expansions, double regret)
        {
            var elapsed = Stopwatch.GetElapsedTime(started);
            var allocated = Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - allocatedBefore);
            return new(plan, new(localized, reason, seeded, affected, preserved, expansions,
                regret, allocated, elapsed));
        }

        PulseRepairResult Full(PulseFallbackReason reason, int seeded = 0, int affected = 0,
            int preserved = 0, int expansions = 0, double regret = 0)
        {
            var full = MissionScheduler.Schedule(planningGraph, ships, currentMissions, options.Scheduling).Improved;
            var plan = CopyPlan(graph.Revision, full.Assignments.ToList(), full.Unscheduled.ToList(), full.Statistics);
            return Finish(plan, false, reason, seeded, affected, preserved, expansions, regret);
        }

        if (previousPlan is null) return Full(PulseFallbackReason.NoPreviousPlan);

        var activeUnscheduled = previousPlan.Unscheduled.Where(item =>
                active.ContainsKey(item.Mission.Id)).Select(item => item.Mission.Id).ToHashSet();
        if (activeUnscheduled.Count != 0)
            return Full(PulseFallbackReason.NewOrUnscheduledMission, activeUnscheduled.Count);

        var activePriorAssignments = previousPlan.Assignments
            .Where(item => active.ContainsKey(item.Mission.Id)).ToArray();
        foreach (var assignment in activePriorAssignments)
            if (!SameMission(assignment.Mission, active[assignment.Mission.Id]))
                return Full(PulseFallbackReason.NewOrUnscheduledMission);
        var indexedIds = activePriorAssignments.Select(item => item.Mission.Id).ToHashSet();
        if (active.Keys.Any(id => !indexedIds.Contains(id)))
            return Full(PulseFallbackReason.NewOrUnscheduledMission);

        var index = new DecisionDependencyIndex(activePriorAssignments);
        var seeds = SeedDependencies(index, triggeringEvent);
        var seedCount = seeds.Count;
        var affectedIds = new HashSet<int>(seeds);
        var work = new Queue<int>(seeds.Order());
        var expandedShips = new HashSet<int>();
        var expandedInventories = new HashSet<DecisionDependencyIndex.InventoryKey>();
        var expansions = 0;

        while (work.TryDequeue(out var missionId))
        {
            if (++expansions > options.MaximumDependencyExpansions)
                return Full(PulseFallbackReason.DependencyBudgetExceeded, seedCount,
                    affectedIds.Count, activePriorAssignments.Length - affectedIds.Count, expansions);
            if (!index.TryGetAssignment(missionId, out var assignment)) continue;
            if (expandedShips.Add(assignment.SpacecraftId)) Add(index.ForShip(assignment.SpacecraftId));
            var sourceKey = new DecisionDependencyIndex.InventoryKey(assignment.Mission.OriginId,
                assignment.Mission.CargoType);
            if (expandedInventories.Add(sourceKey))
                Add(index.ForInventory(sourceKey.LocationId, sourceKey.ResourceType));
            var destinationKey = new DecisionDependencyIndex.InventoryKey(assignment.Mission.DestinationId,
                assignment.Mission.CargoType);
            if (expandedInventories.Add(destinationKey))
                Add(index.ForInventory(destinationKey.LocationId, destinationKey.ResourceType));
        }

        if (affectedIds.Count > options.MaximumAffectedMissions)
            return Full(PulseFallbackReason.AffectedSetTooLarge, seedCount, affectedIds.Count,
                activePriorAssignments.Length - affectedIds.Count, expansions);

        var preservedAssignments = activePriorAssignments.Where(item => !affectedIds.Contains(item.Mission.Id)).ToArray();
        if (affectedIds.Count == 0)
        {
            var noChange = CopyPlan(graph.Revision, activePriorAssignments.ToList(),
                NonActiveMissions(currentMissions), previousPlan.Statistics);
            if (!ValidateMergedPlan(graph, ships, currentMissions, noChange, nowHours,
                    options.Scheduling.MinimumReliability))
                return Full(PulseFallbackReason.MergedPlanInvalid, seedCount, 0,
                    preservedAssignments.Length, expansions);
            return Finish(noChange, true, PulseFallbackReason.None, seedCount, 0,
                preservedAssignments.Length, expansions, 0);
        }

        var regretByMission = new Dictionary<int, double>();
        var regretPriority = new Dictionary<int, double>();
        foreach (var id in affectedIds.Order())
        {
            var mission = active[id];
            index.TryGetAssignment(id, out var priorAssignment);
            var regret = EstimateDelayRegret(graph, mission, priorAssignment, nowHours);
            regretByMission.Add(id, regret);
            regretPriority.Add(id, regret);
        }
        var totalRegret = regretByMission.Values.Sum();
        if (!double.IsFinite(totalRegret)) throw new OverflowException("PULSE regret total exceeded the finite double range.");

        var blockedShips = preservedAssignments.Select(item => item.SpacecraftId).ToHashSet();
        var repairShips = ships.Where(ship => !blockedShips.Contains(ship.Id)).ToArray();
        var repairMissions = affectedIds.Order().Select(id => active[id]).ToArray();
        var repair = MissionScheduler.ScheduleByPriority(planningGraph, repairShips, repairMissions,
            options.Scheduling, regretPriority).Improved;
        var mergedAssignments = preservedAssignments.Concat(repair.Assignments)
            .OrderBy(item => item.Mission.Id).ToList();
        var mergedUnscheduled = NonActiveMissions(currentMissions).Concat(repair.Unscheduled).ToList();
        var candidate = CopyPlan(graph.Revision, mergedAssignments, mergedUnscheduled,
            repair.Statistics);

        if (!ValidateMergedPlan(graph, ships, currentMissions, candidate, nowHours,
                options.Scheduling.MinimumReliability))
            return Full(PulseFallbackReason.MergedPlanInvalid, seedCount, affectedIds.Count,
                preservedAssignments.Length, expansions, totalRegret);
        return Finish(candidate, true, PulseFallbackReason.None, seedCount, affectedIds.Count,
            preservedAssignments.Length, expansions, totalRegret);

        void Add(IEnumerable<int> dependents)
        {
            foreach (var dependent in dependents.Order())
                if (affectedIds.Add(dependent)) work.Enqueue(dependent);
        }
    }

    public static PulseComparisonResult Compare(GalaxyGraph graph, IEnumerable<Spacecraft> spacecraft,
        IEnumerable<Mission> missions, MissionScheduleResult previousPlan, DynamicEvent? triggeringEvent,
        double nowHours, PulseRepairOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(spacecraft);
        ArgumentNullException.ThrowIfNull(missions);
        ArgumentNullException.ThrowIfNull(previousPlan);
        options ??= new PulseRepairOptions();
        var ships = spacecraft.ToArray();
        var inputMissions = missions.ToArray();
        if (!double.IsFinite(nowHours) || nowHours < 0) throw new ArgumentOutOfRangeException(nameof(nowHours));
        ships = NormalizeAvailability(ships, nowHours);
        var planningGraph = ApplyInTransitReservations(graph, inputMissions);

        var greedyBefore = GC.GetAllocatedBytesForCurrentThread();
        var greedyStarted = Stopwatch.GetTimestamp();
        var greedy = MissionScheduler.ScheduleFirstFeasible(planningGraph, ships, inputMissions, options.Scheduling);
        var greedyBytes = GC.GetAllocatedBytesForCurrentThread() - greedyBefore;
        var greedyElapsed = Stopwatch.GetElapsedTime(greedyStarted);

        var fullBefore = GC.GetAllocatedBytesForCurrentThread();
        var fullStarted = Stopwatch.GetTimestamp();
        var fullReport = MissionScheduler.Schedule(planningGraph, ships, inputMissions, options.Scheduling);
        var fullBytes = GC.GetAllocatedBytesForCurrentThread() - fullBefore;
        var fullElapsed = Stopwatch.GetElapsedTime(fullStarted);

        var pulse = ReplanCore(graph, ships, inputMissions, previousPlan, triggeringEvent, nowHours,
            options, planningGraph);
        var greedyPlan = CopyPlan(graph.Revision, greedy.Assignments.ToList(), greedy.Unscheduled.ToList(), greedy.Statistics);
        var fullPlan = CopyPlan(graph.Revision, fullReport.Improved.Assignments.ToList(),
            fullReport.Improved.Unscheduled.ToList(), fullReport.Improved.Statistics);
        var greedyMetrics = Metrics(greedyPlan, greedyElapsed, greedyBytes);
        var fullMetrics = Metrics(fullPlan, fullElapsed, fullBytes);
        var pulseMetrics = Metrics(pulse.Plan, pulse.Diagnostics.Elapsed, pulse.Diagnostics.ManagedAllocatedBytes);
        return new(greedyPlan, fullPlan, pulse, greedyMetrics, fullMetrics, pulseMetrics);
    }

    private static HashSet<int> SeedDependencies(DecisionDependencyIndex index, DynamicEvent? item)
    {
        var seeds = new HashSet<int>();
        switch (item)
        {
            case RouteChangedEvent route:
                seeds.UnionWith(index.ForRoute(route.RouteId));
                break;
            case ShipIncidentEvent incident:
                seeds.UnionWith(index.ForShip(incident.SpacecraftId));
                break;
            case ResourceChangedEvent resource:
                seeds.UnionWith(index.ForInventory(resource.LocationId, resource.NewInventory.Type));
                break;
            case PopulationChangedEvent population:
                seeds.UnionWith(index.ForLocation(population.LocationId));
                break;
            case MissionGeneratedEvent:
                // A new mission can compete for any ship or shared inventory reservation.
                break;
            case ColonyDiscoveredEvent:
                break;
            case null:
                break;
            default:
                throw new NotSupportedException($"PULSE has no dependency mapping for {item.GetType().Name}.");
        }
        return seeds;
    }

    private static double EstimateDelayRegret(GalaxyGraph graph, Mission mission,
        MissionAssignment previousAssignment, double nowHours)
    {
        var slack = Math.Max(0, mission.DeadlineHours - nowHours);
        var deadlinePressure = Math.Clamp(1 - slack / UrgencyHorizonHours, 0, 1);
        var shortagePressure = 0d;
        var destination = graph.GetLocation(mission.DestinationId);
        if (destination.Resources.TryGetValue(mission.CargoType, out var inventory))
        {
            var forecast = ResourceForecaster.Forecast(inventory, nowHours,
                new ForecastPolicy(UrgencyHorizonHours));
            if (forecast.TimeToStockoutHours.HasValue)
            {
                var deliveryDelay = Math.Max(0, previousAssignment.ArrivalHours - nowHours);
                var remainingShortageSlack = forecast.TimeToStockoutHours.Value - deliveryDelay;
                shortagePressure = Math.Clamp(1 - remainingShortageSlack / UrgencyHorizonHours, 0, 1);
            }
        }
        var populationPressure = Math.Clamp(Math.Log(1 + (double)destination.Population) /
            Math.Log(1 + 100_000), 0, 1);
        var importance = destination.Resources.TryGetValue(mission.CargoType, out var resource)
            ? resource.Importance / (1 + resource.Importance) : 0;
        var strategic = destination.StrategicImportance / (1 + destination.StrategicImportance);
        var riskExposure = previousAssignment.DeliveryLeg.Totals.RiskExposure +
            (previousAssignment.PositioningLeg?.Totals.RiskExposure ?? 0);
        var riskPressure = 0.5 * (1 - previousAssignment.Reliability) +
            0.5 * (riskExposure / (1 + riskExposure));
        var feasibility = previousAssignment.RouteSearchIncomplete ? 0.5 : 1;
        var urgency = 0.25 * deadlinePressure + 0.30 * shortagePressure +
            0.15 * populationPressure + 0.10 * importance + 0.10 * strategic +
            0.05 * riskPressure + 0.05 * feasibility;
        var regret = MissionScheduleResult.Utility(mission) * urgency;
        return double.IsFinite(regret) ? regret : throw new OverflowException("PULSE delay regret exceeded the finite double range.");
    }

    private static Spacecraft[] NormalizeAvailability(Spacecraft[] ships, double nowHours) => ships
        .Select(ship => new Spacecraft(ship.Id, ship.Name, ship.LocationId, ship.CargoCapacity,
            ship.FuelCapacity, ship.CurrentFuel, ship.Speed, Math.Max(nowHours, ship.AvailableAtHours),
            ship.Reliability, ship.OperatingCostPerHour, ship.Capabilities)).ToArray();

    private static GalaxyGraph ApplyInTransitReservations(GalaxyGraph graph, Mission[] missions)
    {
        var reservations = missions.Where(item => item.State == MissionState.InTransit)
            .GroupBy(item => new DecisionDependencyIndex.InventoryKey(item.DestinationId, item.CargoType))
            .ToArray();
        if (reservations.Length == 0) return graph;
        var copy = SimulationScenario.Clone(graph);
        foreach (var group in reservations)
        {
            var location = copy.GetLocation(group.Key.LocationId);
            if (!location.Resources.TryGetValue(group.Key.ResourceType, out var inventory)) continue;
            var reserved = group.Sum(item => item.CargoAmount);
            var effectiveStorage = Math.Max(inventory.Stock, inventory.StorageCapacity - reserved);
            var replacement = new ResourceInventory(inventory.Type, inventory.Stock, effectiveStorage,
                inventory.ProductionPerHour, inventory.ConsumptionPerHour, inventory.Importance,
                inventory.IsAvailable);
            var resources = location.Resources.Values.Where(item => item.Type != replacement.Type).Append(replacement);
            copy.UpdateLocation(new Location(location.Id, location.Name, location.Kind, location.Position,
                location.Population, location.TechnologyLevel, location.DefenseLevel,
                location.StrategicImportance, resources));
        }
        return copy;
    }

    private static bool ValidateMergedPlan(GalaxyGraph graph, Spacecraft[] ships,
        Mission[] missions, MissionScheduleResult plan, double nowHours, double minimumReliability)
    {
        var shipById = ships.ToDictionary(item => item.Id);
        var missionById = missions.ToDictionary(item => item.Id);
        var assignmentIds = new HashSet<int>();
        var activeIds = missionById.Values.Where(item => item.State is MissionState.Pending or MissionState.Assigned)
            .Select(item => item.Id).ToHashSet();
        var accountedIds = new HashSet<int>();
        var outgoing = new Dictionary<DecisionDependencyIndex.InventoryKey, double>();
        var incoming = new Dictionary<DecisionDependencyIndex.InventoryKey, double>();
        var assignmentsByShip = new Dictionary<int, List<MissionAssignment>>();
        foreach (var mission in missions.Where(item => item.State == MissionState.InTransit))
        {
            var key = new DecisionDependencyIndex.InventoryKey(mission.DestinationId, mission.CargoType);
            if (!graph.GetLocation(key.LocationId).Resources.ContainsKey(key.ResourceType)) return false;
            incoming[key] = incoming.GetValueOrDefault(key) + mission.CargoAmount;
        }

        foreach (var assignment in plan.Assignments)
        {
            var mission = assignment.Mission;
            if (!assignmentIds.Add(mission.Id) || !accountedIds.Add(mission.Id) ||
                !activeIds.Contains(mission.Id) || !missionById.TryGetValue(mission.Id, out var current) ||
                current.OriginId != mission.OriginId || current.DestinationId != mission.DestinationId ||
                !shipById.TryGetValue(assignment.SpacecraftId, out var ship) ||
                (ship.Capabilities & mission.RequiredCapabilities) != mission.RequiredCapabilities ||
                mission.CargoAmount > ship.CargoCapacity ||
                (assignment.PositioningLeg is not null && !ValidLeg(graph, ship, assignment.PositioningLeg,
                    assignment.PositioningLeg.LocationIds[0], mission.OriginId, 0, out _)) ||
                !ValidLeg(graph, ship, assignment.DeliveryLeg, mission.OriginId, mission.DestinationId,
                    mission.CargoAmount, out var deliveryTotals))
                return false;

            var start = assignment.PositioningLeg?.DepartureHours ?? assignment.DeliveryLeg.DepartureHours;
            if (start < Math.Max(nowHours, ship.AvailableAtHours) ||
                assignment.DeliveryLeg.ArrivalHours > mission.DeadlineHours) return false;
            var positioningFuel = assignment.PositioningLeg is null ? 0 :
                RecalculateTotals(graph, ship, assignment.PositioningLeg, 0).Fuel;
            var totalFuel = deliveryTotals.Fuel + positioningFuel;
            if (!double.IsFinite(totalFuel) || totalFuel > ship.CurrentFuel) return false;
            var routeReliability = deliveryTotals.Reliability *
                (assignment.PositioningLeg is null ? 1 :
                    RecalculateTotals(graph, ship, assignment.PositioningLeg, 0).Reliability);
            if (ship.Reliability * routeReliability < minimumReliability) return false;
            if (!assignmentsByShip.TryGetValue(ship.Id, out var shipAssignments))
                assignmentsByShip.Add(ship.Id, shipAssignments = []);
            shipAssignments.Add(assignment);

            var sourceKey = new DecisionDependencyIndex.InventoryKey(mission.OriginId, mission.CargoType);
            if (!graph.GetLocation(mission.OriginId).Resources.TryGetValue(mission.CargoType, out var source) ||
                !source.IsAvailable) return false;
            outgoing[sourceKey] = outgoing.GetValueOrDefault(sourceKey) + mission.CargoAmount;
            if (mission.OriginId == mission.DestinationId) continue;
            var destinationKey = new DecisionDependencyIndex.InventoryKey(mission.DestinationId, mission.CargoType);
            if (!graph.GetLocation(mission.DestinationId).Resources.TryGetValue(mission.CargoType, out var destination) ||
                !destination.IsAvailable) return false;
            incoming[destinationKey] = incoming.GetValueOrDefault(destinationKey) + mission.CargoAmount;
        }

        foreach (var item in plan.Unscheduled)
            if (activeIds.Contains(item.Mission.Id) && !accountedIds.Add(item.Mission.Id)) return false;
        if (!accountedIds.SetEquals(activeIds)) return false;

        foreach (var pair in outgoing)
        {
            var inventory = graph.GetLocation(pair.Key.LocationId).Resources[pair.Key.ResourceType];
            if (pair.Value > inventory.Stock) return false;
        }
        foreach (var pair in incoming)
        {
            var inventory = graph.GetLocation(pair.Key.LocationId).Resources[pair.Key.ResourceType];
            if (pair.Value > inventory.StorageCapacity - inventory.Stock) return false;
        }
        foreach (var (shipId, shipAssignments) in assignmentsByShip)
        {
            var chain = shipAssignments.OrderBy(item => item.PositioningLeg?.DepartureHours ??
                item.DeliveryLeg.DepartureHours).ToArray();
            for (var i = 1; i < chain.Length; i++)
            {
                var previousEnd = chain[i - 1].ArrivalHours;
                var currentStart = chain[i].PositioningLeg?.DepartureHours ?? chain[i].DeliveryLeg.DepartureHours;
                if (currentStart < previousEnd) return false;
            }
            var ship = shipById[shipId];
            var locationId = ship.LocationId;
            var availableAt = Math.Max(nowHours, ship.AvailableAtHours);
            var remainingFuel = ship.CurrentFuel;
            foreach (var assignment in chain)
            {
                var mission = assignment.Mission;
                if (assignment.PositioningLeg is not null)
                {
                    var positioning = assignment.PositioningLeg;
                    if (positioning.LocationIds[0] != locationId || positioning.DepartureHours < availableAt ||
                        positioning.ArrivalHours != assignment.DeliveryLeg.DepartureHours)
                        return false;
                    remainingFuel -= RecalculateTotals(graph, ship, positioning, 0).Fuel;
                    locationId = mission.OriginId;
                    availableAt = positioning.ArrivalHours;
                }
                else if (locationId != mission.OriginId)
                    return false;
                if (assignment.DeliveryLeg.DepartureHours < availableAt) return false;
                remainingFuel -= RecalculateTotals(graph, ship, assignment.DeliveryLeg, mission.CargoAmount).Fuel;
                if (remainingFuel < 0) return false;
                locationId = mission.DestinationId;
                availableAt = assignment.ArrivalHours;
            }
        }
        return true;
    }

    private static bool ValidLeg(GalaxyGraph graph, Spacecraft ship, ScheduleLeg? leg, int expectedStart,
        int expectedEnd, double cargoAmount, out Chronos.Algorithms.Routing.RouteTotals totals)
    {
        totals = default;
        if (leg is null) return cargoAmount == 0 && expectedStart == expectedEnd;
        if (leg.LocationIds.Count == 0 || leg.LocationIds[0] != expectedStart ||
            leg.LocationIds[^1] != expectedEnd || leg.RouteIds.Count + 1 != leg.LocationIds.Count)
            return false;
        try { totals = RecalculateTotals(graph, ship, leg, cargoAmount); }
        catch (KeyNotFoundException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (OverflowException) { return false; }
        return leg.DepartureHours + totals.TravelTimeHours == leg.ArrivalHours;
    }

    private static Chronos.Algorithms.Routing.RouteTotals RecalculateTotals(GalaxyGraph graph,
        Spacecraft ship, ScheduleLeg leg, double cargoAmount)
    {
        var distance = 0d;
        var hours = 0d;
        var fuel = 0d;
        var risk = 0d;
        var reliability = 1d;
        for (var i = 0; i < leg.RouteIds.Count; i++)
        {
            var route = graph.GetRoute(leg.RouteIds[i]);
            if (!route.Metrics.IsAvailable || route.OriginId != leg.LocationIds[i] ||
                route.DestinationId != leg.LocationIds[i + 1] || cargoAmount > route.Metrics.MaximumCapacity)
                throw new InvalidOperationException("The assignment no longer uses feasible routes.");
            distance += route.Metrics.Distance;
            hours += route.IsWormhole ? route.Metrics.TravelTimeHours :
                Math.Max(route.Metrics.TravelTimeHours, route.Metrics.Distance / ship.Speed);
            fuel += route.Metrics.FuelConsumption;
            risk += route.Metrics.Risk;
            reliability *= route.Metrics.Reliability;
            if (!double.IsFinite(distance) || !double.IsFinite(hours) || !double.IsFinite(fuel) ||
                !double.IsFinite(risk) || !double.IsFinite(reliability))
                throw new OverflowException("Revalidated route totals exceeded the finite double range.");
        }
        return new(distance, hours, fuel, risk, reliability, 0);
    }

    private static MissionScheduleResult CopyPlan(long graphRevision,
        List<MissionAssignment> assignments, List<UnscheduledMission> unscheduled,
        MissionSchedulingStatistics statistics) => new(assignments, unscheduled, graphRevision, statistics);

    private static List<UnscheduledMission> NonActiveMissions(IEnumerable<Mission> missions) => missions
        .Where(item => item.State is not (MissionState.Pending or MissionState.Assigned))
        .Select(item => new UnscheduledMission(item, MissionScheduleFailure.NotAwaitingExecution)).ToList();

    private static PlanComparisonMetrics Metrics(MissionScheduleResult plan, TimeSpan elapsed, long allocatedBytes) =>
        new(plan.TotalMissionUtility, plan.Assignments.Count, plan.TotalRouteScore, elapsed, Math.Max(0, allocatedBytes));

    private static bool SameMission(Mission previous, Mission current) =>
        previous.OriginId == current.OriginId && previous.DestinationId == current.DestinationId &&
        previous.CargoType == current.CargoType && previous.CargoAmount == current.CargoAmount &&
        previous.DeadlineHours == current.DeadlineHours && previous.Priority == current.Priority &&
        previous.Importance == current.Importance && previous.RequiredCapabilities == current.RequiredCapabilities;

    private static void EnsureUnique(IEnumerable<int> ids, string name)
    {
        var seen = new HashSet<int>();
        foreach (var id in ids)
            if (!seen.Add(id)) throw new ArgumentException($"Duplicate {name} ID {id}.", name);
    }
}
