using Chronos.Algorithms.Forecasting;
using Chronos.Core.Domain;

namespace Chronos.Evaluation.Planning;

/// <summary>Deterministic policy and explicit work limits for one integrated planning run.</summary>
public sealed class AutonomousOperationsOptions
{
    public ForecastPolicy Forecast { get; }
    public double QuantityQuantum { get; }
    public double DistanceTicksPerUnit { get; }
    public double RiskTicksPerUnit { get; }
    public long ShortagePenaltyPerQuantum { get; }
    public double InfrastructureBudgetCredits { get; }
    public double InfrastructureBudgetQuantumCredits { get; }
    public int MaximumGeneratedMissions { get; }
    public bool EnableEventShortageReassessment { get; }
    public int MaximumEventReassessments { get; }
    public int MaximumEventGeneratedMissions { get; }
    public IReadOnlyDictionary<ResourceType, ShipCapabilities> RequiredCapabilities { get; }

    public AutonomousOperationsOptions(ForecastPolicy forecast, double quantityQuantum = 1,
        double distanceTicksPerUnit = 1, double riskTicksPerUnit = 10,
        long shortagePenaltyPerQuantum = 100, double infrastructureBudgetCredits = 0,
        double infrastructureBudgetQuantumCredits = 10, int maximumGeneratedMissions = 10_000,
        IReadOnlyDictionary<ResourceType, ShipCapabilities>? requiredCapabilities = null,
        bool enableEventShortageReassessment = true, int maximumEventReassessments = 8,
        int maximumEventGeneratedMissions = 64)
    {
        ArgumentNullException.ThrowIfNull(forecast);
        Forecast = forecast;
        QuantityQuantum = Nonnegative(quantityQuantum, nameof(quantityQuantum));
        if (quantityQuantum == 0) throw new ArgumentOutOfRangeException(nameof(quantityQuantum));
        DistanceTicksPerUnit = Nonnegative(distanceTicksPerUnit, nameof(distanceTicksPerUnit));
        RiskTicksPerUnit = Nonnegative(riskTicksPerUnit, nameof(riskTicksPerUnit));
        ArgumentOutOfRangeException.ThrowIfNegative(shortagePenaltyPerQuantum);
        ShortagePenaltyPerQuantum = shortagePenaltyPerQuantum;
        InfrastructureBudgetCredits = Nonnegative(infrastructureBudgetCredits, nameof(infrastructureBudgetCredits));
        InfrastructureBudgetQuantumCredits = Nonnegative(infrastructureBudgetQuantumCredits, nameof(infrastructureBudgetQuantumCredits));
        if (infrastructureBudgetQuantumCredits == 0)
            throw new ArgumentOutOfRangeException(nameof(infrastructureBudgetQuantumCredits));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumGeneratedMissions);
        MaximumGeneratedMissions = maximumGeneratedMissions;
        EnableEventShortageReassessment = enableEventShortageReassessment;
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEventReassessments);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEventGeneratedMissions);
        MaximumEventReassessments = maximumEventReassessments;
        MaximumEventGeneratedMissions = maximumEventGeneratedMissions;

        var capabilities = requiredCapabilities is null
            ? new Dictionary<ResourceType, ShipCapabilities>()
            : new Dictionary<ResourceType, ShipCapabilities>(requiredCapabilities);
        foreach (var (resource, value) in capabilities)
        {
            if (!Enum.IsDefined(resource)) throw new ArgumentOutOfRangeException(nameof(requiredCapabilities));
            const ShipCapabilities known = ShipCapabilities.Refrigerated | ShipCapabilities.Medical | ShipCapabilities.HazardShielding;
            if ((value & ~known) != 0) throw new ArgumentOutOfRangeException(nameof(requiredCapabilities));
        }
        RequiredCapabilities = new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceType, ShipCapabilities>(capabilities);
    }

    public static AutonomousOperationsOptions ForHorizon(double horizonHours) =>
        new(new ForecastPolicy(horizonHours));

    private static double Nonnegative(double value, string name) =>
        double.IsFinite(value) && value >= 0 ? value : throw new ArgumentOutOfRangeException(name);
}
