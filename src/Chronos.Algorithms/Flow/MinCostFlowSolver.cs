using System.Diagnostics;

namespace Chronos.Algorithms.Flow;

/// <summary>From-scratch successive shortest augmenting paths with exact integer potentials and lazy Dijkstra.</summary>
public static class MinCostFlowSolver
{
    private struct ResidualEdge(int from, int to, long capacity, long cost)
    {
        public int From = from;
        public int To = to;
        public long Capacity = capacity;
        public long Cost = cost;
    }

    public static MinCostFlowResult Solve(FlowProblem problem, int source, int sink, long requiredFlow,
        int maxAugmentations = 100000)
    {
        ArgumentNullException.ThrowIfNull(problem);
        if (source < 0 || source >= problem.VertexCount) throw new ArgumentOutOfRangeException(nameof(source));
        if (sink < 0 || sink >= problem.VertexCount) throw new ArgumentOutOfRangeException(nameof(sink));
        if (source == sink) throw new ArgumentException("Source and sink must differ.");
        ArgumentOutOfRangeException.ThrowIfNegative(requiredFlow);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAugmentations);
        var started = Stopwatch.GetTimestamp();
        var adjacency = new List<int>[problem.VertexCount];
        for (var vertex = 0; vertex < adjacency.Length; vertex++) adjacency[vertex] = [];
        var edges = new List<ResidualEdge>(checked(problem.Arcs.Count * 2));
        foreach (var arc in problem.Arcs)
        {
            var index = edges.Count;
            edges.Add(new(arc.From, arc.To, arc.Capacity, arc.UnitCost));
            edges.Add(new(arc.To, arc.From, 0, -arc.UnitCost));
            adjacency[arc.From].Add(index);
            adjacency[arc.To].Add(index ^ 1);
        }
        var potential = new long[problem.VertexCount];
        var distance = new long[problem.VertexCount];
        var reached = new bool[problem.VertexCount];
        var previous = new int[problem.VertexCount];
        var queue = new PriorityQueue<int, (long Distance, int Vertex)>();
        long sent = 0, totalCost = 0, augmentations = 0, searches = 0, settled = 0, examined = 0, relaxations = 0, reverseUsed = 0;
        var peakQueue = 0;
        var termination = FlowTermination.RequiredFlowSent;

        while (sent < requiredFlow)
        {
            if (augmentations >= maxAugmentations) { termination = FlowTermination.AugmentationLimit; break; }
            searches++;
            Array.Clear(reached);
            queue.Clear();
            reached[source] = true;
            distance[source] = 0;
            queue.Enqueue(source, (0, source));
            peakQueue = Math.Max(peakQueue, queue.Count);
            while (queue.TryDequeue(out var vertex, out var priority))
            {
                if (priority.Distance != distance[vertex]) continue;
                settled++;
                foreach (var index in adjacency[vertex])
                {
                    examined++;
                    var edge = edges[index];
                    if (edge.Capacity == 0) continue;
                    var reduced = checked(edge.Cost + potential[vertex] - potential[edge.To]);
                    if (reduced < 0) throw new InvalidOperationException("Negative reduced cost violates the potential invariant.");
                    var candidate = checked(distance[vertex] + reduced);
                    if (reached[edge.To] && candidate >= distance[edge.To]) continue;
                    reached[edge.To] = true;
                    distance[edge.To] = candidate;
                    previous[edge.To] = index;
                    queue.Enqueue(edge.To, (candidate, edge.To));
                    peakQueue = Math.Max(peakQueue, queue.Count);
                    relaxations++;
                }
            }
            // Run Dijkstra to exhaustion before updating every reachable potential.
            if (!reached[sink]) { termination = FlowTermination.Unreachable; break; }
            for (var vertex = 0; vertex < potential.Length; vertex++)
                if (reached[vertex]) potential[vertex] = checked(potential[vertex] + distance[vertex]);

            var amount = requiredFlow - sent;
            long pathCost = 0;
            for (var vertex = sink; vertex != source; vertex = edges[previous[vertex]].From)
            {
                var edge = edges[previous[vertex]];
                amount = Math.Min(amount, edge.Capacity);
                pathCost = checked(pathCost + edge.Cost);
            }
            totalCost = checked(totalCost + checked(amount * pathCost));
            for (var vertex = sink; vertex != source; vertex = edges[previous[vertex]].From)
            {
                var index = previous[vertex];
                var forward = edges[index];
                forward.Capacity -= amount;
                edges[index] = forward;
                var reverse = edges[index ^ 1];
                reverse.Capacity = checked(reverse.Capacity + amount);
                edges[index ^ 1] = reverse;
                if ((index & 1) != 0) reverseUsed++;
            }
            sent = checked(sent + amount);
            augmentations++;
        }
        var flows = new long[problem.Arcs.Count];
        for (var index = 0; index < flows.Length; index++) flows[index] = problem.Arcs[index].Capacity - edges[index * 2].Capacity;
        return new MinCostFlowResult(sent, totalCost, termination, flows,
            new(augmentations, searches, settled, examined, relaxations, reverseUsed, peakQueue, Stopwatch.GetElapsedTime(started)));
    }
}
