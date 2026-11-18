using Chronos.Algorithms.Allocation;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class ResourceAllocationOracleTests
{
    [Theory]
    [InlineData(104729)]
    [InlineData(1729)]
    [InlineData(42)]
    public void AllocationObjectiveMatchesExhaustiveSmallTransportationTables(int seed)
    {
        var random = new Random(seed);
        for (var scenario = 0; scenario < 30; scenario++)
        {
            var supply = new[] { random.Next(3), random.Next(3) };
            var demand = new[] { random.Next(3), random.Next(3) };
            var capacity = Enumerable.Range(0, 4).Select(_ => random.Next(3)).ToArray();
            var cost = Enumerable.Range(0, 4).Select(_ => random.Next(6)).ToArray();
            var graph = new GalaxyGraph();
            for (var index = 0; index < 2; index++)
            {
                ResourceAllocationTests.Location(graph, index, supply[index], 10);
                ResourceAllocationTests.Location(graph, index + 10, 0, 10, consumption: demand[index]);
            }
            for (var from = 0; from < 2; from++)
            for (var to = 0; to < 2; to++)
            {
                var index = from * 2 + to;
                ResourceAllocationTests.Route(graph, index, from, to + 10, cost[index], capacity[index]);
            }
            long best = long.MaxValue;
            for (var a = 0; a <= capacity[0]; a++)
            for (var b = 0; b <= capacity[1]; b++)
            for (var c = 0; c <= capacity[2]; c++)
            for (var d = 0; d <= capacity[3]; d++)
            {
                if (a + b > supply[0] || c + d > supply[1] || a + c > demand[0] || b + d > demand[1]) continue;
                var candidate = a * cost[0] + b * cost[1] + c * cost[2] + d * cost[3]
                    + (demand[0] - a - c + demand[1] - b - d) * 5;
                best = Math.Min(best, candidate);
            }
            var plan = ResourceAllocationTests.Allocate(graph, ResourceAllocationTests.Policy(penalty: 5));
            Assert.True(plan.OptimizationCompleted);
            Assert.Equal(best, plan.TotalCostTicks);
            Assert.Equal(plan.TotalExportedUnits, plan.Receipts.Sum(receipt => receipt.ReceivedUnits));
            Assert.All(plan.Exports, export => Assert.True(export.RemainingStock >= 0));
            Assert.All(plan.Receipts, receipt => Assert.True(receipt.ResultingStock <= 10));
        }
    }

    [Fact]
    public void IndependentCheapestLaneGreedyBaselineCanLoseToResidualRepair()
    {
        var costs = new[] { 0, 1, 1, 100 };
        var remainingSupply = new[] { 1, 1 };
        var remainingDemand = new[] { 1, 1 };
        long greedyCost = 0;
        foreach (var index in Enumerable.Range(0, 4).OrderBy(index => costs[index]).ThenBy(index => index))
        {
            var amount = Math.Min(remainingSupply[index / 2], remainingDemand[index % 2]);
            remainingSupply[index / 2] -= amount;
            remainingDemand[index % 2] -= amount;
            greedyCost += amount * costs[index];
        }
        var graph = new GalaxyGraph();
        ResourceAllocationTests.Location(graph, 0, 1, 10);
        ResourceAllocationTests.Location(graph, 1, 1, 10);
        ResourceAllocationTests.Location(graph, 10, 0, 10, consumption: 1);
        ResourceAllocationTests.Location(graph, 11, 0, 10, consumption: 1);
        for (var index = 0; index < 4; index++) ResourceAllocationTests.Route(graph, index, index / 2, 10 + index % 2, costs[index], 1);
        var plan = ResourceAllocationTests.Allocate(graph, ResourceAllocationTests.Policy(penalty: 1000));
        Assert.Equal(100, greedyCost);
        Assert.Equal(2, plan.TotalCostTicks);
        Assert.True(plan.AllDemandSatisfied);
        Assert.True(plan.Flow.Statistics.ReverseArcsUsed > 0);
    }
}
