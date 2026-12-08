using System.Diagnostics;
using System.Runtime.InteropServices;
using Chronos.Algorithms.Routing;
using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Pulse;

namespace Chronos.Evaluation.Benchmarking;

public sealed record PulseScalabilityComparison(string Configuration, int ImprovementAttemptLimit,
    PlanBenchmark FullReplanning, PlanBenchmark Pulse,
    int FullImprovementAttemptsObserved, int FullAcceptedMovesObserved,
    int PulseImprovementAttemptsObserved, int PulseAcceptedMovesObserved,
    int DependencyClosureSize, int PotentiallyUnaffectedMissions,
    int LocalizedRepairCount, int GlobalFallbackCount,
    int? PreservedAssignments, int? RepairedLocallyMissions,
    int? GlobalFallbackReplannedMissions, int? GlobalFallbackFinalAssignments,
    bool FullPlanValid, bool PulsePlanValid);

public sealed record PulseScalabilityCase(string Name, string EventType,
    int MissionCount, int LocationCount, int RouteCount, int SpacecraftCount,
    int RequestedMissions, int AssignedBeforeEvent,
    int DirectlyAffectedMissions, int? DependencyClosureSize, int? PotentiallyUnaffectedMissions,
    int EventRouteId, bool EventRouteActuallyChanged, bool EventRouteWasUsedBeforeChange,
    bool InitialPlanValid, PulseScalabilityComparison? FullRebuildWithoutRelocation,
    PulseScalabilityComparison? FullBoundedImprovement,
    bool TimedOut = false, string? Limitation = null);

public sealed record PulseScalabilityBenchmarkReport(int Seed, int Repetitions, int Warmups,
    int BoundedImprovementAttemptLimit, string Runtime, string OperatingSystem,
    string ProcessArchitecture, long? ProcessPeakWorkingSetBytes,
    string MemoryMeasurement, IReadOnlyList<PulseScalabilityCase> Cases);

/// <summary>
/// Seeded event-impact workloads that compare PULSE with full rebuilds under the same
/// scheduler settings. These are controlled integration experiments, not asymptotic proofs.
/// </summary>
public static class PulseScalabilityBenchmarkRunner
{
    public const int MaximumMissions = 500;
    public const int MaximumRepetitions = 10;
    public const int MaximumWarmups = 2;
    public const int BoundedImprovementAttempts = 2;

    private enum Impact { Localized, Moderate, Broad }

    private sealed record Workload(GalaxyGraph Graph, Spacecraft[] Ships, Mission[] Missions,
        int EventRouteId, int DirectAffectedTarget);
    private sealed record ComparisonSample(PulseComparisonResult Comparison,
        bool FullPlanValid, bool PulsePlanValid);

    public static PulseScalabilityBenchmarkReport Run(int missionCount = 100, int seed = 42,
        int repetitions = 3, int warmups = 1, TimeSpan? caseTimeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(missionCount);
        if (missionCount > MaximumMissions)
            throw new ArgumentOutOfRangeException(nameof(missionCount), $"Controlled PULSE workload is capped at {MaximumMissions} missions.");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(repetitions);
        if (repetitions > MaximumRepetitions)
            throw new ArgumentOutOfRangeException(nameof(repetitions), $"Repetitions are capped at {MaximumRepetitions}.");
        ArgumentOutOfRangeException.ThrowIfNegative(warmups);
        if (warmups > MaximumWarmups)
            throw new ArgumentOutOfRangeException(nameof(warmups), $"Warmups are capped at {MaximumWarmups}.");
        if (caseTimeout is { } timeout && timeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(caseTimeout));

        var cases = new List<PulseScalabilityCase>(3);
        foreach (var impact in Enum.GetValues<Impact>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            cases.Add(RunCase(missionCount, seed, impact, repetitions, warmups,
                caseTimeout, cancellationToken));
        }

        return new(seed, repetitions, warmups, BoundedImprovementAttempts,
            RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(), TryGetPeakWorkingSet(),
            "Per-thread managed bytes are recorded separately for every full/PULSE comparison. " +
            "Process.PeakWorkingSet64 is process-wide for this command and was null on the recorded macOS host. " +
            "A prior /usr/bin/time -l attempt produced no maximum-RSS field because sysctl kern.clockrate " +
            "returned Operation not permitted. The CLI threshold is soft; use an external process supervisor " +
            "for hard termination. No managed allocation value is substituted for peak memory.",
            cases.AsReadOnly());
    }

