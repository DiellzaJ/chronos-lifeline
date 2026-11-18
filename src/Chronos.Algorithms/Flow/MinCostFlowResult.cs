namespace Chronos.Algorithms.Flow;

public enum FlowTermination { RequiredFlowSent, Unreachable, AugmentationLimit }

public readonly record struct FlowStatistics(long Augmentations, long ShortestPathSearches,
    long NodesSettled, long ResidualEdgesExamined, long Relaxations, long ReverseArcsUsed,
    int PeakQueueEntries, TimeSpan Elapsed);

public sealed class MinCostFlowResult
{
    public long SentFlow { get; }
    public long TotalCost { get; }
    public FlowTermination Termination { get; }
    public bool IsComplete => Termination == FlowTermination.RequiredFlowSent;
    /// <summary>Flow on each original forward arc in input order, including zero flows.</summary>
    public IReadOnlyList<long> ArcFlows { get; }
    public FlowStatistics Statistics { get; }

    internal MinCostFlowResult(long sentFlow, long totalCost, FlowTermination termination,
        long[] arcFlows, FlowStatistics statistics)
    {
        SentFlow = sentFlow;
        TotalCost = totalCost;
        Termination = termination;
        ArcFlows = Array.AsReadOnly(arcFlows);
        Statistics = statistics;
    }
}
