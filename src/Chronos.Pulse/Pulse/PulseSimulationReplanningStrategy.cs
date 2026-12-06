using Chronos.Algorithms.Simulation;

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
        var usedLocalizedRepair = diagnostics.UsedLocalizedRepair && diagnostics.AffectedMissions > 0;
        var usedFullReplan = diagnostics.FallbackReason != PulseFallbackReason.None;
        return new(result.Plan, usedLocalizedRepair,
            usedFullReplan, diagnostics.AffectedMissions,
            diagnostics.PreservedMissions,
            diagnostics.FallbackReason == PulseFallbackReason.None
                ? null : diagnostics.FallbackReason.ToString());
    }
}
