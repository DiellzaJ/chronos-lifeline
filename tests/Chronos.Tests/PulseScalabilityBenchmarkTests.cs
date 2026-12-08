using Chronos.Evaluation.Benchmarking;
using System.Text.Json;

namespace Chronos.Tests;

public sealed class PulseScalabilityBenchmarkTests
{
    [Fact]
    public void ControlledWorkloadsAreSeededFeasibleAndDistinguishLocalizedFromFallback()
    {
        var report = PulseScalabilityBenchmarkRunner.Run(20, seed: 42, repetitions: 1, warmups: 0);

        Assert.Equal(20, report.SpacecraftCount);
        Assert.Equal(42, report.Seed);
        Assert.False(string.IsNullOrWhiteSpace(report.ProcessArchitecture));
        Assert.Equal(new[] { "localized", "moderate", "broad" }, report.Cases.Select(item => item.Name));
        Assert.All(report.Cases, item =>
        {
            Assert.Equal(20, item.RequestedMissions);
            Assert.Equal(20, item.AssignedBeforeEvent);
            Assert.True(item.InitialPlanValid);
            Assert.True(item.PostEventPlansValid);
            Assert.True(double.IsFinite(item.FullImproved.MedianMilliseconds));
            Assert.True(double.IsFinite(item.Pulse.MedianMilliseconds));
            Assert.True(item.FullImproved.MedianAllocatedBytes >= 0);
            Assert.True(item.Pulse.MedianAllocatedBytes >= 0);
        });
        Assert.Equal(1, report.Cases[0].DirectlyAffectedMissions);
        Assert.Equal(1, report.Cases[0].DependencyClosureSize);
        Assert.Equal(1, report.Cases[0].LocalizedRepairCount);
        Assert.Equal(0, report.Cases[0].GlobalFallbackCount);
        Assert.Equal(2, report.Cases[1].DirectlyAffectedMissions);
        Assert.Equal(2, report.Cases[1].DependencyClosureSize);
        Assert.Equal(1, report.Cases[1].LocalizedRepairCount);
        Assert.Equal(16, report.Cases[2].DirectlyAffectedMissions);
        Assert.Equal(16, report.Cases[2].DependencyClosureSize);
        Assert.Equal(0, report.Cases[2].LocalizedRepairCount);
        Assert.Equal(1, report.Cases[2].GlobalFallbackCount);
        Assert.Contains("fallback", report.Cases[2].Pulse.Name, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(20, report.Cases[0].PreservedAssignments + report.Cases[0].RepairedAssignments);
        using var serialized = JsonDocument.Parse(JsonSerializer.Serialize(report));
        Assert.Equal(3, serialized.RootElement.GetProperty("Cases").GetArrayLength());
    }

    [Fact]
    public void SameSeedProducesTheSameControlledScheduleAndAffectedCounts()
    {
        var first = PulseScalabilityBenchmarkRunner.Run(12, seed: 73, repetitions: 1, warmups: 0);
        var second = PulseScalabilityBenchmarkRunner.Run(12, seed: 73, repetitions: 1, warmups: 0);

        Assert.Equal(first.Cases.Select(item => item.DirectlyAffectedMissions),
            second.Cases.Select(item => item.DirectlyAffectedMissions));
        Assert.Equal(first.Cases.Select(item => item.FullImproved.AssignedMissions),
            second.Cases.Select(item => item.FullImproved.AssignedMissions));
        Assert.Equal(first.Cases.Select(item => item.FullImproved.Utility),
            second.Cases.Select(item => item.FullImproved.Utility));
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
