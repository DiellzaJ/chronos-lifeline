using Chronos.Evaluation.Benchmarking;
using System.Text.Json;

namespace Chronos.Tests;

public sealed class PulseScalabilityBenchmarkTests
{
    [Theory]
    [InlineData(25, 28, 30, 47)]
    [InlineData(50, 53, 57, 92)]
    [InlineData(100, 103, 112, 182)]
    [InlineData(200, 204, 222, 362)]
    public void ReportsActualGraphSizeAndBothComparableSchedulerConfigurations(
        int missionCount, int localizedRoutes, int moderateRoutes, int broadRoutes)
    {
        var report = PulseScalabilityBenchmarkRunner.Run(missionCount, seed: 42,
            repetitions: 1, warmups: 0);

        Assert.Equal(42, report.Seed);
        Assert.Equal(new[] { localizedRoutes, moderateRoutes, broadRoutes },
            report.Cases.Select(item => item.RouteCount));
        Assert.All(report.Cases, item =>
        {
            Assert.Equal(2 * missionCount + 2, item.LocationCount);
            Assert.Equal(missionCount, item.RequestedMissions);
            Assert.Equal(missionCount, item.AssignedBeforeEvent);
            Assert.True(item.InitialPlanValid);
            Assert.NotNull(item.FullRebuildWithoutRelocation);
            Assert.NotNull(item.FullBoundedImprovement);
            Assert.True(item.FullRebuildWithoutRelocation!.FullPlanValid);
            Assert.True(item.FullRebuildWithoutRelocation.PulsePlanValid);
            Assert.True(item.FullBoundedImprovement!.FullPlanValid);
            Assert.True(item.FullBoundedImprovement.PulsePlanValid);
            Assert.Equal(0, item.FullRebuildWithoutRelocation.FullImprovementAttemptsObserved);
            Assert.Equal(0, item.FullRebuildWithoutRelocation.PulseImprovementAttemptsObserved);
            Assert.InRange(item.FullBoundedImprovement.FullImprovementAttemptsObserved, 0, 2);
            Assert.InRange(item.FullBoundedImprovement.PulseImprovementAttemptsObserved, 0, 2);
            Assert.InRange(item.FullBoundedImprovement.FullAcceptedMovesObserved, 0,
                item.FullBoundedImprovement.FullImprovementAttemptsObserved);
            Assert.InRange(item.FullBoundedImprovement.PulseAcceptedMovesObserved, 0,
                item.FullBoundedImprovement.PulseImprovementAttemptsObserved);
        });

        Assert.Equal(new[] { Math.Max(1, (int)Math.Ceiling(missionCount * 0.01)), (int)Math.Ceiling(missionCount * 0.1),
                (int)Math.Ceiling(missionCount * 0.8) },
            report.Cases.Select(item => item.DirectlyAffectedMissions));
        Assert.Equal(new int?[] { Math.Max(1, (int)Math.Ceiling(missionCount * 0.01)),
                (int)Math.Ceiling(missionCount * 0.1),
                (int)Math.Ceiling(missionCount * 0.8) },
            report.Cases.Select(item => item.DependencyClosureSize));
        Assert.Equal(new[] { "localized", "moderate", "broad" },
            report.Cases.Select(item => item.Name));

        var localized = report.Cases[0].FullBoundedImprovement!;
        Assert.Equal(missionCount - report.Cases[0].DirectlyAffectedMissions,
            localized.PreservedAssignments);
        Assert.Equal(report.Cases[0].DirectlyAffectedMissions, localized.RepairedLocallyMissions);
        Assert.Null(localized.GlobalFallbackReplannedMissions);
        Assert.Equal(report.Repetitions, localized.LocalizedRepairCount);
        Assert.Equal(0, localized.GlobalFallbackCount);

        var broad = report.Cases[2].FullBoundedImprovement!;
        Assert.Null(broad.PreservedAssignments);
        Assert.Null(broad.RepairedLocallyMissions);
        Assert.Equal(missionCount, broad.GlobalFallbackReplannedMissions);
        Assert.Equal(missionCount, broad.GlobalFallbackFinalAssignments);
        Assert.Equal(0, broad.LocalizedRepairCount);
        Assert.Equal(report.Repetitions, broad.GlobalFallbackCount);
        using var serialized = JsonDocument.Parse(JsonSerializer.Serialize(report));
        Assert.Equal(3, serialized.RootElement.GetProperty("Cases").GetArrayLength());
    }

    [Fact]
    public void SameSeedProducesSameWorkloadAndPlanQuality()
    {
        var first = PulseScalabilityBenchmarkRunner.Run(12, seed: 73, repetitions: 1, warmups: 0);
        var second = PulseScalabilityBenchmarkRunner.Run(12, seed: 73, repetitions: 1, warmups: 0);

        Assert.Equal(first.Cases.Select(item => item.DirectlyAffectedMissions),
            second.Cases.Select(item => item.DirectlyAffectedMissions));
        Assert.Equal(first.Cases.Select(item => item.RouteCount), second.Cases.Select(item => item.RouteCount));
        Assert.Equal(first.Cases.Select(item => item.FullRebuildWithoutRelocation!.FullReplanning.AssignedMissions),
            second.Cases.Select(item => item.FullRebuildWithoutRelocation!.FullReplanning.AssignedMissions));
        Assert.Equal(first.Cases.Select(item => item.FullBoundedImprovement!.Pulse.Utility),
            second.Cases.Select(item => item.FullBoundedImprovement!.Pulse.Utility));
    }

    [Fact]
    public void ControlledWorkloadHonorsExplicitSizeAndRepetitionCaps()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PulseScalabilityBenchmarkRunner.Run(
            PulseScalabilityBenchmarkRunner.MaximumMissions + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PulseScalabilityBenchmarkRunner.Run(
            missionCount: 1, repetitions: PulseScalabilityBenchmarkRunner.MaximumRepetitions + 1));
    }
}
