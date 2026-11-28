using System.Diagnostics;
using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Scheduling;

/// <summary>Deterministic greedy fleet assignment with conservative stock/storage reservations and bounded order repair.</summary>
public static class MissionScheduler
{
    private sealed class ShipState(Spacecraft source)
    {
        public Spacecraft Source { get; } = source;
        public int LocationId { get; set; } = source.LocationId;
        public double AvailableAt { get; set; } = source.AvailableAtHours;
        public double Fuel { get; set; } = source.CurrentFuel;

        public Spacecraft Snapshot(double reliability) => new(Source.Id, Source.Name, LocationId,
            Source.CargoCapacity, Source.FuelCapacity, Fuel, Source.Speed, AvailableAt, reliability,
            Source.OperatingCostPerHour, Source.Capabilities);
    }

    private sealed class BuildResult
    {
        public required List<Mission> Order { get; init; }
        public required List<MissionAssignment> Assignments { get; init; }
        public required List<UnscheduledMission> Unscheduled { get; init; }
        public long ShipCandidates;
        public long RouteSearches;
        public long GeneratedLabels;
    }

    private sealed record Candidate(ShipState Ship, ScheduleLeg? Positioning, ScheduleLeg Delivery,
        double Score, double Reliability, bool SearchIncomplete);

    public static MissionSchedulingReport Schedule(GalaxyGraph graph, IEnumerable<Spacecraft> spacecraft,
        IEnumerable<Mission> missions, MissionSchedulingOptions? options = null)
        => ScheduleCore(graph, spacecraft, missions, options, null);

    internal static MissionSchedulingReport ScheduleByPriority(GalaxyGraph graph, IEnumerable<Spacecraft> spacecraft,
        IEnumerable<Mission> missions, MissionSchedulingOptions options, IReadOnlyDictionary<int, double> extraPriority)
    {
        ArgumentNullException.ThrowIfNull(extraPriority);
        return ScheduleCore(graph, spacecraft, missions, options, extraPriority);
    }

    public static MissionScheduleResult ScheduleFirstFeasible(GalaxyGraph graph, IEnumerable<Spacecraft> spacecraft,
        IEnumerable<Mission> missions, MissionSchedulingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(spacecraft);
        ArgumentNullException.ThrowIfNull(missions);
        options ??= new MissionSchedulingOptions();
        var ships = spacecraft.ToArray();
        var inputMissions = missions.ToArray();
        ValidateInputs(graph, ships, inputMissions);
        var revision = graph.Revision;
        var notAwaiting = inputMissions.Where(mission => mission.State is not (MissionState.Pending or MissionState.Assigned))
            .Select(mission => new UnscheduledMission(mission, MissionScheduleFailure.NotAwaitingExecution)).ToArray();
        var order = DefaultOrder(inputMissions);
        var started = Stopwatch.GetTimestamp();
        return ToResult(Build(order, notAwaiting, ships, graph, options, firstFeasible: true),
            revision, started, 0, 0);
    }

    private static MissionSchedulingReport ScheduleCore(GalaxyGraph graph, IEnumerable<Spacecraft> spacecraft,
        IEnumerable<Mission> missions, MissionSchedulingOptions? options,
        IReadOnlyDictionary<int, double>? extraPriority)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(spacecraft);
        ArgumentNullException.ThrowIfNull(missions);
        options ??= new MissionSchedulingOptions();
        var ships = spacecraft.ToArray();
        var inputMissions = missions.ToArray();
        ValidateInputs(graph, ships, inputMissions);
        var revision = graph.Revision;
        var notAwaiting = inputMissions.Where(mission => mission.State is not (MissionState.Pending or MissionState.Assigned))
            .Select(mission => new UnscheduledMission(mission, MissionScheduleFailure.NotAwaitingExecution)).ToArray();
        var order = extraPriority is null ? DefaultOrder(inputMissions) : inputMissions
            .Where(mission => mission.State is MissionState.Pending or MissionState.Assigned)
            .OrderByDescending(mission => extraPriority.GetValueOrDefault(mission.Id))
            .ThenByDescending(mission => mission.Priority).ThenBy(mission => mission.DeadlineHours)
            .ThenByDescending(mission => mission.Importance).ThenBy(mission => mission.Id).ToList();

        var baselineStarted = Stopwatch.GetTimestamp();
        var baselineBuilt = Build(order, notAwaiting, ships, graph, options, firstFeasible: true);
        var baseline = ToResult(baselineBuilt, revision, baselineStarted, 0, 0);

