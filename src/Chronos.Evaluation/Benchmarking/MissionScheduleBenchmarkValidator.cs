using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Evaluation.Benchmarking;

/// <summary>Independent checks for schedule benchmark outputs; does not alter planner decisions.</summary>
internal static class MissionScheduleBenchmarkValidator
{
    private const double RelativeTolerance = 1e-9;

    public static bool IsValid(GalaxyGraph graph, IReadOnlyList<Spacecraft> spacecraft,
        IReadOnlyList<Mission> requested, MissionScheduleResult plan,
        MissionSchedulingOptions options)
        => TryValidate(graph, spacecraft, requested, plan, options, out _);

    public static bool TryValidate(GalaxyGraph graph, IReadOnlyList<Spacecraft> spacecraft,
        IReadOnlyList<Mission> requested, MissionScheduleResult plan,
        MissionSchedulingOptions options, out string? failure)
    {
        failure = null;
        var assignedIds = plan.Assignments.Select(item => item.Mission.Id).ToArray();
        var unscheduledIds = plan.Unscheduled.Select(item => item.Mission.Id).ToArray();
        if (plan.GraphRevision != graph.Revision ||
            assignedIds.Distinct().Count() != assignedIds.Length ||
            unscheduledIds.Distinct().Count() != unscheduledIds.Length ||
            assignedIds.Intersect(unscheduledIds).Any() ||
            !assignedIds.Concat(unscheduledIds).Order().SequenceEqual(requested.Select(item => item.Id).Order()))
            return Invalid(out failure, "graph revision or unique mission accounting");

        var missionById = requested.ToDictionary(item => item.Id);
        var shipById = spacecraft.ToDictionary(item => item.Id);
        var outgoing = new Dictionary<(int LocationId, ResourceType Type), double>();
        var incoming = new Dictionary<(int LocationId, ResourceType Type), double>();
        var byShip = new Dictionary<int, List<MissionAssignment>>();
        foreach (var assignment in plan.Assignments)
        {
            var mission = assignment.Mission;
            if (!missionById.TryGetValue(mission.Id, out var requestedMission) || !SameMission(mission, requestedMission))
                return Invalid(out failure, $"mission {mission.Id} differs from requested mission");
            if (!shipById.TryGetValue(assignment.SpacecraftId, out var ship))
                return Invalid(out failure, $"mission {mission.Id} references missing spacecraft {assignment.SpacecraftId}");
            if (mission.State is not (MissionState.Pending or MissionState.Assigned))
                return Invalid(out failure, $"mission {mission.Id} is not active");
            if (mission.CargoAmount > ship.CargoCapacity)
                return Invalid(out failure, $"mission {mission.Id} exceeds cargo capacity");
            if ((ship.Capabilities & mission.RequiredCapabilities) != mission.RequiredCapabilities)
                return Invalid(out failure, $"mission {mission.Id} requires unavailable ship capability");
            if (assignment.ArrivalHours > mission.DeadlineHours)
                return Invalid(out failure, $"mission {mission.Id} misses deadline");
            if (!ValidLeg(graph, assignment.DeliveryLeg, mission.OriginId, mission.DestinationId,
                    mission.CargoAmount, ship.Speed, ship.Reliability, out var legFailure))
                return Invalid(out failure, $"mission {mission.Id} delivery {legFailure}");

            if (assignment.PositioningLeg is { } positioning &&
                !ValidLeg(graph, positioning, positioning.LocationIds[0], mission.OriginId, 0, ship.Speed, 1, out var positioningFailure))
                return Invalid(out failure, $"mission {mission.Id} positioning {positioningFailure}");
            var positionReliability = assignment.PositioningLeg?.Totals.Reliability ?? 1;
            // Delivery routing totals already include ship reliability; positioning was
            // searched with reliability 1 and contributes its route reliability separately.
            var expectedReliability = positionReliability * assignment.DeliveryLeg.Totals.Reliability;
            if (!Near(assignment.Reliability, expectedReliability) ||
                assignment.Reliability < options.MinimumReliability)
                return Invalid(out failure, $"mission {mission.Id} reliability");

            if (mission.OriginId == mission.DestinationId)
            {
                var location = graph.GetLocation(mission.OriginId);
                if (!location.Resources.TryGetValue(mission.CargoType, out var inventory) ||
                    !inventory.IsAvailable || mission.CargoAmount > inventory.Stock)
                    return Invalid(out failure, $"mission {mission.Id} source inventory");
            }
            else
            {
                var sourceKey = (mission.OriginId, mission.CargoType);
                var destinationKey = (mission.DestinationId, mission.CargoType);
                outgoing[sourceKey] = outgoing.GetValueOrDefault(sourceKey) + mission.CargoAmount;
                incoming[destinationKey] = incoming.GetValueOrDefault(destinationKey) + mission.CargoAmount;
            }
            if (!byShip.TryGetValue(ship.Id, out var shipAssignments))
                byShip.Add(ship.Id, shipAssignments = []);
            shipAssignments.Add(assignment);
        }

        foreach (var (key, amount) in outgoing)
        {
            if (!graph.GetLocation(key.LocationId).Resources.TryGetValue(key.Type, out var inventory) ||
                !inventory.IsAvailable || amount > inventory.Stock)
                return Invalid(out failure, $"source inventory at location {key.LocationId}");
        }
        foreach (var (key, amount) in incoming)
        {
            if (!graph.GetLocation(key.LocationId).Resources.TryGetValue(key.Type, out var inventory) ||
                !inventory.IsAvailable || amount > inventory.StorageCapacity - inventory.Stock)
                return Invalid(out failure, $"destination storage at location {key.LocationId}");
        }

        foreach (var (shipId, assignments) in byShip)
        {
            var ship = shipById[shipId];
            var location = ship.LocationId;
            var availableAt = ship.AvailableAtHours;
            var fuel = ship.CurrentFuel;
            foreach (var assignment in assignments.OrderBy(item =>
                         item.PositioningLeg?.DepartureHours ?? item.DeliveryLeg.DepartureHours)
                     .ThenBy(item => item.Mission.Id))
            {
                if (assignment.PositioningLeg is { } positioning)
                {
                    if (positioning.LocationIds[0] != location ||
                        positioning.DepartureHours < availableAt ||
                        positioning.ArrivalHours > assignment.DeliveryLeg.DepartureHours)
                        return Invalid(out failure, $"spacecraft {shipId} positioning continuity or time");
                    location = assignment.Mission.OriginId;
                    availableAt = positioning.ArrivalHours;
                }
                if (assignment.DeliveryLeg.LocationIds[0] != location ||
                    assignment.DeliveryLeg.DepartureHours < availableAt)
                    return Invalid(out failure, $"spacecraft {shipId} delivery continuity or time");
                var legFuel = assignment.DeliveryLeg.Totals.Fuel +
                    (assignment.PositioningLeg?.Totals.Fuel ?? 0);
                if (legFuel > fuel) return Invalid(out failure, $"spacecraft {shipId} fuel");
                fuel -= legFuel;
                location = assignment.Mission.DestinationId;
                availableAt = assignment.ArrivalHours;
            }
        }
        return true;

    }

