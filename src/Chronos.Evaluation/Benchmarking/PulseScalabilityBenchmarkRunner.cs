using System.Diagnostics;
using System.Runtime.InteropServices;
using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;
using Chronos.Pulse;
using Chronos.Algorithms.Routing;

namespace Chronos.Evaluation.Benchmarking;

public sealed record PulseScalabilityCase(string Name, int RequestedMissions,
    int AssignedBeforeEvent, int DirectlyAffectedMissions, int DependencyClosureSize,
    int LocalizedRepairCount, int GlobalFallbackCount, int PreservedAssignments,
    int RepairedAssignments,
    PlanBenchmark FullImproved, PlanBenchmark Pulse, bool InitialPlanValid,
    bool PostEventPlansValid, bool TimedOut = false, string? Limitation = null);

public sealed record PulseScalabilityBenchmarkReport(int Seed, int Repetitions, int Warmups,
    int SpacecraftCount, int LocationCount, int RouteCount, long? ProcessPeakWorkingSetBytes,
    string Runtime, string OperatingSystem, string ProcessArchitecture,
    string MemoryMeasurement, IReadOnlyList<PulseScalabilityCase> Cases);

/// <summary>Controlled, seeded PULSE workloads with isolated pre-event mission dependencies.</summary>
public static class PulseScalabilityBenchmarkRunner
{
    public const int MaximumMissions = 500;
    public const int MaximumRepetitions = 10;
    public const int MaximumWarmups = 2;

    private enum Impact { Localized, Moderate, Broad }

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

        var rows = new List<PulseScalabilityCase>(3);
        foreach (var impact in Enum.GetValues<Impact>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var started = Stopwatch.GetTimestamp();
            var workload = CreateWorkload(missionCount, seed, impact);
            if (caseTimeout is { } limit && Stopwatch.GetElapsedTime(started) > limit)
            {
                rows.Add(Skipped(impact, missionCount, "timeout during deterministic fixture generation"));
                continue;
            }

            var initial = MissionScheduler.Schedule(workload.Graph, workload.Ships,
                workload.Missions, workload.Scheduling).Improved;
            var initialValid = ValidateAssignments(workload, initial) &&
                               initial.Assignments.Count == missionCount;
            if (!initialValid)
                throw new InvalidOperationException($"{impact} workload did not produce a complete valid initial schedule: " +
                    $"{initial.Assignments.Count}/{missionCount} missions assigned; " +
                    $"first failure: {initial.Unscheduled.FirstOrDefault().Reason}.");

            var route = workload.Graph.GetRoute(workload.EventRouteId);
            var changed = route.Metrics.WithAvailability(false);
            workload.Graph.UpdateRouteMetrics(route.Id, changed);
            var trigger = new RouteChangedEvent(1, 0, 0.5, route.Id,
                RouteChangeReason.Blocked, changed);
            if (caseTimeout is { } initialLimit && Stopwatch.GetElapsedTime(started) >= initialLimit)
            {
                rows.Add(Skipped(impact, missionCount, "case time limit reached during initial scheduling"));
                continue;
            }
            var options = new PulseRepairOptions(workload.Scheduling,
                maximumAffectedMissions: Math.Max(1, (int)Math.Ceiling(missionCount * 0.25)),
                maximumDependencyExpansions: Math.Max(1, missionCount));

            var fullSamples = new List<PlanComparisonMetrics>(repetitions);
            var pulseSamples = new List<PlanComparisonMetrics>(repetitions);
            var repairSamples = new List<PulseRepairDiagnostics>(repetitions);
            PulseComparisonResult? comparison = null;
            var timedOut = false;
            // Algorithm calls are synchronous and not cancellable; timeout is checked only at
            // safe boundaries. Use an external process supervisor for a hard wall-clock kill.
            for (var i = 0; i < warmups + repetitions; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (caseTimeout is { } elapsedLimit && Stopwatch.GetElapsedTime(started) >= elapsedLimit)
                {
                    timedOut = true;
                    break;
                }
                comparison = PulseReplanner.Compare(workload.Graph, workload.Ships,
                    workload.Missions, initial, trigger, 0, options);
                if (caseTimeout is { } afterCallLimit && Stopwatch.GetElapsedTime(started) >= afterCallLimit)
                {
                    timedOut = true;
                    break;
                }
                if (i >= warmups)
                {
                    fullSamples.Add(comparison.FullReoptimizationMetrics);
                    pulseSamples.Add(comparison.PulseMetrics);
                    repairSamples.Add(comparison.PulsePlan.Diagnostics);
                }
            }

            if (timedOut)
            {
                rows.Add(Skipped(impact, missionCount,
                    "case time limit reached at a safe boundary; a synchronous algorithm call already in progress was allowed to finish"));
                continue;
            }
            if (comparison is null || fullSamples.Count != repetitions || pulseSamples.Count != repetitions)
                throw new InvalidOperationException("Benchmark case ended without all measured repetitions.");
            var diagnostics = repairSamples[repairSamples.Count / 2];
            var directlyAffected = initial.Assignments.Count(assignment =>
                assignment.PositioningLeg?.RouteIds.Contains(route.Id) == true ||
                assignment.DeliveryLeg.RouteIds.Contains(route.Id));
            rows.Add(new(impact.ToString().ToLowerInvariant(), missionCount,
                initial.Assignments.Count, directlyAffected, diagnostics.AffectedMissions,
                repairSamples.Count(item => item.UsedLocalizedRepair),
                repairSamples.Count(item => !item.UsedLocalizedRepair),
                diagnostics.PreservedMissions,
                Math.Max(0, pulseSamples[pulseSamples.Count / 2].AssignedMissions - diagnostics.PreservedMissions),
                Summarize("Full improved", fullSamples),
                Summarize(diagnostics.UsedLocalizedRepair ? "PULSE localized" : "PULSE global fallback",
                    pulseSamples), initialValid,
                ValidateAssignments(workload, comparison.FullReoptimizationPlan) &&
                ValidateAssignments(workload, comparison.PulsePlan.Plan),
                Limitation: diagnostics.UsedLocalizedRepair ? null : $"PULSE fallback: {diagnostics.FallbackReason}"));
        }