        var improvedStarted = Stopwatch.GetTimestamp();
        var bestBuilt = Build(order, notAwaiting, ships, graph, options, firstFeasible: false);
        long allShipCandidates = bestBuilt.ShipCandidates;
        long allRouteSearches = bestBuilt.RouteSearches;
        long allGeneratedLabels = bestBuilt.GeneratedLabels;
        var attempts = 0;
        var accepted = 0;
        var changed = true;
        while (changed && attempts < options.MaxImprovementAttempts && bestBuilt.Order.Count > 1)
        {
            changed = false;
            for (var from = 0; from < bestBuilt.Order.Count && !changed && attempts < options.MaxImprovementAttempts; from++)
            {
                for (var to = 0; to < bestBuilt.Order.Count && attempts < options.MaxImprovementAttempts; to++)
                {
                    if (from == to) continue;
                    var neighbor = new List<Mission>(bestBuilt.Order);
                    var moved = neighbor[from];
                    neighbor.RemoveAt(from);
                    neighbor.Insert(to, moved);
                    attempts++;
                    var candidate = Build(neighbor, notAwaiting, ships, graph, options, firstFeasible: false);
                    allShipCandidates = checked(allShipCandidates + candidate.ShipCandidates);
                    allRouteSearches = checked(allRouteSearches + candidate.RouteSearches);
                    allGeneratedLabels = checked(allGeneratedLabels + candidate.GeneratedLabels);
                    if (!IsBetter(candidate, bestBuilt)) continue;
                    bestBuilt = candidate;
                    changed = true;
                    accepted++;
                    break;
                }
            }
        }
        var improved = ToResult(bestBuilt, revision, improvedStarted, attempts, accepted,
            allShipCandidates, allRouteSearches, allGeneratedLabels);
        return new MissionSchedulingReport(baseline, improved);
    }

    private static void ValidateInputs(GalaxyGraph graph, Spacecraft[] ships, Mission[] missions)
    {
        EnsureUniqueIds(ships.Select(ship => ship.Id), "spacecraft");
        EnsureUniqueIds(missions.Select(mission => mission.Id), "mission");
        foreach (var ship in ships) _ = graph.GetLocation(ship.LocationId);
        foreach (var mission in missions)
        {
            _ = graph.GetLocation(mission.OriginId);
            _ = graph.GetLocation(mission.DestinationId);
            _ = MissionScheduleResult.Utility(mission);
        }
    }

    private static List<Mission> DefaultOrder(IEnumerable<Mission> missions) => missions
        .Where(mission => mission.State is MissionState.Pending or MissionState.Assigned)
        .OrderByDescending(mission => mission.Priority).ThenBy(mission => mission.DeadlineHours)
        .ThenByDescending(mission => mission.Importance).ThenBy(mission => mission.Id).ToList();

    private static BuildResult Build(List<Mission> order, UnscheduledMission[] notAwaiting, Spacecraft[] ships, GalaxyGraph graph,
        MissionSchedulingOptions options, bool firstFeasible)
    {
        var states = ships.OrderBy(ship => ship.Id).Select(ship => new ShipState(ship)).ToArray();
        var assignments = new List<MissionAssignment>();
        var unscheduled = new List<UnscheduledMission>(notAwaiting);
        var outgoingReservations = new Dictionary<(int Location, ResourceType Resource), double>();
        var incomingReservations = new Dictionary<(int Location, ResourceType Resource), double>();
        long shipCandidates = 0, routeSearches = 0, labels = 0;

        foreach (var mission in order)
        {
            var reservationFailure = CheckInventoryReservation(graph, mission, outgoingReservations, incomingReservations);
            if (reservationFailure is not null)
            {
                unscheduled.Add(new(mission, reservationFailure.Value));
                continue;
            }
            var capable = false;
            var inconclusive = false;
            Candidate? selected = null;
            foreach (var ship in states)
            {
                if ((ship.Source.Capabilities & mission.RequiredCapabilities) != mission.RequiredCapabilities) continue;
                capable = true;
                shipCandidates++;
                foreach (var candidate in FindCandidates(graph, ship, mission, options,
                             () => routeSearches++, count => labels += count, ref inconclusive))
                {
                    if (selected is null || Compare(candidate, selected) < 0) selected = candidate;
                    if (firstFeasible) break;
                }
                if (firstFeasible && selected is not null) break;
            }
            if (selected is null)
            {
                var reason = !capable ? MissionScheduleFailure.NoCapableShip
                    : inconclusive ? MissionScheduleFailure.SearchInconclusive : MissionScheduleFailure.NoFeasibleRoute;
                unscheduled.Add(new(mission, reason));
                continue;
            }

            var chosen = selected;
            var assignment = new MissionAssignment(mission, chosen.Ship.Source.Id, chosen.Positioning,
                chosen.Delivery, chosen.Score, chosen.Reliability, chosen.SearchIncomplete);
            assignments.Add(assignment);
            chosen.Ship.LocationId = mission.DestinationId;
            chosen.Ship.AvailableAt = chosen.Delivery.ArrivalHours;
            chosen.Ship.Fuel = Finite(chosen.Ship.Fuel -
                (chosen.Delivery.Totals.Fuel + (chosen.Positioning?.Totals.Fuel ?? 0)));

            if (mission.OriginId != mission.DestinationId)
            {
                var sourceKey = (mission.OriginId, mission.CargoType);
                var destinationKey = (mission.DestinationId, mission.CargoType);
                outgoingReservations[sourceKey] = Finite(outgoingReservations.GetValueOrDefault(sourceKey) + mission.CargoAmount);
                incomingReservations[destinationKey] = Finite(incomingReservations.GetValueOrDefault(destinationKey) + mission.CargoAmount);
            }
        }
        return new BuildResult { Order = new(order), Assignments = assignments, Unscheduled = unscheduled,
            ShipCandidates = shipCandidates, RouteSearches = routeSearches, GeneratedLabels = labels };
    }

    private static IEnumerable<Candidate> FindCandidates(GalaxyGraph graph, ShipState state, Mission mission,
        MissionSchedulingOptions options, Action countSearch, Action<long> countLabels, ref bool inconclusive)
    {
        IReadOnlyList<FeasibleRoute?> positioning;
        var positioningSearchIncomplete = false;
        var anyRouteSearchIncomplete = false;
        if (state.LocationId == mission.OriginId) positioning = [null];
        else
        {
            var repositionMission = new Mission(mission.Id, state.LocationId, mission.OriginId,
                mission.CargoType, mission.CargoAmount, mission.DeadlineHours, mission.Priority,
                mission.Importance, ShipCapabilities.None);
            var repositionShip = state.Snapshot(reliability: 1);
            countSearch();
            var reposition = ConstrainedRouter.FindRoutes(graph,
                new(repositionShip, repositionMission, state.AvailableAt, cargoAmount: 0), options.Objective,
                options.RouteSearch);
            countLabels(reposition.Statistics.GeneratedLabels);
            positioningSearchIncomplete = reposition.SearchTruncated || reposition.OutputTruncated;
            anyRouteSearchIncomplete = positioningSearchIncomplete;
            if (reposition.Routes.Count == 0)
            {
                inconclusive |= reposition.Conclusion == RouteSearchConclusion.Inconclusive || positioningSearchIncomplete;
                return [];
            }
            positioning = reposition.Routes.Cast<FeasibleRoute?>().ToArray();
        }

        var candidates = new List<Candidate>();
        foreach (var position in positioning)
        {
            var readyAt = position?.ArrivalHours ?? state.AvailableAt;
            var positioningReliability = position?.Totals.Reliability ?? 1;
            var requiredDeliveryReliability = options.MinimumReliability == 0 ? 0
                : options.MinimumReliability / positioningReliability;
            if (requiredDeliveryReliability > 1) continue;
            var fuelAfterPositioning = Finite(state.Fuel - (position?.Totals.Fuel ?? 0));
            if (fuelAfterPositioning < 0) continue;
            var positionedShip = new ShipState(state.Source)
            {
                LocationId = mission.OriginId,
                AvailableAt = readyAt,
                Fuel = fuelAfterPositioning
            };
            countSearch();
            var delivery = ConstrainedRouter.FindRoutes(graph,
                new(positionedShip.Snapshot(state.Source.Reliability), mission, readyAt,
                    requiredDeliveryReliability), options.Objective, options.RouteSearch);
            countLabels(delivery.Statistics.GeneratedLabels);
            var deliverySearchIncomplete = delivery.SearchTruncated || delivery.OutputTruncated;
            anyRouteSearchIncomplete |= deliverySearchIncomplete;
            if (delivery.Routes.Count == 0)
            {
                inconclusive |= delivery.Conclusion == RouteSearchConclusion.Inconclusive || deliverySearchIncomplete;
                continue;
            }
            var positionLeg = position is null ? null : new ScheduleLeg(position, state.AvailableAt);
            foreach (var route in delivery.Routes)
            {
                var deliveryLeg = new ScheduleLeg(route, readyAt);
                var totalScore = Finite((position?.Totals.Score ?? 0) + route.Totals.Score);
                var reliability = (position?.Totals.Reliability ?? 1) * route.Totals.Reliability;
                if (reliability < options.MinimumReliability) continue;
                candidates.Add(new(state, positionLeg, deliveryLeg, totalScore, reliability,
                    positioningSearchIncomplete || deliverySearchIncomplete));
            }
        }
        if (candidates.Count == 0) inconclusive |= anyRouteSearchIncomplete;
        return candidates;
    }

    private static MissionScheduleFailure? CheckInventoryReservation(GalaxyGraph graph, Mission mission,
        Dictionary<(int Location, ResourceType Resource), double> outgoing,
        Dictionary<(int Location, ResourceType Resource), double> incoming)
    {
        var source = graph.GetLocation(mission.OriginId);
        if (!source.Resources.TryGetValue(mission.CargoType, out var sourceInventory)) return MissionScheduleFailure.MissingSourceInventory;
        if (!sourceInventory.IsAvailable) return MissionScheduleFailure.SourceUnavailable;
        var sourceKey = (mission.OriginId, mission.CargoType);
        if (mission.CargoAmount > sourceInventory.Stock - outgoing.GetValueOrDefault(sourceKey))
            return MissionScheduleFailure.InsufficientSourceStock;
        if (mission.OriginId == mission.DestinationId) return null;
        var destination = graph.GetLocation(mission.DestinationId);
        if (!destination.Resources.TryGetValue(mission.CargoType, out var destinationInventory))
            return MissionScheduleFailure.MissingDestinationInventory;
        if (!destinationInventory.IsAvailable) return MissionScheduleFailure.DestinationUnavailable;
        var destinationKey = (mission.DestinationId, mission.CargoType);
        var availableStorage = destinationInventory.StorageCapacity - destinationInventory.Stock - incoming.GetValueOrDefault(destinationKey);
        return mission.CargoAmount > availableStorage ? MissionScheduleFailure.InsufficientDestinationStorage : null;
    }

    private static bool IsBetter(BuildResult candidate, BuildResult current)
    {
        var candidateUtility = Utility(candidate.Assignments);
        var currentUtility = Utility(current.Assignments);
        var utility = candidateUtility.CompareTo(currentUtility);
        if (utility != 0) return utility > 0;
        var count = candidate.Assignments.Count.CompareTo(current.Assignments.Count);
        if (count != 0) return count > 0;
        var score = TotalScore(candidate.Assignments).CompareTo(TotalScore(current.Assignments));
        if (score != 0) return score < 0;
        return StringComparer.Ordinal.Compare(AssignmentKey(candidate.Assignments), AssignmentKey(current.Assignments)) < 0;
    }

    private static int Compare(Candidate left, Candidate right)
    {
        var score = left.Score.CompareTo(right.Score);
        if (score != 0) return score;
        var arrival = left.Delivery.ArrivalHours.CompareTo(right.Delivery.ArrivalHours);
        if (arrival != 0) return arrival;
        return left.Ship.Source.Id.CompareTo(right.Ship.Source.Id);
    }

    private static double Utility(IEnumerable<MissionAssignment> assignments)
    {
        var total = 0d;
        foreach (var assignment in assignments.OrderBy(item => item.Mission.Id))
            total = Finite(total + MissionScheduleResult.Utility(assignment.Mission));
        return total;
    }

    private static double TotalScore(IEnumerable<MissionAssignment> assignments)
    {
        var total = 0d;
        foreach (var assignment in assignments.OrderBy(item => item.Mission.Id))
            total = Finite(total + assignment.TotalRouteScore);
        return total;
    }

    private static string AssignmentKey(IEnumerable<MissionAssignment> assignments) =>
        string.Join(',', assignments.OrderBy(item => item.Mission.Id).Select(item => $"{item.Mission.Id}:{item.SpacecraftId}"));

    private static MissionScheduleResult ToResult(BuildResult result, long revision, long started,
        int attempts, int accepted, long? candidates = null, long? searches = null, long? labels = null) =>
        new(result.Assignments, result.Unscheduled, revision,
        new(candidates ?? result.ShipCandidates, searches ?? result.RouteSearches,
            labels ?? result.GeneratedLabels, attempts, accepted,
            Stopwatch.GetElapsedTime(started)));

    private static double Finite(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("Mission scheduling arithmetic exceeded the finite double range.");

    private static void EnsureUniqueIds(IEnumerable<int> ids, string name)
    {
        var seen = new HashSet<int>();
        foreach (var id in ids)
            if (!seen.Add(id)) throw new ArgumentException($"Duplicate {name} ID {id}.", name);
    }
}
