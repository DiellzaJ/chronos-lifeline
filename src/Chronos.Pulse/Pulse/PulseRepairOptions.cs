using Chronos.Algorithms.Scheduling;

namespace Chronos.Pulse;

/// <summary>Hard caps on the localized dependency closure; exceeding a cap invokes full replanning.</summary>
public sealed class PulseRepairOptions
{
    public MissionSchedulingOptions Scheduling { get; }
    public int MaximumAffectedMissions { get; }
    public int MaximumDependencyExpansions { get; }

    public PulseRepairOptions(MissionSchedulingOptions? scheduling = null,
        int maximumAffectedMissions = 64, int maximumDependencyExpansions = 256)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumAffectedMissions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumDependencyExpansions);
        Scheduling = scheduling ?? new MissionSchedulingOptions();
        MaximumAffectedMissions = maximumAffectedMissions;
        MaximumDependencyExpansions = maximumDependencyExpansions;
    }
}
