using System.Diagnostics;
using System.Runtime.InteropServices;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Evaluation.Datasets;
using Chronos.Evaluation.Planning;
using Chronos.Evaluation.Scenarios;
using Chronos.Pulse;

namespace Chronos.Evaluation.Benchmarking;

public enum IntegratedBenchmarkMode { ReactiveBaseline, ForecastDrivenPlanning }

public sealed record IntegratedBenchmarkRow(string Tier, int Seed, double TravelTimeMultiplier,
    IntegratedBenchmarkMode Mode, SimulationReplanningStrategyKind Strategy,
    double MedianMilliseconds, double MinimumMilliseconds, double MaximumMilliseconds,
    long MedianManagedAllocatedBytes, int PredictedShortages, int ProposedSupplyMissions,
    int ScheduledSupplyMissions, int CompletedSupplyMissions, int FailedMissions,
    double ShortageUnits, double WasteUnits, double CivilizationScore,
    int FullReplans, int LocalizedRepairs, int Fallbacks,
    double InfrastructureDpBenefit, double InfrastructureGreedyBenefit,
    double InfrastructureDpMilliseconds, double InfrastructureGreedyMilliseconds,
    double DistanceTraveled, double TravelTimeHours, double FuelConsumed, double RiskExposure,
    double OperatingCostCredits);

public sealed record IntegratedPlanningBenchmarkReport(int Warmups, int Repetitions,
    IReadOnlyList<int> Seeds, IReadOnlyList<double> TravelTimeMultipliers,
    long? ProcessPeakWorkingSetBytes, string Runtime, string OperatingSystem,
    string MeasurementNotes, IReadOnlyList<IntegratedBenchmarkRow> Rows);

/// <summary>
/// Repeated small-tier end-to-end comparison. Includes deterministic route-time stress cases,
/// reactive simulation, forecast-driven planning, and three chronological replanning strategies.
/// </summary>
public static class IntegratedPlanningBenchmarkRunner
{
    private const long MaximumAlgorithmRuns = 50_000;
    private sealed record Sample(double Milliseconds, long AllocatedBytes,
        RunMetrics Metrics);
    private sealed record RunMetrics(int Shortages, int Proposed, int Scheduled, int Completed,
        int Failed, double Shortage, double Waste, double Score, int FullReplans,
        int LocalizedRepairs, int Fallbacks, double DpBenefit, double GreedyBenefit,
        double DpMilliseconds, double GreedyMilliseconds, double Distance,
        double TravelTime, double Fuel, double Risk, double OperatingCost);

    private static readonly (SimulationReplanningStrategyKind Kind, Func<ISimulationReplanningStrategy> Create)[] Strategies =
    [
        (SimulationReplanningStrategyKind.GlobalBaseline, () => new GlobalBaselineReplanningStrategy()),
        (SimulationReplanningStrategyKind.FullImproved, () => new FullImprovedReplanningStrategy()),
        (SimulationReplanningStrategyKind.PulseWithFallback, () => new PulseSimulationReplanningStrategy())
    ];