        return new(seed, repetitions, warmups, missionCount,
            missionCount * 2 + 2, missionCount + (int)Math.Ceiling(missionCount * 0.8) + 2,
            TryGetPeakWorkingSet(),
            RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(),
            "Per-thread managed allocations are measured by the existing comparison API. " +
            "PeakWorkingSetBytes uses Process.PeakWorkingSet64 for this benchmark process; it is process-wide, " +
            "not attributable to an individual algorithm. Null means the OS returned no usable value. " +
            "An external /usr/bin/time -l attempt on macOS produced no maximum-RSS field because " +
            "sysctl kern.clockrate returned Operation not permitted. Timeout checks occur between synchronous " +
            "complete comparisons; the configured timeout is soft, and no built-in hard termination is provided.",
            rows.AsReadOnly());
    }

    private sealed record Workload(GalaxyGraph Graph, Spacecraft[] Ships, Mission[] Missions,
        MissionSchedulingOptions Scheduling, int EventRouteId);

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
        for (var i = 0; i < count; i++)
        {
            var origin = i * 2 + 1;
            var destination = origin + 1;
            graph.AddLocation(Location(origin, stock: 100));
            graph.AddLocation(Location(destination));
            var capability = (ShipCapabilities)(1 << (i % 3));
            ships[i] = new Spacecraft(i + 1, $"Evaluation ship {i + 1}", origin,
                10, 100_000, 100_000, 1, 0, 1, 0, capability);
            missions[i] = new Mission(i + 1, origin, destination, ResourceType.Food,
                1, 1_000_000, rng.Next(1, 4), rng.Next(1, 10), capability);

            if (i < affected)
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
        var objective = new RouteObjective(distanceWeight: 0, timeWeight: 1,
            fuelWeight: 0, riskWeight: 0, timeScaleHours: 24);
        var options = new MissionSchedulingOptions(objective, new(maxRoutes: 4), maxImprovementAttempts: 0);
        return new(graph, ships, missions, options, eventRouteId);
    }

    private static Location Location(int id, double stock = 0) => new(id, $"Evaluation location {id}",
        LocationKind.Planet, default, 100, 1, 1, 1,
        [new ResourceInventory(ResourceType.Food, stock, 100, 0, 0, 1)]);

    private static RouteMetrics Metrics(double distance) => new(distance, distance, distance,
        0, 100, 1);

    private static PlanBenchmark Summarize(string name, List<PlanComparisonMetrics> samples)
    {
        var ordered = samples.OrderBy(item => item.Elapsed).ToArray();
        var median = ordered[ordered.Length / 2];
        var allocations = samples.Select(item => item.ManagedAllocatedBytes).Order().ElementAt(samples.Count / 2);
        return new(name, median.Elapsed.TotalMilliseconds, ordered[0].Elapsed.TotalMilliseconds,
            ordered[^1].Elapsed.TotalMilliseconds, allocations, median.MissionUtility,
            median.AssignedMissions, median.RouteScore);
    }

    private static bool ValidateAssignments(Workload workload, MissionScheduleResult plan)
    {
        var requested = workload.Missions;
        var assignedIds = plan.Assignments.Select(item => item.Mission.Id).ToArray();
        var unscheduledIds = plan.Unscheduled.Select(item => item.Mission.Id).ToArray();
        if (!(assignedIds.Distinct().Count() == assignedIds.Length &&
               unscheduledIds.Distinct().Count() == unscheduledIds.Length &&
               !assignedIds.Intersect(unscheduledIds).Any() &&
               assignedIds.Concat(unscheduledIds).Order().SequenceEqual(requested.Select(item => item.Id).Order())))
            return false;
        var ships = workload.Ships.ToDictionary(item => item.Id);
        var outgoing = new Dictionary<(int Location, ResourceType Type), double>();
        var incoming = new Dictionary<(int Location, ResourceType Type), double>();
        foreach (var assignment in plan.Assignments)
        {
            var mission = assignment.Mission;
            if (!ships.TryGetValue(assignment.SpacecraftId, out var ship) ||
                mission.CargoAmount > ship.CargoCapacity ||
                (ship.Capabilities & mission.RequiredCapabilities) != mission.RequiredCapabilities ||
                assignment.ArrivalHours > mission.DeadlineHours ||
                !ValidLeg(workload.Graph, assignment.DeliveryLeg, mission.OriginId,
                    mission.DestinationId, mission.CargoAmount))
                return false;
            if (assignment.PositioningLeg is { } position &&
                !ValidLeg(workload.Graph, position, ship.LocationId, assignment.Mission.OriginId, 0))
                return false;
            var fuel = assignment.DeliveryLeg.Totals.Fuel +
                (assignment.PositioningLeg?.Totals.Fuel ?? 0);
            if (fuel > ship.CurrentFuel) return false;
            var sourceKey = (mission.OriginId, mission.CargoType);
            var destinationKey = (mission.DestinationId, mission.CargoType);
            outgoing[sourceKey] = outgoing.GetValueOrDefault(sourceKey) + mission.CargoAmount;
            incoming[destinationKey] = incoming.GetValueOrDefault(destinationKey) + mission.CargoAmount;
        }
        foreach (var (key, amount) in outgoing)
        {
            var inventory = workload.Graph.GetLocation(key.Location).Resources.GetValueOrDefault(key.Type);
            if (inventory is null || !inventory.IsAvailable || amount > inventory.Stock) return false;
        }
        foreach (var (key, amount) in incoming)
        {
            var inventory = workload.Graph.GetLocation(key.Location).Resources.GetValueOrDefault(key.Type);
            if (inventory is null || !inventory.IsAvailable || amount > inventory.StorageCapacity - inventory.Stock) return false;
        }
        return true;
    }

    private static bool ValidLeg(GalaxyGraph graph, ScheduleLeg leg, int from, int to, double load)
    {
        if (leg.LocationIds.Count != leg.RouteIds.Count + 1 || leg.LocationIds[0] != from ||
            leg.LocationIds[^1] != to) return false;
        for (var index = 0; index < leg.RouteIds.Count; index++)
        {
            var route = graph.GetRoute(leg.RouteIds[index]);
            if (route.OriginId != leg.LocationIds[index] ||
                route.DestinationId != leg.LocationIds[index + 1] ||
                !route.Metrics.IsAvailable || route.Metrics.MaximumCapacity < load) return false;
        }
        return true;
    }

    private static long? TryGetPeakWorkingSet()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            return process.PeakWorkingSet64 > 0 ? process.PeakWorkingSet64 : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        { return null; }
    }

    private static PulseScalabilityCase Skipped(Impact impact, int requested, string reason) =>
        new(impact.ToString().ToLowerInvariant(), requested, 0, 0, 0, 0, 0, 0, 0,
            new("not run", 0, 0, 0, 0, 0, 0, 0), new("not run", 0, 0, 0, 0, 0, 0, 0),
            false, false, true, reason);
}
