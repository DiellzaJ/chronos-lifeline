using Chronos.Evaluation.Benchmarking;
using Chronos.Evaluation.Datasets;
using Chronos.Evaluation.Scenarios;

namespace Chronos.Tests;

public sealed class IntegratedPlanningBenchmarkTests
{
    [Fact]
    public void DeterministicTravelTimeStressScalesRoutesAndScheduledRouteEventWithoutMutation()
    {
        var original = IntegratedPlanningBenchmarkRunner.CreateSmallRescueScenario(42);
        var route = original.GetRoute(1);
        var stress = TravelTimeStressScenario.Apply(original, 2);

        Assert.Equal(route.Metrics.TravelTimeHours, original.GetRoute(1).Metrics.TravelTimeHours);
        Assert.Equal(route.Metrics.TravelTimeHours * 2, stress.GetRoute(1).Metrics.TravelTimeHours);
        var before = Assert.IsType<Chronos.Core.Domain.RouteChangedEvent>(original.Events.Single());
        var after = Assert.IsType<Chronos.Core.Domain.RouteChangedEvent>(stress.Events.Single());
        Assert.Equal(before.NewMetrics.TravelTimeHours * 2, after.NewMetrics.TravelTimeHours);
        Assert.Equal(route.Metrics.Risk, stress.GetRoute(1).Metrics.Risk);
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelTimeStressScenario.Apply(original, 0.9));
    }

    [Fact]
    public void IntegratedBenchmarkRunsMultipleSeedsModesStrategiesAndStressCases()
    {
        var report = IntegratedPlanningBenchmarkRunner.Run([42, 43], [1, 2], repetitions: 1, warmups: 0);

        Assert.Equal(new[] { 42, 43 }, report.Seeds);
        Assert.Equal(new[] { 1d, 2d }, report.TravelTimeMultipliers);
        Assert.Equal(24, report.Rows.Count);
        Assert.All(report.Rows, row => Assert.True(double.IsFinite(row.MedianMilliseconds)));
        var proactive = report.Rows.Where(row => row.Mode == IntegratedBenchmarkMode.ForecastDrivenPlanning).ToArray();
        Assert.All(proactive, row => Assert.True(row.PredictedShortages >= 1));
        Assert.All(proactive, row => Assert.True(row.ProposedSupplyMissions >= 1));
        Assert.All(proactive, row => Assert.True(row.CompletedSupplyMissions >= 1));
        Assert.Contains(report.Rows, row => row.Mode == IntegratedBenchmarkMode.ReactiveBaseline &&
            row.ShortageUnits > 0);
        Assert.Contains("not probability", report.MeasurementNotes, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DominanceAblationReportsSearchTruncationAndEquivalentObservedBestRoute()
    {
        var dataset = GalaxyDatasetGenerator.Generate(DatasetTier.Small, 42);
        var report = RouteDominanceBenchmarkRunner.Run(dataset, repetitions: 1, warmups: 0);

        Assert.Equal("small", report.Tier);
        Assert.Equal(42, report.Seed);
        Assert.Equal(report.Enabled.BestRouteScore, report.Disabled.BestRouteScore);
        Assert.True(report.Enabled.MedianGeneratedLabels > 0);
        Assert.True(report.Disabled.MedianGeneratedLabels > 0);
        Assert.True(report.Enabled.MedianSearchTruncated || report.Disabled.MedianSearchTruncated);
    }

    [Fact]
    public void IntegratedBenchmarkRejectsWorkloadAboveExplicitRunBudget()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => IntegratedPlanningBenchmarkRunner.Run(
            Enumerable.Range(1, 1_000), [1], repetitions: 100, warmups: 1));
    }
}
