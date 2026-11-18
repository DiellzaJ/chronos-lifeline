using Chronos.Algorithms.Flow;

namespace Chronos.Tests;

public sealed class MinCostFlowTests
{
    [Fact]
    public void ReverseResidualArcRepairsAnEarlierAssignment()
    {
        var problem = new FlowProblem(6,
        [new(0, 1, 1, 0), new(0, 2, 1, 0), new(1, 3, 1, 0), new(1, 4, 1, 1),
            new(2, 3, 1, 1), new(2, 4, 1, 100), new(3, 5, 1, 0), new(4, 5, 1, 0)]);
        var result = MinCostFlowSolver.Solve(problem, 0, 5, 2);
        Assert.True(result.IsComplete);
        Assert.Equal(2, result.TotalCost);
        Assert.Equal(2, result.SentFlow);
        Assert.Equal(0, result.ArcFlows[2]);
        Assert.Equal(1, result.ArcFlows[3]);
        Assert.Equal(1, result.ArcFlows[4]);
        Assert.True(result.Statistics.ReverseArcsUsed > 0);
        Verify(problem, result, 0, 5);
        Assert.Equal(result.ArcFlows, MinCostFlowSolver.Solve(problem, 0, 5, 2).ArcFlows);
    }

    [Fact]
    public void BottleneckPushesMultipleUnitsAndUnreachableDemandIsPartial()
    {
        var problem = new FlowProblem(3, [new(0, 1, 5, 2), new(1, 2, 3, 4)]);
        var result = MinCostFlowSolver.Solve(problem, 0, 2, 10);
        Assert.Equal(FlowTermination.Unreachable, result.Termination);
        Assert.Equal(3, result.SentFlow);
        Assert.Equal(18, result.TotalCost);
        Assert.Equal(1, result.Statistics.Augmentations);
        Verify(problem, result, 0, 2);
    }

    [Fact]
    public void ParallelZeroCostSelfLoopsAndZeroCapacitiesAreSafe()
    {
        var problem = new FlowProblem(2, [new(0, 0, 10, 0), new(0, 1, 0, 0), new(0, 1, 2, 3), new(0, 1, 3, 0)]);
        var result = MinCostFlowSolver.Solve(problem, 0, 1, 4);
        Assert.Equal(3, result.TotalCost);
        Assert.Equal(new long[] { 0, 0, 1, 3 }, result.ArcFlows);
        Verify(problem, result, 0, 1);
        Assert.Throws<NotSupportedException>(() => ((IList<long>)result.ArcFlows).Clear());
    }

    [Fact]
    public void ZeroFlowEmptyNetworkAndAugmentationLimitsAreDistinct()
    {
        var empty = new FlowProblem(2, []);
        Assert.True(MinCostFlowSolver.Solve(empty, 0, 1, 0).IsComplete);
        Assert.Equal(FlowTermination.Unreachable, MinCostFlowSolver.Solve(empty, 0, 1, 1).Termination);
        var problem = new FlowProblem(2, [new(0, 1, 1, 0), new(0, 1, 1, 1)]);
        var limited = MinCostFlowSolver.Solve(problem, 0, 1, 2, 1);
        Assert.Equal(FlowTermination.AugmentationLimit, limited.Termination);
        Assert.Equal(1, limited.SentFlow);
        Verify(problem, limited, 0, 1);
    }

    [Fact]
    public void LongMaxCostIsNotAnUnreachableSentinelAndArithmeticCannotWrap()
    {
        var problem = new FlowProblem(2, [new(0, 1, 2, long.MaxValue)]);
        Assert.Equal(long.MaxValue, MinCostFlowSolver.Solve(problem, 0, 1, 1).TotalCost);
        Assert.Throws<OverflowException>(() => MinCostFlowSolver.Solve(problem, 0, 1, 2));
        var path = new FlowProblem(3, [new(0, 1, 1, long.MaxValue), new(1, 2, 1, 1)]);
        Assert.Throws<OverflowException>(() => MinCostFlowSolver.Solve(path, 0, 2, 1));
    }

    [Fact]
    public void InvalidModelsAndQueriesAreRejectedAndInputCollectionsAreCopied()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlowArc(-1, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlowArc(0, -1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlowArc(0, 1, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlowArc(0, 1, 1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlowProblem(-1, []));
        Assert.Throws<ArgumentNullException>(() => new FlowProblem(2, null!));
        Assert.Throws<ArgumentNullException>(() => new FlowProblem(2, [null!]));
        Assert.Throws<ArgumentException>(() => new FlowProblem(2, [new(0, 2, 1, 0)]));
        var arcs = new List<FlowArc> { new(0, 1, 1, 2) };
        var problem = new FlowProblem(2, arcs);
        arcs.Clear();
        Assert.Single(problem.Arcs);
        Assert.Throws<ArgumentNullException>(() => MinCostFlowSolver.Solve(null!, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MinCostFlowSolver.Solve(problem, -1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MinCostFlowSolver.Solve(problem, 0, 2, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MinCostFlowSolver.Solve(problem, 0, 1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MinCostFlowSolver.Solve(problem, 0, 1, 1, 0));
        Assert.Throws<ArgumentException>(() => MinCostFlowSolver.Solve(problem, 0, 0, 1));
    }

    internal static void Verify(FlowProblem problem, MinCostFlowResult result, int source, int sink)
    {
        var net = new long[problem.VertexCount];
        long cost = 0;
        for (var index = 0; index < problem.Arcs.Count; index++)
        {
            var arc = problem.Arcs[index];
            var flow = result.ArcFlows[index];
            Assert.InRange(flow, 0, arc.Capacity);
            net[arc.From] -= flow;
            net[arc.To] += flow;
            cost += flow * arc.UnitCost;
        }
        for (var vertex = 0; vertex < net.Length; vertex++)
            Assert.Equal(vertex == source ? -result.SentFlow : vertex == sink ? result.SentFlow : 0, net[vertex]);
        Assert.Equal(cost, result.TotalCost);
    }
}
