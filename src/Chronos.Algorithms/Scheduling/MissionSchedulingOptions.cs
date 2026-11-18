using Chronos.Algorithms.Routing;

namespace Chronos.Algorithms.Scheduling;

public sealed class MissionSchedulingOptions
{
    public RouteObjective Objective { get; }
    public RouteSearchOptions RouteSearch { get; }
    public double MinimumReliability { get; }
    public int MaxImprovementAttempts { get; }

    public MissionSchedulingOptions(RouteObjective? objective = null, RouteSearchOptions? routeSearch = null,
        double minimumReliability = 0, int maxImprovementAttempts = 64)
    {
        Objective = objective ?? new RouteObjective(distanceWeight: 0, timeWeight: 1, timeScaleHours: 24,
            fuelWeight: 0.25, fuelScale: 100, riskWeight: 0.25, riskScale: 1);
        RouteSearch = routeSearch ?? new RouteSearchOptions(maxRoutes: 8);
        if (!double.IsFinite(minimumReliability) || minimumReliability < 0 || minimumReliability > 1)
            throw new ArgumentOutOfRangeException(nameof(minimumReliability));
        ArgumentOutOfRangeException.ThrowIfNegative(maxImprovementAttempts);
        MinimumReliability = minimumReliability;
        MaxImprovementAttempts = maxImprovementAttempts;
    }
}
