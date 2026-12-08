using Chronos.Algorithms.Routing;
using Chronos.Evaluation.Benchmarking;
using Chronos.Evaluation.Datasets;
using Chronos.Evaluation.Json;
using Chronos.Evaluation.Selection;
using Xunit;

namespace Chronos.Tests;

public sealed class Phase10EvaluationTests
{
    [Theory]
    [InlineData("small", 100, 500, 50)]
    [InlineData("medium", 1_000, 10_000, 500)]
    [InlineData("large", 10_000, 100_000, 5_000)]
    [InlineData("extreme", 100_000, 1_000_000, 50_000)]
    public void AssignmentTiersHaveRequiredInputSizes(string name, int locations, int routes, int missions)
    {
        var tier = DatasetTier.Parse(name);
        Assert.Equal(locations, tier.LocationCount);
        Assert.Equal(routes, tier.RouteCount);
        Assert.Equal(missions, tier.MissionCount);
    }

    [Fact]
    public void GeneratorIsDeterministicAndProducesReachableGraph()
    {
        var left = GalaxyDatasetGenerator.Generate(DatasetTier.Small, 513);
        var right = GalaxyDatasetGenerator.Generate(DatasetTier.Small, 513);

        Assert.Equal(left.Graph.LocationCount, right.Graph.LocationCount);
        Assert.Equal(left.Graph.RouteCount, right.Graph.RouteCount);
        Assert.Equal(left.Spacecraft.Select(item => item.LocationId), right.Spacecraft.Select(item => item.LocationId));
        Assert.Equal(left.Missions.Select(item => (item.OriginId, item.DestinationId, item.Priority)),
            right.Missions.Select(item => (item.OriginId, item.DestinationId, item.Priority)));
        Assert.Equal(DijkstraRouter.FindShortestPath(left.Graph, 1, 100).TotalCost,
            DijkstraRouter.FindShortestPath(right.Graph, 1, 100).TotalCost);
    }

    [Fact]
    public void BenchmarkUsesRepeatedMeasurementsAndChecksAlgorithmAgreement()
    {
        var dataset = GalaxyDatasetGenerator.Generate(DatasetTier.Small, 42);

        var report = RouteBenchmarkRunner.Run(dataset, repetitions: 3, warmups: 1);

        Assert.Equal(3, report.Repetitions);
        Assert.Equal(1, report.Warmups);
        Assert.True(report.ResultsAgree);
        Assert.Equal(500, report.Routes);
        Assert.True(report.Dijkstra.MedianAllocatedBytes > 0);
        Assert.True(report.AStar.MedianAllocatedBytes > 0);
        Assert.True(report.ProcessPeakWorkingSetBytes is null or > 0);
    }

    [Fact]
    public void EqualBoundGraphIsAnAStarWorstCaseAndPreservesCorrectness()
    {
        var dataset = GalaxyDatasetGenerator.Generate(DatasetTier.Small, 42, DatasetShape.EqualBound);
        var dijkstra = DijkstraRouter.FindShortestPath(dataset.Graph, 1, 100);
        var astar = AStarRouter.FindShortestPath(dataset.Graph, 1, 100);

        Assert.Equal(dijkstra.TotalCost, astar.TotalCost);
        Assert.Equal(100, dijkstra.Statistics.NodesSettled);
        Assert.Equal(100, astar.Statistics.NodesSettled);
    }

    [Fact]
    public void PulseBenchmarkRunsRepeatedBaselinesAndReportsLocalizedClosure()
    {
        var report = PulseBenchmarkRunner.Run(repetitions: 3, warmups: 1);

        Assert.Equal(3, report.Repetitions);
        Assert.Equal(1, report.Warmups);
        Assert.True(report.PulseWasLocalized);
        Assert.Equal(1, report.SeededMissions);
        Assert.Equal(1, report.AffectedMissions);
        Assert.Equal(1, report.PreservedMissions);
        Assert.Equal(14, report.BlindGreedy.Utility);
        Assert.Equal(report.BlindGreedy.Utility, report.FullReoptimization.Utility);
        Assert.Equal(report.FullReoptimization.Utility, report.Pulse.Utility);
    }

    [Fact]
    public void SchedulerBenchmarkReportsFirstFeasibleAndBoundedImprovement()
    {
        var dataset = GalaxyDatasetGenerator.Generate(DatasetTier.Small, 42);
        var report = SchedulingBenchmarkRunner.Run(dataset, repetitions: 1, warmups: 0,
            improvementAttempts: 1);

        Assert.Equal(1, report.Repetitions);
        Assert.True(report.FirstFeasible.MedianAllocatedBytes > 0);
        Assert.True(report.BoundedImprovement.MedianAllocatedBytes > 0);
        Assert.InRange(report.FirstFeasible.AssignedMissions, 0, 50);
        Assert.InRange(report.BoundedImprovement.AssignedMissions, 0, 50);
        Assert.Equal(50, report.RequestedMissions);
        Assert.Equal(10, report.SpacecraftCount);
        Assert.True(report.FirstFeasiblePlanValid, report.FirstFeasibleValidationFailure);
        Assert.True(report.BoundedImprovementPlanValid, report.BoundedImprovementValidationFailure);
        Assert.InRange(report.BoundedImprovementAttemptsObserved, 0, 1);
        Assert.InRange(report.BoundedImprovementAcceptedMovesObserved, 0,
            report.BoundedImprovementAttemptsObserved);
        Assert.False(string.IsNullOrWhiteSpace(report.Runtime));
        Assert.False(string.IsNullOrWhiteSpace(report.ProcessArchitecture));
    }

