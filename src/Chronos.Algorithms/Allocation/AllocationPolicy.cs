using Chronos.Algorithms.Forecasting;

namespace Chronos.Algorithms.Allocation;

/// <summary>One resource and one conservative allocation batch; costs are integer ticks per flow quantum.</summary>
public sealed class AllocationPolicy
{
    public ForecastPolicy Forecast { get; }
    public double QuantityQuantum { get; }
    public double DistanceTicksPerUnit { get; }
    public double RiskTicksPerUnit { get; }
    public long ShortagePenaltyPerQuantum { get; }
    public int MaxAugmentations { get; }

    public AllocationPolicy(ForecastPolicy forecast, double quantityQuantum = 1, double distanceTicksPerUnit = 1,
        double riskTicksPerUnit = 0, long shortagePenaltyPerQuantum = 100, int maxAugmentations = 100000)
    {
        ArgumentNullException.ThrowIfNull(forecast);
        Forecast = forecast;
        QuantityQuantum = AllocationArithmetic.Nonnegative(quantityQuantum, nameof(quantityQuantum));
        if (quantityQuantum == 0) throw new ArgumentOutOfRangeException(nameof(quantityQuantum));
        DistanceTicksPerUnit = AllocationArithmetic.Nonnegative(distanceTicksPerUnit, nameof(distanceTicksPerUnit));
        RiskTicksPerUnit = AllocationArithmetic.Nonnegative(riskTicksPerUnit, nameof(riskTicksPerUnit));
        ArgumentOutOfRangeException.ThrowIfNegative(shortagePenaltyPerQuantum);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAugmentations);
        ShortagePenaltyPerQuantum = shortagePenaltyPerQuantum;
        MaxAugmentations = maxAugmentations;
    }
}

internal static class AllocationArithmetic
{
    private const long MaxExactDoubleInteger = 9007199254740991;
    public static double Nonnegative(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(name);
        return value;
    }
    public static double Finite(double value) => double.IsFinite(value) ? value
        : throw new OverflowException("Allocation arithmetic exceeded the finite double range.");
    public static double Quantity(long units, double quantum) => Finite(units * quantum);
    public static long FloorUnits(double quantity, double quantum)
    {
        var ratio = Finite(quantity / quantum);
        if (ratio > MaxExactDoubleInteger) throw new OverflowException("Allocation quantum counts exceed exact double integer conversion range.");
        var units = checked((long)Math.Floor(ratio));
        while (units > 0 && Quantity(units, quantum) > quantity) units--;
        return units;
    }
    public static long CeilCost(double cost) => checked((long)Math.Ceiling(Finite(cost)));
}
