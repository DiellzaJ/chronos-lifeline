using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Simulation;

public enum SimulationReplanningStrategyKind
{
    GlobalBaseline,
    FullImproved,
    PulseWithFallback
}

/// <summary>Inputs at one chronological decision point. The graph is the current post-event state.</summary>
public sealed record SimulationReplanningRequest(GalaxyGraph Graph,
    IReadOnlyList<Spacecraft> Spacecraft, IReadOnlyList<Mission> Missions,
    MissionScheduleResult? PreviousPlan, DynamicEvent? TriggeringEvent,
    double NowHours, MissionSchedulingOptions Scheduling);

/// <summary>Actual plan and truthful work performed by one replanning strategy.</summary>
public sealed record SimulationReplanningOutcome(MissionScheduleResult Plan,
    bool UsedLocalizedRepair, bool UsedFullReplan, int AffectedMissions,
    int PreservedMissions, string? FallbackReason);

public interface ISimulationReplanningStrategy
{
    SimulationReplanningStrategyKind Kind { get; }
    SimulationReplanningOutcome Replan(SimulationReplanningRequest request);
}

/// <summary>The historical first-feasible scheduler used by the default simulation API.</summary>
public sealed class GlobalBaselineReplanningStrategy : ISimulationReplanningStrategy
{
    public SimulationReplanningStrategyKind Kind => SimulationReplanningStrategyKind.GlobalBaseline;

    public SimulationReplanningOutcome Replan(SimulationReplanningRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = MissionScheduler.Schedule(request.Graph, request.Spacecraft,
            request.Missions, request.Scheduling).FirstFeasibleBaseline;
        return new(plan, false, true, ActiveMissionCount(request.Missions), 0, null);
    }

    internal static int ActiveMissionCount(IEnumerable<Mission> missions) =>
        missions.Count(item => item.State is MissionState.Pending or MissionState.Assigned);
}

/// <summary>Runs the scheduler's bounded improvement stage at every decision point.</summary>
public sealed class FullImprovedReplanningStrategy : ISimulationReplanningStrategy
{
    public SimulationReplanningStrategyKind Kind => SimulationReplanningStrategyKind.FullImproved;

    public SimulationReplanningOutcome Replan(SimulationReplanningRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = MissionScheduler.Schedule(request.Graph, request.Spacecraft,
            request.Missions, request.Scheduling).Improved;
        return new(plan, false, true, GlobalBaselineReplanningStrategy.ActiveMissionCount(request.Missions), 0, null);
    }
}

public sealed record SimulationReplanningDiagnostic(SimulationReplanningStrategyKind Strategy,
    int? EventId, string EventType, double AtHours, int AffectedMissions, int PreservedMissions,
    int ChangedMissions, bool UsedLocalizedRepair, bool UsedFullReplan, string? FallbackReason,
    bool Feasible, TimeSpan Elapsed, IReadOnlyList<SimulationAssignmentSnapshot> Assignments);

public sealed record SimulationAssignmentSnapshot(int MissionId, int SpacecraftId,
    IReadOnlyList<int> PositioningRouteIds, IReadOnlyList<int> DeliveryRouteIds,
    double DepartureHours, double ArrivalHours);

public readonly record struct SimulationReplanningSummary(int FullReplans,
    int LocalizedRepairs, int Fallbacks, int FeasiblePlans, int InfeasiblePlans,
    TimeSpan TotalElapsed);

public sealed record SimulationInFlightDelivery(int MissionId, int SpacecraftId, int DestinationId,
    ResourceType CargoType, double CargoAmount, double ArrivalHours);

/// <summary>Post-event inputs for an independent, bounded shortage-planning policy.</summary>
public sealed record SimulationShortageReassessmentRequest(GalaxyGraph Graph,
    IReadOnlyList<Spacecraft> Spacecraft, IReadOnlyList<Mission> Missions,
    MissionScheduleResult? CurrentPlan, IReadOnlyList<SimulationInFlightDelivery> InFlightDeliveries,
    DynamicEvent TriggeringEvent, double NowHours, double EndTimeHours,
    IReadOnlySet<int> ReservedMissionIds, IReadOnlySet<int> ReassessmentGeneratedMissionIds,
    int ReassessmentNumber, int RemainingGeneratedMissionLimit,
    MissionSchedulingOptions Scheduling);

public sealed record SimulationShortageReassessmentOutcome(IReadOnlyList<Mission> NewMissions,
    IReadOnlyList<string> Notes)
{
    public static SimulationShortageReassessmentOutcome None(params string[] notes) => new([], notes);
}

public interface ISimulationShortageReassessmentPolicy
{
    SimulationShortageReassessmentOutcome Reassess(SimulationShortageReassessmentRequest request);
}

public sealed class SimulationShortageReassessmentLimits
{
    public int MaximumReassessments { get; }
    public int MaximumGeneratedMissions { get; }

    public SimulationShortageReassessmentLimits(int maximumReassessments, int maximumGeneratedMissions)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumReassessments);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumGeneratedMissions);
        MaximumReassessments = maximumReassessments;
        MaximumGeneratedMissions = maximumGeneratedMissions;
    }
}

public sealed record SimulationShortageReassessmentDiagnostic(int EventId, double AtHours,
    int ReassessmentNumber, IReadOnlyList<int> NewMissionIds, IReadOnlyList<string> Notes);
