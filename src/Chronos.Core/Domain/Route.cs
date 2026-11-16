namespace Chronos.Core.Domain;

/// <summary>Immutable weights; time in hours, capacity in cargo units per traversal.</summary>
public sealed class RouteMetrics
{
    public double Distance { get; }
    public double TravelTimeHours { get; }
    public double FuelConsumption { get; }
    public double Risk { get; }
    public double MaximumCapacity { get; }
    public double Reliability { get; }
    public double FailureProbability => 1 - Reliability;
    public bool IsAvailable { get; }

    public RouteMetrics(double distance, double travelTimeHours, double fuelConsumption,
        double risk, double maximumCapacity, double reliability, bool isAvailable = true)
    {
        Distance = Guard.Nonnegative(distance, nameof(distance));
        TravelTimeHours = Guard.Nonnegative(travelTimeHours, nameof(travelTimeHours));
        FuelConsumption = Guard.Nonnegative(fuelConsumption, nameof(fuelConsumption));
        Risk = Guard.Probability(risk, nameof(risk));
        MaximumCapacity = Guard.Nonnegative(maximumCapacity, nameof(maximumCapacity));
        Reliability = Guard.Probability(reliability, nameof(reliability));
        IsAvailable = isAvailable;
    }

    public RouteMetrics WithAvailability(bool available) =>
        new(Distance, TravelTimeHours, FuelConsumption, Risk, MaximumCapacity, Reliability, available);
}

public sealed class Route
{
    public int Id { get; }
    public int OriginId { get; }
    public int DestinationId { get; }
    public bool IsWormhole { get; }
    public RouteMetrics Metrics { get; }

    public Route(int id, int originId, int destinationId, RouteMetrics metrics, bool isWormhole = false)
    {
        Id = Guard.Id(id, nameof(id));
        OriginId = Guard.Id(originId, nameof(originId));
        DestinationId = Guard.Id(destinationId, nameof(destinationId));
        ArgumentNullException.ThrowIfNull(metrics);
        Metrics = metrics;
        IsWormhole = isWormhole;
    }
}
