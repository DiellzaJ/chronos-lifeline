using Chronos.Algorithms.Flow;

namespace Chronos.Tests;

public sealed class MinCostFlowOracleTests
{
    [Theory]
    [InlineData(104729)]
    [InlineData(1729)]
    [InlineData(42)]
    public void MatchesExhaustiveIntegralFlowsOnTinyDirectedNetworks(int seed)
    {
        var random = new Random(seed);
        for (var scenario = 0; scenario < 30; scenario++)
        {
            var arcs = Enumerable.Range(0, 7).Select(_ => new FlowArc(random.Next(4), random.Next(4), random.Next(3), random.Next(6))).ToArray();
            var problem = new FlowProblem(4, arcs);
            var requested = random.Next(5);
            long bestFlow = -1, bestCost = long.MaxValue;
            Enumerate(0, new long[4], 0);
            var result = MinCostFlowSolver.Solve(problem, 0, 3, requested);
            Assert.Equal(bestFlow, result.SentFlow);
            Assert.Equal(bestCost, result.TotalCost);
            MinCostFlowTests.Verify(problem, result, 0, 3);

            void Enumerate(int index, long[] net, long cost)
            {
                if (index == arcs.Length)
                {
                    if (net[1] != 0 || net[2] != 0 || net[0] != -net[3] || net[3] < 0 || net[3] > requested) return;
                    if (net[3] > bestFlow || net[3] == bestFlow && cost < bestCost)
                    { bestFlow = net[3]; bestCost = cost; }
                    return;
                }
                var arc = arcs[index];
                for (long flow = 0; flow <= arc.Capacity; flow++)
                {
                    net[arc.From] -= flow;
                    net[arc.To] += flow;
                    Enumerate(index + 1, net, cost + flow * arc.UnitCost);
                    net[arc.From] += flow;
                    net[arc.To] -= flow;
                }
            }
        }
    }
}
