using Chronos.Core.Domain;

namespace Chronos.Evaluation.Scenarios;

/// <summary>
/// Creates a deterministic uniform travel-time stress case. The multiplier is an explicit scenario
/// assumption; it is not a probability distribution, confidence interval or guarantee.
/// </summary>
public static class TravelTimeStressScenario
{
    public static ScenarioSnapshot Apply(ScenarioSnapshot scenario, double travelTimeMultiplier)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        if (!double.IsFinite(travelTimeMultiplier) || travelTimeMultiplier < 1)
            throw new ArgumentOutOfRangeException(nameof(travelTimeMultiplier),
                "Travel-time stress multiplier must be finite and at least 1.");

        var graph = scenario.CopyGraph();
        foreach (var route in graph.Routes.ToArray())
            graph.UpdateRouteMetrics(route.Id, Scale(route.Metrics, travelTimeMultiplier));

        var events = scenario.Events.Select(item => item is RouteChangedEvent changed
            ? new RouteChangedEvent(changed.Id, changed.OccursAtHours, changed.Severity,
                changed.RouteId, changed.Reason, Scale(changed.NewMetrics, travelTimeMultiplier))
            : item).ToArray();
        var suffix = travelTimeMultiplier == 1
            ? "nominal travel time"
            : $"{travelTimeMultiplier:G}x deterministic travel-time stress";
        return scenario.With(name: $"{scenario.Name} [{suffix}]", seed: scenario.Seed,
            preserveSeed: false, graph: graph, events: events);
    }

    private static RouteMetrics Scale(RouteMetrics metrics, double multiplier)
    {
        var hours = metrics.TravelTimeHours * multiplier;
        if (!double.IsFinite(hours)) throw new OverflowException("Stressed route travel time overflowed.");
        return new(metrics.Distance, hours, metrics.FuelConsumption, metrics.Risk,
            metrics.MaximumCapacity, metrics.Reliability, metrics.IsAvailable);
    }
}
