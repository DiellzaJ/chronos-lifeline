using Chronos.Core.Domain;

namespace Chronos.Algorithms.Routing;

public sealed class ConstrainedRouteRequest
{
    public Spacecraft Ship { get; }
    public Mission Mission { get; }
    /// <summary>Cargo units checked against ship and per-route capacity. Defaults to the mission cargo; zero models empty repositioning.</summary>
    public double CargoAmount { get; }
    public double DepartureHours { get; }
    public double MinimumReliability { get; }

    public ConstrainedRouteRequest(Spacecraft ship, Mission mission, double departureHours,
        double minimumReliability = 0, double? cargoAmount = null)
    {
        ArgumentNullException.ThrowIfNull(ship);
        ArgumentNullException.ThrowIfNull(mission);
        Ship = ship;
        Mission = mission;
        CargoAmount = RoutingValidation.Nonnegative(cargoAmount ?? mission.CargoAmount, nameof(cargoAmount));
        DepartureHours = RoutingValidation.Nonnegative(departureHours, nameof(departureHours));
        MinimumReliability = RoutingValidation.Probability(minimumReliability, nameof(minimumReliability));
    }
}

public sealed class RouteSearchOptions
{
    public int MaxLabelsPerVertex { get; }
    public int MaxGeneratedLabels { get; }
    public int MaxExpandedLabels { get; }
    public int MaxRoutes { get; }
    public bool UseDominance { get; }
    public bool UseAStar { get; }

    public RouteSearchOptions(int maxLabelsPerVertex = 16, int maxGeneratedLabels = 100000,
        int maxExpandedLabels = 50000, int maxRoutes = 8, bool useDominance = true, bool useAStar = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLabelsPerVertex);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxGeneratedLabels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxExpandedLabels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRoutes);
        MaxLabelsPerVertex = maxLabelsPerVertex;
        MaxGeneratedLabels = maxGeneratedLabels;
        MaxExpandedLabels = maxExpandedLabels;
        MaxRoutes = maxRoutes;
        UseDominance = useDominance;
        UseAStar = useAStar;
    }
}