    private static PulseScalabilityCase RunCase(int missionCount, int seed, Impact impact,
        int repetitions, int warmups, TimeSpan? caseTimeout, CancellationToken cancellationToken)
    {
        var caseStarted = Stopwatch.GetTimestamp();
        var workload = CreateWorkload(missionCount, seed, impact);
        var initialOptions = CreateSchedulingOptions(improvementAttempts: 0);
        var initial = MissionScheduler.Schedule(workload.Graph, workload.Ships,
            workload.Missions, initialOptions).Improved;
        var initialValid = MissionScheduleBenchmarkValidator.IsValid(workload.Graph,
            workload.Ships, workload.Missions, initial, initialOptions) &&
                           initial.Assignments.Count == missionCount;
        if (!initialValid)
            throw new InvalidOperationException($"{impact} workload did not produce a complete valid initial schedule: " +
                $"{initial.Assignments.Count}/{missionCount} assigned.");

        var route = workload.Graph.GetRoute(workload.EventRouteId);
        var changedMetrics = route.Metrics.WithAvailability(false);
        workload.Graph.UpdateRouteMetrics(route.Id, changedMetrics);
        var trigger = new RouteChangedEvent(1, 0, 0.5, route.Id,
            RouteChangeReason.Blocked, changedMetrics);
        var directlyAffectedIds = initial.Assignments.Where(assignment =>
                assignment.PositioningLeg?.RouteIds.Contains(route.Id) == true ||
                assignment.DeliveryLeg.RouteIds.Contains(route.Id))
            .Select(assignment => assignment.Mission.Id).ToHashSet();
        if (directlyAffectedIds.Count != workload.DirectAffectedTarget ||
            workload.Graph.GetRoute(route.Id).Metrics.IsAvailable)
            throw new InvalidOperationException("Controlled disruption did not block the intended used route set.");

        PulseScalabilityComparison? noRelocationReport = null;
        PulseScalabilityComparison? boundedReport = null;
        var timedOut = false;
        string? limitation = null;
        try
        {
            var noRelocation = MeasureComparison(workload, initial, trigger, initialOptions,
                "Full rebuild and PULSE, zero relocations", repetitions, warmups, caseStarted,
                caseTimeout, cancellationToken);
            noRelocationReport = SummarizeComparison(noRelocation, "zero-relocation", 0,
                workload.Missions.Length);
            var boundedOptions = CreateSchedulingOptions(BoundedImprovementAttempts);
            var bounded = MeasureComparison(workload, initial, trigger, boundedOptions,
                "Full bounded improvement and PULSE", repetitions, warmups, caseStarted,
                caseTimeout, cancellationToken);
            boundedReport = SummarizeComparison(bounded, "bounded-improvement",
                BoundedImprovementAttempts, workload.Missions.Length);
        }
        catch (TimeoutException exception)
        {
            timedOut = true;
            limitation = exception.Message;
        }

        var closureSize = noRelocationReport?.DependencyClosureSize ?? boundedReport?.DependencyClosureSize;
        return new(impact.ToString().ToLowerInvariant(), "RouteChangedEvent:Blocked",
            missionCount, workload.Graph.LocationCount, workload.Graph.RouteCount,
            workload.Ships.Length, workload.Missions.Length, initial.Assignments.Count,
            directlyAffectedIds.Count, closureSize,
            closureSize is { } measuredClosure ? Math.Max(0, initial.Assignments.Count - measuredClosure) : null,
            route.Id, !workload.Graph.GetRoute(route.Id).Metrics.IsAvailable,
            directlyAffectedIds.Count > 0, initialValid, noRelocationReport, boundedReport,
            timedOut, limitation);
    }

