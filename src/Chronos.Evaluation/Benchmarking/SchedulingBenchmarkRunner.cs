using System.Diagnostics;
using System.Runtime.InteropServices;
using Chronos.Algorithms.Scheduling;
using Chronos.Evaluation.Datasets;

namespace Chronos.Evaluation.Benchmarking;

public sealed record SchedulingBenchmarkReport(string Tier, int Seed, int Warmups,
    int Repetitions, int ImprovementAttempts, int LocationCount, int RouteCount,
    int RequestedMissions, int SpacecraftCount,
    bool FirstFeasiblePlanValid, bool BoundedImprovementPlanValid,
    string? FirstFeasibleValidationFailure, string? BoundedImprovementValidationFailure,
    int BoundedImprovementAttemptsObserved, int BoundedImprovementAcceptedMovesObserved,
    long? ProcessPeakWorkingSetBytes, string Runtime, string OperatingSystem, string ProcessArchitecture,
    string MemoryMeasurement,
    PlanBenchmark FirstFeasible, PlanBenchmark BoundedImprovement);

/// <summary>Repeated baseline/local-order-search comparison, intended for small and medium tiers.</summary>
public static class SchedulingBenchmarkRunner
{
    public const int MaximumMissions = 500;
    public const int MaximumRepetitions = 10;
    public const int MaximumWarmups = 2;
    public const int MaximumImprovementAttempts = 16;
    private sealed record Sample(double Milliseconds, long AllocatedBytes, MissionScheduleResult Plan);

    public static SchedulingBenchmarkReport Run(GeneratedGalaxyDataset dataset, int repetitions = 5,
        int warmups = 1, int improvementAttempts = 4)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repetitions);
        if (repetitions > MaximumRepetitions)
            throw new ArgumentOutOfRangeException(nameof(repetitions), $"Repetitions are capped at {MaximumRepetitions}.");
        ArgumentOutOfRangeException.ThrowIfNegative(warmups);
        if (warmups > MaximumWarmups)
            throw new ArgumentOutOfRangeException(nameof(warmups), $"Warmups are capped at {MaximumWarmups}.");
        ArgumentOutOfRangeException.ThrowIfNegative(improvementAttempts);
        if (improvementAttempts > MaximumImprovementAttempts)
            throw new ArgumentOutOfRangeException(nameof(improvementAttempts), $"Improvement attempts are capped at {MaximumImprovementAttempts}.");
        if (dataset.Missions.Count > MaximumMissions)
            throw new ArgumentOutOfRangeException(nameof(dataset), $"Scheduling workload is capped at {MaximumMissions} missions.");
        var options = new MissionSchedulingOptions(maxImprovementAttempts: improvementAttempts);
        MissionScheduleResult Baseline() => MissionScheduler.ScheduleFirstFeasible(dataset.Graph,
            dataset.Spacecraft, dataset.Missions, options);
        MissionScheduleResult Improved() => MissionScheduler.Schedule(dataset.Graph,
            dataset.Spacecraft, dataset.Missions, options).Improved;
        for (var i = 0; i < warmups; i++) { _ = Baseline(); _ = Improved(); }
        var baseline = Measure(Baseline, repetitions);
        var improved = Measure(Improved, repetitions);
        var baselineFailures = baseline.Select(sample => MissionScheduleBenchmarkValidator.TryValidate(
            dataset.Graph, dataset.Spacecraft, dataset.Missions, sample.Plan, options, out var failure)
            ? null : failure).Where(item => item is not null).Distinct().ToArray();
        var improvedFailures = improved.Select(sample => MissionScheduleBenchmarkValidator.TryValidate(
            dataset.Graph, dataset.Spacecraft, dataset.Missions, sample.Plan, options, out var failure)
            ? null : failure).Where(item => item is not null).Distinct().ToArray();
        var baselineValid = baselineFailures.Length == 0;
        var improvedValid = improvedFailures.Length == 0;
        var medianImproved = improved.OrderBy(item => item.Milliseconds).ElementAt(improved.Count / 2).Plan;
        long? processPeak = null;
        try
        {
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            if (process.PeakWorkingSet64 > 0) processPeak = process.PeakWorkingSet64;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        { }
        return new(dataset.Tier.Name, dataset.Seed, warmups, repetitions, improvementAttempts,
            dataset.Graph.LocationCount, dataset.Graph.RouteCount, dataset.Missions.Count,
            dataset.Spacecraft.Count, baselineValid, improvedValid,
            baselineFailures.FirstOrDefault(), improvedFailures.FirstOrDefault(),
            medianImproved.Statistics.ImprovementAttempts, medianImproved.Statistics.AcceptedImprovements,
            processPeak, RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(),
            "Managed allocation is measured per calling thread for each run. Process.PeakWorkingSet64 " +
            "is process-wide (including startup, dataset generation and both algorithms), not per-algorithm. " +
            "Null means the OS did not provide a usable value.",
            Summarize("First-feasible", baseline), Summarize("Bounded improvement", improved));
    }

    private static List<Sample> Measure(Func<MissionScheduleResult> action, int repetitions)
    {
        var samples = new List<Sample>(repetitions);
        for (var i = 0; i < repetitions; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var started = Stopwatch.GetTimestamp();
            var result = action();
            samples.Add(new(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - before, result));
        }
        return samples;
    }

    private static PlanBenchmark Summarize(string name, List<Sample> samples)
    {
        var ordered = samples.OrderBy(item => item.Milliseconds).ToArray();
        var median = ordered[ordered.Length / 2];
        var allocation = samples.Select(item => item.AllocatedBytes).Order().ElementAt(samples.Count / 2);
        return new(name, median.Milliseconds, ordered[0].Milliseconds, ordered[^1].Milliseconds,
            allocation, median.Plan.TotalMissionUtility, median.Plan.Assignments.Count,
            median.Plan.TotalRouteScore);
    }

}
