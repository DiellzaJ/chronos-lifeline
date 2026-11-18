using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;

namespace Chronos.Algorithms.Scheduling;

public enum MissionScheduleFailure
{
    NotAwaitingExecution,
    MissingSourceInventory,
    MissingDestinationInventory,
    SourceUnavailable,
    DestinationUnavailable,
    InsufficientSourceStock,
    InsufficientDestinationStorage,
    NoCapableShip,
    NoFeasibleRoute,
    SearchInconclusive
}

public sealed class ScheduleLeg
{
    public IReadOnlyList<int> LocationIds { get; }
    public IReadOnlyList<int> RouteIds { get; }
    public double DepartureHours { get; }
    public double ArrivalHours { get; }
    public RouteTotals Totals { get; }

    internal ScheduleLeg(FeasibleRoute route, double departureHours)
    {
        LocationIds = route.LocationIds;
        RouteIds = route.RouteIds;
        DepartureHours = departureHours;
        ArrivalHours = route.ArrivalHours;
        Totals = route.Totals;
    }
}

public sealed class MissionAssignment
{
    public Mission Mission { get; }
    public int SpacecraftId { get; }
    public ScheduleLeg? PositioningLeg { get; }
    public ScheduleLeg DeliveryLeg { get; }
    public double DepartureHours => DeliveryLeg.DepartureHours;
    public double ArrivalHours => DeliveryLeg.ArrivalHours;
    public double TotalRouteScore { get; }
    public double Reliability { get; }
    public double ReservedCargo { get; }
    public bool RouteSearchIncomplete { get; }

    internal MissionAssignment(Mission mission, int spacecraftId, ScheduleLeg? positioningLeg,
        ScheduleLeg deliveryLeg, double totalRouteScore, double reliability, bool routeSearchIncomplete)
    {
        Mission = mission;
        SpacecraftId = spacecraftId;
        PositioningLeg = positioningLeg;
        DeliveryLeg = deliveryLeg;
        TotalRouteScore = totalRouteScore;
        Reliability = reliability;
        ReservedCargo = mission.CargoAmount;
        RouteSearchIncomplete = routeSearchIncomplete;
    }
}

public readonly record struct UnscheduledMission(Mission Mission, MissionScheduleFailure Reason);

public readonly record struct MissionSchedulingStatistics(long ShipCandidates, long RouteSearches,
    long GeneratedRouteLabels, int ImprovementAttempts, int AcceptedImprovements, TimeSpan Elapsed);

public sealed class MissionScheduleResult
{
    public IReadOnlyList<MissionAssignment> Assignments { get; }
    public IReadOnlyList<UnscheduledMission> Unscheduled { get; }
    public long GraphRevision { get; }
    public double TotalMissionUtility { get; }
    public double TotalRouteScore { get; }
    public MissionSchedulingStatistics Statistics { get; }

    internal MissionScheduleResult(List<MissionAssignment> assignments, List<UnscheduledMission> unscheduled,
        long graphRevision, MissionSchedulingStatistics statistics)
    {
        Assignments = assignments.AsReadOnly();
        Unscheduled = unscheduled.AsReadOnly();
        GraphRevision = graphRevision;
        var utility = 0d;
        var score = 0d;
        foreach (var assignment in assignments.OrderBy(item => item.Mission.Id))
        {
            utility += Utility(assignment.Mission);
            score += assignment.TotalRouteScore;
            if (!double.IsFinite(utility) || !double.IsFinite(score))
                throw new OverflowException("Mission schedule totals exceeded the finite double range.");
        }
        TotalMissionUtility = utility;
        TotalRouteScore = score;
        Statistics = statistics;
    }

    internal static double Utility(Mission mission)
    {
        var value = ((double)mission.Priority + 1) * mission.Importance;
        return double.IsFinite(value) ? value : throw new OverflowException("Mission utility exceeded the finite double range.");
    }
}

public sealed class MissionSchedulingReport
{
    public MissionScheduleResult FirstFeasibleBaseline { get; }
    public MissionScheduleResult Improved { get; }

    internal MissionSchedulingReport(MissionScheduleResult firstFeasibleBaseline, MissionScheduleResult improved)
    {
        FirstFeasibleBaseline = firstFeasibleBaseline;
        Improved = improved;
    }
}
