using Chronos.Algorithms.Scheduling;

namespace Chronos.Pulse;

public enum PulseFallbackReason
{
    None,
    NoPreviousPlan,
    NewOrUnscheduledMission,
    DependencyBudgetExceeded,
    AffectedSetTooLarge,
    MergedPlanInvalid
}

public readonly record struct PulseRepairDiagnostics(bool UsedLocalizedRepair, PulseFallbackReason FallbackReason,
    int SeededMissions, int AffectedMissions, int PreservedMissions, int DependencyExpansions,
    double TotalRegretPoints, long ManagedAllocatedBytes, TimeSpan Elapsed);

public sealed class PulseRepairResult
{
    public MissionScheduleResult Plan { get; }
    public PulseRepairDiagnostics Diagnostics { get; }

    internal PulseRepairResult(MissionScheduleResult plan, PulseRepairDiagnostics diagnostics)
    {
        Plan = plan;
        Diagnostics = diagnostics;
    }
}

public readonly record struct PlanComparisonMetrics(double MissionUtility, int AssignedMissions,
    double RouteScore, TimeSpan Elapsed, long ManagedAllocatedBytes);

public sealed class PulseComparisonResult
{
    public MissionScheduleResult BlindGreedyPlan { get; }
    public MissionScheduleResult FullReoptimizationPlan { get; }
    public PulseRepairResult PulsePlan { get; }
    public PlanComparisonMetrics BlindGreedyMetrics { get; }
    public PlanComparisonMetrics FullReoptimizationMetrics { get; }
    public PlanComparisonMetrics PulseMetrics { get; }

    internal PulseComparisonResult(MissionScheduleResult greedy, MissionScheduleResult full,
        PulseRepairResult pulse, PlanComparisonMetrics greedyMetrics,
        PlanComparisonMetrics fullMetrics, PlanComparisonMetrics pulseMetrics)
    {
        BlindGreedyPlan = greedy;
        FullReoptimizationPlan = full;
        PulsePlan = pulse;
        BlindGreedyMetrics = greedyMetrics;
        FullReoptimizationMetrics = fullMetrics;
        PulseMetrics = pulseMetrics;
    }
}