    [Fact]
    public void ControlledSchedulingWorkloadReportsGraphFleetAndValidatedPlans()
    {
        var tier = new DatasetTier("controlled-50", 100, 500, 50);
        var dataset = GalaxyDatasetGenerator.Generate(tier, 42);
        var report = SchedulingBenchmarkRunner.Run(dataset, repetitions: 1, warmups: 0,
            improvementAttempts: 2);

        Assert.Equal(100, report.LocationCount);
        Assert.Equal(500, report.RouteCount);
        Assert.Equal(50, report.RequestedMissions);
        Assert.Equal(10, report.SpacecraftCount);
        Assert.True(report.FirstFeasiblePlanValid, report.FirstFeasibleValidationFailure);
        Assert.True(report.BoundedImprovementPlanValid, report.BoundedImprovementValidationFailure);
        Assert.InRange(report.BoundedImprovementAttemptsObserved, 0, 2);
        Assert.InRange(report.BoundedImprovementAcceptedMovesObserved, 0,
            report.BoundedImprovementAttemptsObserved);
    }

    [Fact]
    public void SchedulerBenchmarkRejectsMissionCountsAboveSafeMediumTierCap()
    {
        var dataset = GalaxyDatasetGenerator.Generate(DatasetTier.Small, 42);
        var oversized = new GeneratedGalaxyDataset(dataset.Tier, dataset.Seed, dataset.Graph,
            dataset.Spacecraft, Enumerable.Repeat(dataset.Missions[0],
                SchedulingBenchmarkRunner.MaximumMissions + 1).ToArray(), dataset.Shape);

        Assert.Throws<ArgumentOutOfRangeException>(() => SchedulingBenchmarkRunner.Run(oversized));
    }

    [Fact]
    public async Task GeneratedJsonRoundTripsIntoRouteQueryInput()
    {
        var dataset = GalaxyDatasetGenerator.Generate(DatasetTier.Small, 88);
        var path = Path.Combine(Path.GetTempPath(), $"chronos-phase10-{Guid.NewGuid():N}.json");
        try
        {
            await RouteDatasetJson.SaveAsync(dataset, path);
            var loaded = RouteDatasetJson.Load(path);
            var result = DijkstraRouter.FindShortestPath(loaded.Graph,
                loaded.Query.OriginId, loaded.Query.DestinationId, loaded.Query.Metric);
            var expected = DijkstraRouter.FindShortestPath(dataset.Graph, 1, 100, RouteMetric.Distance);

            Assert.Equal("small", loaded.Tier);
            Assert.Equal(88, loaded.Seed);
            Assert.Equal(500, loaded.Graph.RouteCount);
            Assert.Equal(10, loaded.Spacecraft.Count);
            Assert.Equal(50, loaded.Missions.Count);
            Assert.Equal(expected.TotalCost, result.TotalCost);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void AdaptiveSelectorUsesSizeUncertaintyUrgencyAndBudgetDeterministically()
    {
        var small = AdaptiveStrategySelector.Recommend(new(100, 500, 50, 5,
            24, 0.05, 100_000, true, true));
        var large = AdaptiveStrategySelector.Recommend(new(100_000, 1_000_000, 50_000, 40,
            12, 0.05, 2_000_000, true, true));
        var uncertain = AdaptiveStrategySelector.Recommend(new(100_000, 1_000_000, 50_000, 40,
            12, 0.8, 2_000_000, true, true));

        Assert.Equal(RouteSearchChoice.Dijkstra, small.RouteSearch);
        Assert.Equal(MissionPlanningChoice.PulseLocalizedRepair, small.MissionPlanning);
        Assert.Equal(RouteSearchChoice.AStar, large.RouteSearch);
        Assert.Equal(MissionPlanningChoice.PulseLocalizedRepair, large.MissionPlanning);
        Assert.Equal(RouteSearchChoice.Dijkstra, uncertain.RouteSearch);
        Assert.Equal(large, AdaptiveStrategySelector.Recommend(new(100_000, 1_000_000,
            50_000, 40, 12, 0.05, 2_000_000, true, true)));
        var budgetLimited = AdaptiveStrategySelector.Recommend(new(1_000, 10_000,
            500, 200, 48, 0.05, 100, false, false));
        Assert.Equal(MissionPlanningChoice.FirstFeasible, budgetLimited.MissionPlanning);
        var budgeted = AdaptiveStrategySelector.Recommend(new(1_000, 10_000,
            100, 0, 24, 0.05, 10_000, false, false));
        Assert.Equal(MissionPlanningChoice.ImprovedSchedule, budgeted.MissionPlanning);
    }

    [Fact]
    public void SelectorRejectsInvalidSummary()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AdaptiveStrategySelector.Recommend(
            new(10, 5, 2, 3, 24, 0.1, 10, true, false)));
        Assert.Throws<ArgumentOutOfRangeException>(() => AdaptiveStrategySelector.Recommend(
            new(10, 5, 2, 1, 24, double.NaN, 10, false, false)));
    }
}
