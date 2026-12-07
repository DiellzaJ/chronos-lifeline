using Chronos.Algorithms.Simulation;
using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;

namespace Chronos.Pulse;

/// <summary>Adapts the PULSE repair API to the chronological simulation strategy contract.</summary>
public sealed class PulseSimulationReplanningStrategy : ISimulationReplanningStrategy
{
    private readonly PulseRepairOptions options;

    public PulseSimulationReplanningStrategy(PulseRepairOptions? options = null) =>
        this.options = options ?? new PulseRepairOptions();

    public SimulationReplanningStrategyKind Kind => SimulationReplanningStrategyKind.PulseWithFallback;

    public SimulationReplanningOutcome Replan(SimulationReplanningRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = PulseReplanner.Replan(request.Graph, request.Spacecraft, request.Missions,
            request.PreviousPlan, request.TriggeringEvent, request.NowHours, options);
        var diagnostics = result.Diagnostics;
        // The standalone preview can report a feasible partial repair with explicit
        // unscheduled work. In the live simulation, retry globally if a mission that had
        // an assignment is now unscheduled; otherwise a PULSE result could silently drop it.
        if (request.PreviousPlan is not null && result.Plan.Unscheduled.Any(item =>
                request.PreviousPlan.Assignments.Any(previous => previous.Mission.Id == item.Mission.Id) &&
                item.Mission.State is MissionState.Pending or MissionState.Assigned))
        {
            var fallback = MissionScheduler.Schedule(request.Graph, request.Spacecraft,
                request.Missions, request.Scheduling).Improved;
            return new(fallback, false, true, diagnostics.AffectedMissions,
                diagnostics.PreservedMissions, "LocalizedRepairLeftAssignedMissionUnscheduled");
        }
        var usedLocalizedRepair = diagnostics.UsedLocalizedRepair && diagnostics.AffectedMissions > 0;
        var usedFullReplan = diagnostics.FallbackReason != PulseFallbackReason.None;
        return new(result.Plan, usedLocalizedRepair,
            usedFullReplan, diagnostics.AffectedMissions,
            diagnostics.PreservedMissions,
            diagnostics.FallbackReason == PulseFallbackReason.None
                ? null : diagnostics.FallbackReason.ToString());
    }
}
