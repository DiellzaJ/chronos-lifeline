namespace Chronos.Algorithms.Flow;

/// <summary>Integer capacity quanta and nonnegative cost ticks per quantum. Input index is the arc ID.</summary>
public sealed class FlowArc
{
    public int From { get; }
    public int To { get; }
    public long Capacity { get; }
    public long UnitCost { get; }

    public FlowArc(int from, int to, long capacity, long unitCost)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(from);
        ArgumentOutOfRangeException.ThrowIfNegative(to);
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        ArgumentOutOfRangeException.ThrowIfNegative(unitCost);
        From = from;
        To = to;
        Capacity = capacity;
        UnitCost = unitCost;
    }
}

public sealed class FlowProblem
{
    public int VertexCount { get; }
    public IReadOnlyList<FlowArc> Arcs { get; }

    public FlowProblem(int vertexCount, IEnumerable<FlowArc> arcs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(vertexCount);
        ArgumentNullException.ThrowIfNull(arcs);
        var copy = new List<FlowArc>();
        foreach (var arc in arcs)
        {
            ArgumentNullException.ThrowIfNull(arc);
            if (arc.From >= vertexCount || arc.To >= vertexCount)
                throw new ArgumentException("Arc endpoint is outside the compact vertex range.", nameof(arcs));
            copy.Add(arc);
        }
        VertexCount = vertexCount;
        Arcs = copy.AsReadOnly();
    }
}