    public static IntegratedPlanningBenchmarkReport Run(IEnumerable<int> seeds,
        IEnumerable<double>? travelTimeMultipliers = null, int repetitions = 3, int warmups = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(seeds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repetitions);
        ArgumentOutOfRangeException.ThrowIfNegative(warmups);
        var seedValues = seeds.Distinct().Order().ToArray();
        if (seedValues.Length == 0) throw new ArgumentException("At least one seed is required.", nameof(seeds));
        var stressValues = (travelTimeMultipliers ?? [1d, 1.5d]).Distinct().Order().ToArray();
        if (stressValues.Length == 0 || stressValues.Any(value => !double.IsFinite(value) || value < 1))
            throw new ArgumentOutOfRangeException(nameof(travelTimeMultipliers));
        var requestedRuns = checked((long)seedValues.Length * stressValues.Length *
            Strategies.Length * Enum.GetValues<IntegratedBenchmarkMode>().Length * (warmups + (long)repetitions));
        if (requestedRuns > MaximumAlgorithmRuns)
            throw new ArgumentOutOfRangeException(nameof(repetitions),
                $"The requested {requestedRuns:N0} complete planning runs exceed the configured benchmark budget of {MaximumAlgorithmRuns:N0}.");

        var rows = new List<IntegratedBenchmarkRow>();
        foreach (var seed in seedValues)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var baseline = CreateSmallRescueScenario(seed);
            foreach (var multiplier in stressValues)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var scenario = TravelTimeStressScenario.Apply(baseline, multiplier);
                foreach (var strategy in Strategies)
                foreach (var mode in Enum.GetValues<IntegratedBenchmarkMode>())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    RunMetrics Execute() => ExecuteOnce(scenario, mode, strategy.Create());
                    for (var i = 0; i < warmups; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        _ = Execute();
                    }
                    var samples = new List<Sample>(repetitions);
                    for (var i = 0; i < repetitions; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
                        var started = Stopwatch.GetTimestamp();
                        var result = Execute();
                        samples.Add(new(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                            GC.GetAllocatedBytesForCurrentThread() - allocatedBefore, result));
                    }
                    rows.Add(Summarize(baseline.Name, seed, multiplier, mode, strategy.Kind, samples));
                }
            }
        }

        using var process = Process.GetCurrentProcess();
        process.Refresh();
        return new(warmups, repetitions, Array.AsReadOnly(seedValues),
            Array.AsReadOnly(stressValues), process.PeakWorkingSet64 > 0 ? process.PeakWorkingSet64 : null,
            RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
            "Per-run managed allocated bytes and elapsed time are measured on the calling thread. " +
            "Process peak working set is process-wide for the complete command, not attributed to a row. " +
            "Stress multipliers are deterministic travel-time assumptions, not probability distributions.",
            rows.AsReadOnly());
    }

    private static RunMetrics ExecuteOnce(ScenarioSnapshot scenario, IntegratedBenchmarkMode mode,
        ISimulationReplanningStrategy strategy)
    {
        if (mode == IntegratedBenchmarkMode.ReactiveBaseline)
        {
            var simulation = SimulationEngine.Run(scenario.ToSimulationScenario(), strategy);
            return new(0, 0, 0, 0, simulation.Statistics.MissionsFailed,
                simulation.Statistics.ResourceShortageUnits, simulation.Statistics.ResourceWasteUnits,
                simulation.Score.Total, simulation.ReplanningSummary.FullReplans,
                simulation.ReplanningSummary.LocalizedRepairs, simulation.ReplanningSummary.Fallbacks,
                0, 0, 0, 0, simulation.TransportTotals.Distance,
                simulation.TransportTotals.TravelTimeHours,
                simulation.TransportTotals.Fuel, simulation.TransportTotals.RiskExposure,
                simulation.TransportTotals.OperatingCostCredits);
        }

        var options = new AutonomousOperationsOptions(
            new Chronos.Algorithms.Forecasting.ForecastPolicy(scenario.HorizonHours),
            infrastructureBudgetCredits: 100, infrastructureBudgetQuantumCredits: 1);
        var result = AutonomousOperationsService.Run(scenario, options,
            replanningStrategy: strategy);
        var generatedIds = result.SupplyMissions.Select(item => item.Mission.Id).ToHashSet();
        var scheduled = result.Scheduling.Improved.Assignments.Count(item => generatedIds.Contains(item.Mission.Id));
        var completed = result.Simulation.Missions.Count(item => generatedIds.Contains(item.Id) && item.State == MissionState.Completed);
        return new(result.CriticalShortages.Count, result.SupplyMissions.Count, scheduled, completed,
            result.Simulation.Statistics.MissionsFailed, result.Simulation.Statistics.ResourceShortageUnits,
            result.Simulation.Statistics.ResourceWasteUnits, result.Simulation.Score.Total,
            result.Simulation.ReplanningSummary.FullReplans,
            result.Simulation.ReplanningSummary.LocalizedRepairs,
            result.Simulation.ReplanningSummary.Fallbacks,
            result.InfrastructureRecommendations.DynamicProgramming.TotalBenefitPoints,
            result.InfrastructureRecommendations.GreedyBaseline.TotalBenefitPoints,
            result.InfrastructureRecommendations.DynamicProgramming.Statistics.Elapsed.TotalMilliseconds,
            result.InfrastructureRecommendations.GreedyBaseline.Statistics.Elapsed.TotalMilliseconds,
            result.Simulation.TransportTotals.Distance, result.Simulation.TransportTotals.TravelTimeHours,
            result.Simulation.TransportTotals.Fuel,
            result.Simulation.TransportTotals.RiskExposure,
            result.Simulation.TransportTotals.OperatingCostCredits);
    }

    private static IntegratedBenchmarkRow Summarize(string tier, int seed, double multiplier,
        IntegratedBenchmarkMode mode, SimulationReplanningStrategyKind strategy, List<Sample> samples)
    {
        var ordered = samples.OrderBy(item => item.Milliseconds).ToArray();
        var median = ordered[ordered.Length / 2];
        var allocation = samples.Select(item => item.AllocatedBytes).Order().ElementAt(samples.Count / 2);
        var metric = median.Metrics;
        return new(tier, seed, multiplier, mode, strategy, median.Milliseconds,
            ordered[0].Milliseconds, ordered[^1].Milliseconds, allocation,
            metric.Shortages, metric.Proposed, metric.Scheduled, metric.Completed,
            metric.Failed, metric.Shortage, metric.Waste, metric.Score,
            metric.FullReplans, metric.LocalizedRepairs, metric.Fallbacks,
            metric.DpBenefit, metric.GreedyBenefit, metric.DpMilliseconds, metric.GreedyMilliseconds,
            metric.Distance, metric.TravelTime, metric.Fuel, metric.Risk, metric.OperatingCost);
    }

    public static ScenarioSnapshot CreateSmallRescueScenario(int seed)
    {
        var generated = GalaxyDatasetGenerator.Generate(DatasetTier.Small, seed);
        var graph = generated.Graph;
        ReplaceFood(1, new ResourceInventory(ResourceType.Food, 10_000, 20_000, 0, 0, 1));
        ReplaceFood(2, new ResourceInventory(ResourceType.Food, 12, 20_000, 0, 1, 10));
        var ship = new Spacecraft(1, "Evaluation supply ship", 1, 20, 1_000, 1_000,
            1, 0, 0.99, 1);
        var route = graph.GetRoute(1);
        var closure = new RouteChangedEvent(1, 0.01, 1, route.Id,
            RouteChangeReason.Blocked, route.Metrics.WithAvailability(false));
        var facility = new Infrastructure(1, "Frontier food reserve", 2,
            InfrastructureKind.Farm, 50, 2, 0, 0, 1,
            new Dictionary<ResourceType, double> { [ResourceType.Food] = 100 });
        return new ScenarioSnapshot("Seeded small-tier rescue", seed, graph, [ship], [],
            [facility], [closure], 24);

        void ReplaceFood(int locationId, ResourceInventory replacement)
        {
            var location = graph.GetLocation(locationId);
            graph.UpdateLocation(new Location(location.Id, location.Name, location.Kind,
                location.Position, location.Population, location.TechnologyLevel, location.DefenseLevel,
                location.StrategicImportance, location.Resources.Values.Where(item => item.Type != ResourceType.Food)
                    .Append(replacement)));
        }
    }
}