    private static List<ComparisonSample> MeasureComparison(Workload workload,
        MissionScheduleResult previousPlan, DynamicEvent trigger, MissionSchedulingOptions scheduling,
        string description, int repetitions, int warmups, long caseStarted,
        TimeSpan? caseTimeout, CancellationToken cancellationToken)
    {
        var options = new PulseRepairOptions(scheduling,
            maximumAffectedMissions: Math.Max(1, (int)Math.Ceiling(workload.Missions.Length * 0.25)),
            maximumDependencyExpansions: Math.Max(1, workload.Missions.Length));
        var samples = new List<ComparisonSample>(repetitions);
        for (var index = 0; index < warmups + repetitions; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (caseTimeout is { } before && Stopwatch.GetElapsedTime(caseStarted) >= before)
                throw new TimeoutException($"Soft PULSE case limit reached before {description} repetition {index + 1}.");
            var comparison = PulseReplanner.Compare(workload.Graph, workload.Ships,
                workload.Missions, previousPlan, trigger, 0, options);
            if (index >= warmups)
            {
                var fullValid = MissionScheduleBenchmarkValidator.IsValid(workload.Graph,
                    workload.Ships, workload.Missions, comparison.FullReoptimizationPlan, scheduling);
                var pulseValid = MissionScheduleBenchmarkValidator.IsValid(workload.Graph,
                    workload.Ships, workload.Missions, comparison.PulsePlan.Plan, scheduling);
                samples.Add(new(comparison, fullValid, pulseValid));
            }
            if (caseTimeout is { } after && Stopwatch.GetElapsedTime(caseStarted) >= after)
                throw new TimeoutException($"Soft PULSE case limit reached after {description} repetition {index + 1}.");
        }
        return samples;
    }

    private static PulseScalabilityComparison SummarizeComparison(List<ComparisonSample> samples,
        string configuration, int improvementAttemptLimit, int requestedMissions)
    {
        var median = MedianSample(samples);
        var diagnostics = samples.Select(sample => sample.Comparison.PulsePlan.Diagnostics).ToArray();
        var closureSizes = diagnostics.Select(item => item.AffectedMissions).Distinct().ToArray();
        if (closureSizes.Length != 1)
            throw new InvalidOperationException("PULSE dependency closure varied across identical seeded repetitions.");
        var closureSize = closureSizes[0];
        var localized = diagnostics.Count(item => item.UsedLocalizedRepair);
        var fallbacks = diagnostics.Length - localized;
        var pulseAssignments = median.Comparison.PulsePlan.Plan.Assignments;
        var medianDiagnostics = median.Comparison.PulsePlan.Diagnostics;
        int? preserved = localized == diagnostics.Length ? medianDiagnostics.PreservedMissions : null;
        int? repaired = localized == diagnostics.Length
            ? Math.Max(0, pulseAssignments.Count - medianDiagnostics.PreservedMissions) : null;
        int? fallbackReplanned = fallbacks == diagnostics.Length ? requestedMissions : null;
        int? fallbackFinalAssignments = fallbacks == diagnostics.Length ? pulseAssignments.Count : null;
        var fullStats = median.Comparison.FullReoptimizationPlan.Statistics;
        var pulseStats = median.Comparison.PulsePlan.Plan.Statistics;
        return new(configuration, improvementAttemptLimit,
            SummarizePlan("Full schedule rebuild", samples.Select(item =>
                (item.Comparison.FullReoptimizationMetrics, item.Comparison.FullReoptimizationPlan)).ToArray()),
            SummarizePlan(localized > 0 && fallbacks == 0 ? "PULSE localized" :
                fallbacks > 0 ? "PULSE global fallback" : "PULSE", samples.Select(item =>
                (item.Comparison.PulseMetrics, item.Comparison.PulsePlan.Plan)).ToArray()),
            fullStats.ImprovementAttempts, fullStats.AcceptedImprovements,
            pulseStats.ImprovementAttempts, pulseStats.AcceptedImprovements,
            closureSize, Math.Max(0, requestedMissions - closureSize),
            localized, fallbacks, preserved, repaired, fallbackReplanned, fallbackFinalAssignments,
            samples.All(item => item.FullPlanValid), samples.All(item => item.PulsePlanValid));
    }

