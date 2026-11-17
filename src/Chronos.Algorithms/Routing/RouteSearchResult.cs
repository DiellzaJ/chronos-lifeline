namespace Chronos.Algorithms.Routing;

public readonly record struct RouteSearchStatistics(
    long NodesSettled,
    long EdgesExamined,
    long RelaxationAttempts,
    long SuccessfulRelaxations,
    long StaleQueueEntries,
    TimeSpan Elapsed);

/// <summary>A result for one graph revision, not a ship-feasible mission assignment.</summary>
public sealed class RouteSearchResult
{
    public int OriginId { get; }
    public int DestinationId { get; }
    public RouteMetric Metric { get; }
    public long GraphRevision { get; }
    public bool IsReachable => TotalCost.HasValue;
    public double? TotalCost { get; }
    public IReadOnlyList<int> LocationIds { get; }
    public IReadOnlyList<int> RouteIds { get; }
    public RouteSearchStatistics Statistics { get; }
    public RouteHeuristic Heuristic { get; }
    public long HeuristicVerticesChecked { get; }
    public long HeuristicEdgesChecked { get; }

    internal RouteSearchResult(int originId, int destinationId, RouteMetric metric, long graphRevision,
        double? totalCost, List<int> locationIds, List<int> routeIds, RouteSearchStatistics statistics,
        RouteHeuristic heuristic = RouteHeuristic.ZeroDisabled, long heuristicVerticesChecked = 0, long heuristicEdgesChecked = 0)
    {
        OriginId = originId;
        DestinationId = destinationId;
        Metric = metric;
        GraphRevision = graphRevision;
        TotalCost = totalCost;
        LocationIds = locationIds.AsReadOnly();
        RouteIds = routeIds.AsReadOnly();
        Statistics = statistics;
        Heuristic = heuristic;
        HeuristicVerticesChecked = heuristicVerticesChecked;
        HeuristicEdgesChecked = heuristicEdgesChecked;
    }
}
