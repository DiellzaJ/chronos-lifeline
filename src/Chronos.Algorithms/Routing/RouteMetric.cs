namespace Chronos.Algorithms.Routing;

/// <summary>One additive objective per search; no normalization or combined score.</summary>
public enum RouteMetric
{
    Distance,
    TravelTime,
    FuelConsumption
}
