namespace Chronos.Algorithms.Routing;

/// <summary>Dimensionless additive score. Scales use distance units, hours, fuel units and risk exposure.</summary>
public sealed class RouteObjective
{
    public double DistanceWeight { get; }
    public double TimeWeight { get; }
    public double FuelWeight { get; }
    public double RiskWeight { get; }
    public double DistanceScale { get; }
    public double TimeScaleHours { get; }
    public double FuelScale { get; }
    public double RiskScale { get; }

    public RouteObjective(double distanceWeight = 1, double timeWeight = 0, double fuelWeight = 0,
        double riskWeight = 0, double distanceScale = 1, double timeScaleHours = 1,
        double fuelScale = 1, double riskScale = 1)
    {
        DistanceWeight = RoutingValidation.Nonnegative(distanceWeight, nameof(distanceWeight));
        TimeWeight = RoutingValidation.Nonnegative(timeWeight, nameof(timeWeight));
        FuelWeight = RoutingValidation.Nonnegative(fuelWeight, nameof(fuelWeight));
        RiskWeight = RoutingValidation.Nonnegative(riskWeight, nameof(riskWeight));
        if (distanceWeight == 0 && timeWeight == 0 && fuelWeight == 0 && riskWeight == 0)
            throw new ArgumentException("At least one objective weight must be positive.");
        DistanceScale = RoutingValidation.Positive(distanceScale, nameof(distanceScale));
        TimeScaleHours = RoutingValidation.Positive(timeScaleHours, nameof(timeScaleHours));
        FuelScale = RoutingValidation.Positive(fuelScale, nameof(fuelScale));
        RiskScale = RoutingValidation.Positive(riskScale, nameof(riskScale));
    }

    public double Evaluate(double distance, double travelTimeHours, double fuel, double risk)
    {
        RoutingValidation.Nonnegative(distance, nameof(distance));
        RoutingValidation.Nonnegative(travelTimeHours, nameof(travelTimeHours));
        RoutingValidation.Nonnegative(fuel, nameof(fuel));
        RoutingValidation.Nonnegative(risk, nameof(risk));
        // Skip zero-weight terms, so an unused dimension cannot produce 0 * infinity.
        var score = Term(DistanceWeight, distance, DistanceScale) + Term(TimeWeight, travelTimeHours, TimeScaleHours)
            + Term(FuelWeight, fuel, FuelScale) + Term(RiskWeight, risk, RiskScale);
        return RoutingValidation.FiniteCost(score);
    }

    private static double Term(double weight, double quantity, double scale) => weight == 0 ? 0 : weight * (quantity / scale);
}

internal static class RoutingValidation
{
    public static double Nonnegative(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(name);
        return value;
    }

    public static double Positive(double value, string name)
    {
        Nonnegative(value, name);
        if (value == 0) throw new ArgumentOutOfRangeException(name);
        return value;
    }

    public static double Probability(double value, string name)
    {
        Nonnegative(value, name);
        if (value > 1) throw new ArgumentOutOfRangeException(name);
        return value;
    }

    public static double FiniteCost(double value) => double.IsFinite(value)
        ? value : throw new OverflowException("Routing arithmetic exceeded the finite double range.");
}
