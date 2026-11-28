using System.Diagnostics;
using Chronos.Algorithms.Scheduling;
using Chronos.Evaluation.Datasets;

namespace Chronos.Evaluation.Benchmarking;

public sealed record SchedulingBenchmarkReport(string Tier, int Seed, int Warmups,
    int Repetitions, int ImprovementAttempts, PlanBenchmark FirstFeasible,
    PlanBenchmark BoundedImprovement);

/// <summary>Repeated baseline/local-order-search comparison, intended for small and medium tiers.</summary>
public static class SchedulingBenchmarkRunner
{
    private sealed record Sample(double Milliseconds, long AllocatedBytes, MissionScheduleResult Plan);

    public static SchedulingBenchmarkReport Run(GeneratedGalaxyDataset dataset, int repetitions = 5,
        int warmups = 1, int improvementAttempts = 4)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repetitions);
        ArgumentOutOfRangeException.ThrowIfNegative(warmups);
        ArgumentOutOfRangeException.ThrowIfNegative(improvementAttempts);
        var options = new MissionSchedulingOptions(maxImprovementAttempts: improvementAttempts);
        MissionScheduleResult Baseline() => MissionScheduler.ScheduleFirstFeasible(dataset.Graph,
            dataset.Spacecraft, dataset.Missions, options);
        MissionScheduleResult Improved() => MissionScheduler.Schedule(dataset.Graph,
            dataset.Spacecraft, dataset.Missions, options).Improved;
        for (var i = 0; i < warmups; i++) { _ = Baseline(); _ = Improved(); }
        var baseline = Measure(Baseline, repetitions);
        var improved = Measure(Improved, repetitions);
        return new(dataset.Tier.Name, dataset.Seed, warmups, repetitions, improvementAttempts,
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