    private static bool ValidLeg(GalaxyGraph graph, ScheduleLeg leg, int from, int to,
        double load, double shipSpeed, double initialReliability, out string? failure)
    {
        failure = null;
        if (leg.LocationIds.Count != leg.RouteIds.Count + 1 ||
            leg.LocationIds[0] != from || leg.LocationIds[^1] != to)
            return Invalid(out failure, "path endpoints or shape");
        var distance = 0d;
        var travelTime = 0d;
        var fuel = 0d;
        var risk = 0d;
        var reliability = initialReliability;
        for (var index = 0; index < leg.RouteIds.Count; index++)
        {
            var route = graph.GetRoute(leg.RouteIds[index]);
            if (route.OriginId != leg.LocationIds[index] ||
                route.DestinationId != leg.LocationIds[index + 1] ||
                !route.Metrics.IsAvailable || route.Metrics.Reliability <= 0 ||
                route.Metrics.MaximumCapacity < load)
                return Invalid(out failure, $"route {route.Id} direction, availability, reliability, or capacity");
            distance += route.Metrics.Distance;
            travelTime += route.IsWormhole ? route.Metrics.TravelTimeHours :
                Math.Max(route.Metrics.TravelTimeHours, route.Metrics.Distance / shipSpeed);
            fuel += route.Metrics.FuelConsumption;
            risk += route.Metrics.Risk;
            reliability *= route.Metrics.Reliability;
        }
        if (Near(leg.Totals.Distance, distance) && Near(leg.Totals.TravelTimeHours, travelTime) &&
            Near(leg.Totals.Fuel, fuel) && Near(leg.Totals.RiskExposure, risk) &&
            Near(leg.Totals.Reliability, reliability) &&
            Near(leg.ArrivalHours - leg.DepartureHours, travelTime)) return true;
        return Invalid(out failure, $"route totals differ from route metrics (distance {leg.Totals.Distance}/{distance}, " +
            $"time {leg.Totals.TravelTimeHours}/{travelTime}, fuel {leg.Totals.Fuel}/{fuel}, " +
            $"risk {leg.Totals.RiskExposure}/{risk}, reliability {leg.Totals.Reliability}/{reliability}, " +
            $"duration {leg.ArrivalHours - leg.DepartureHours}/{travelTime})");
    }

    private static bool SameMission(Mission left, Mission right) =>
        left.OriginId == right.OriginId && left.DestinationId == right.DestinationId &&
        left.CargoType == right.CargoType && Near(left.CargoAmount, right.CargoAmount) &&
        Near(left.DeadlineHours, right.DeadlineHours) && left.Priority == right.Priority &&
        Near(left.Importance, right.Importance) && left.RequiredCapabilities == right.RequiredCapabilities &&
        left.State == right.State;

    private static bool Invalid(out string? failure, string message)
    { failure = message; return false; }

    private static bool Near(double left, double right) =>
        Math.Abs(left - right) <= RelativeTolerance * Math.Max(1, Math.Max(Math.Abs(left), Math.Abs(right)));
}
