namespace Chronos.Algorithms.Routing;

public enum RouteSearchConclusion { Feasible, Infeasible, Inconclusive }
public enum RouteHeuristic { ZeroDisabled, ZeroNoDistanceWeight, ZeroWormhole, ZeroUnsafeGeometry, ValidatedEuclidean }
[Flags]
public enum RouteSearchLimits { None = 0, PerVertexLabels = 1, GeneratedLabels = 2, ExpandedLabels = 4 }

public readonly record struct RouteTotals(double Distance, double TravelTimeHours, double Fuel,
    double RiskExposure, double Reliability, double Score);

public sealed class FeasibleRoute
{
    public IReadOnlyList<int> LocationIds { get; }
    public IReadOnlyList<int> RouteIds { get; }
    public RouteTotals Totals { get; }
    public double ArrivalHours { get; }

    internal FeasibleRoute(List<int> locationIds, List<int> routeIds, RouteTotals totals, double arrivalHours)
    {
        LocationIds = locationIds.AsReadOnly();
        RouteIds = routeIds.AsReadOnly();
        Totals = totals;
        ArrivalHours = arrivalHours;
    }
}

public readonly record struct ConstrainedRouteStatistics(long GeneratedLabels, long ExpandedLabels,
    long EdgesExamined, long FeasibilityPruned, long DominancePruned, long LabelCapDrops,
    long StaleQueueEntries, int PeakQueueEntries, int PeakActiveLabels,
    long HeuristicVerticesChecked, long HeuristicEdgesChecked, TimeSpan Elapsed);

public sealed class ConstrainedRouteResult
{
    public IReadOnlyList<FeasibleRoute> Routes { get; }
    public long GraphRevision { get; }
    public RouteSearchLimits LimitsReached { get; }
    public bool SearchTruncated => LimitsReached != RouteSearchLimits.None;
    public bool OutputTruncated { get; }
    public bool ParetoFrontComplete => !SearchTruncated && !OutputTruncated;
    public RouteSearchConclusion Conclusion => Routes.Count > 0 ? RouteSearchConclusion.Feasible
        : SearchTruncated ? RouteSearchConclusion.Inconclusive : RouteSearchConclusion.Infeasible;
    public string? RequestInfeasibility { get; }
    public RouteHeuristic Heuristic { get; }
    public ConstrainedRouteStatistics Statistics { get; }

    internal ConstrainedRouteResult(List<FeasibleRoute> routes, long revision, RouteSearchLimits limitsReached,
        bool outputTruncated, string? requestInfeasibility, RouteHeuristic heuristic, ConstrainedRouteStatistics statistics)
    {
        Routes = routes.AsReadOnly();
        GraphRevision = revision;
        LimitsReached = limitsReached;
        OutputTruncated = outputTruncated;
        RequestInfeasibility = requestInfeasibility;
        Heuristic = heuristic;
        Statistics = statistics;
    }
}
