namespace Chronos.Algorithms.Forecasting;

/// <summary>Hours and resource units. Rate margins are deterministic stress assumptions, not confidence levels.</summary>
public sealed class ForecastPolicy
{
    public double HorizonHours { get; }
    public double LeadTimeHours { get; }
    public double DelayBufferHours { get; }
    public double PlanningLeadTimeHours { get; }
    public double SafetyStock { get; }
    public double ProductionLossFraction { get; }
    public double ConsumptionIncreaseFraction { get; }

    public ForecastPolicy(double horizonHours, double leadTimeHours = 0, double delayBufferHours = 0,
        double safetyStock = 0, double productionLossFraction = 0, double consumptionIncreaseFraction = 0)
    {
        HorizonHours = ForecastArithmetic.Nonnegative(horizonHours, nameof(horizonHours));
        LeadTimeHours = ForecastArithmetic.Nonnegative(leadTimeHours, nameof(leadTimeHours));
        DelayBufferHours = ForecastArithmetic.Nonnegative(delayBufferHours, nameof(delayBufferHours));
        PlanningLeadTimeHours = ForecastArithmetic.Finite(leadTimeHours + delayBufferHours);
        SafetyStock = ForecastArithmetic.Nonnegative(safetyStock, nameof(safetyStock));
        ProductionLossFraction = ForecastArithmetic.Nonnegative(productionLossFraction, nameof(productionLossFraction));
        if (productionLossFraction > 1) throw new ArgumentOutOfRangeException(nameof(productionLossFraction));
        ConsumptionIncreaseFraction = ForecastArithmetic.Nonnegative(consumptionIncreaseFraction, nameof(consumptionIncreaseFraction));
    }
}

internal static class ForecastArithmetic
{
    public static double Nonnegative(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(name);
        return value;
    }

    public static double Finite(double value) => double.IsFinite(value) ? value
        : throw new OverflowException("Forecast arithmetic exceeded the finite double range.");
}