    private static PlanBenchmark SummarizePlan(string name,
        (PlanComparisonMetrics Metrics, MissionScheduleResult Plan)[] samples)
    {
        var ordered = samples.OrderBy(item => item.Metrics.Elapsed).ToArray();
        var median = ordered[ordered.Length / 2];
        var allocations = samples.Select(item => item.Metrics.ManagedAllocatedBytes).Order()
            .ElementAt(samples.Length / 2);
        return new(name, median.Metrics.Elapsed.TotalMilliseconds,
            ordered[0].Metrics.Elapsed.TotalMilliseconds,
            ordered[^1].Metrics.Elapsed.TotalMilliseconds,
            allocations, median.Metrics.MissionUtility,
            median.Metrics.AssignedMissions, median.Metrics.RouteScore);
    }

    private static ComparisonSample MedianSample(List<ComparisonSample> samples) =>
        samples.OrderBy(item => item.Comparison.PulseMetrics.Elapsed)
            .ElementAt(samples.Count / 2);

    private static MissionSchedulingOptions CreateSchedulingOptions(int improvementAttempts) =>
        new(new RouteObjective(distanceWeight: 0, timeWeight: 1,
                fuelWeight: 0, riskWeight: 0, timeScaleHours: 24),
            new(maxRoutes: 4), maxImprovementAttempts: improvementAttempts);

    private static Workload CreateWorkload(int count, int seed, Impact impact)
    {
        var graph = new GalaxyGraph();
        var rng = new Random(seed);
        var hub = count * 2 + 10;
        var disruption = hub + 1;
        graph.AddLocation(Location(hub));
        graph.AddLocation(Location(disruption));
        var ships = new Spacecraft[count];
        var missions = new Mission[count];
        var affected = impact switch
        {
            Impact.Localized => Math.Max(1, (int)Math.Ceiling(count * 0.01)),
            Impact.Moderate => Math.Max(1, (int)Math.Ceiling(count * 0.10)),
            _ => Math.Max(1, (int)Math.Ceiling(count * 0.80))
        };
        var id = 1;
        var eventRouteId = -1;
        for (var index = 0; index < count; index++)
        {
            var origin = index * 2 + 1;
            var destination = origin + 1;
            graph.AddLocation(Location(origin, stock: 100));
            graph.AddLocation(Location(destination));
            var capability = (ShipCapabilities)(1 << (index % 3));
            ships[index] = new Spacecraft(index + 1, $"Evaluation ship {index + 1}", origin,
                10, 100_000, 100_000, 1, 0, 1, 0, capability);
            missions[index] = new Mission(index + 1, origin, destination, ResourceType.Food,
                1, 1_000_000, rng.Next(1, 4), rng.Next(1, 10), capability);

            if (index < affected)
            {
                graph.AddRoute(new Route(id++, origin, hub, Metrics(1)));
                if (eventRouteId < 0)
                {
                    eventRouteId = id;
                    graph.AddRoute(new Route(id++, hub, disruption, Metrics(1)));
                    graph.AddRoute(new Route(id++, hub, disruption, Metrics(2)));
                }
                graph.AddRoute(new Route(id++, disruption, destination, Metrics(1)));
            }
            else graph.AddRoute(new Route(id++, origin, destination, Metrics(1)));
        }
        return new(graph, ships, missions, eventRouteId, affected);
    }

    private static Location Location(int id, double stock = 0) => new(id, $"Evaluation location {id}",
        LocationKind.Planet, default, 100, 1, 1, 1,
        [new ResourceInventory(ResourceType.Food, stock, 100, 0, 0, 1)]);

    private static RouteMetrics Metrics(double distance) => new(distance, distance, distance,
        0, 100, 1);

    private static long? TryGetPeakWorkingSet()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            return process.PeakWorkingSet64 > 0 ? process.PeakWorkingSet64 : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or
            System.ComponentModel.Win32Exception or NotSupportedException)
        { return null; }
    }
}
