using Chronos.Algorithms.Routing;
using Chronos.Evaluation.Scenarios;

namespace Chronos.Web.Services;

public enum RouteLabAlgorithm
{
    Dijkstra,
    AStar
}

/// <summary>Stable HTML values for the Route Lab algorithm selector.</summary>
public static class RouteLabAlgorithmSelection
{
    public const string DijkstraValue = "dijkstra";
    public const string AStarValue = "astar";

    public static string ToValue(RouteLabAlgorithm algorithm) => algorithm switch
    {
        RouteLabAlgorithm.Dijkstra => DijkstraValue,
        RouteLabAlgorithm.AStar => AStarValue,
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm))
    };

    public static RouteLabAlgorithm Parse(string value) => value switch
    {
        DijkstraValue => RouteLabAlgorithm.Dijkstra,
        AStarValue => RouteLabAlgorithm.AStar,
        _ => throw new ArgumentException("Select Dijkstra or A*.", nameof(value))
    };
}

/// <summary>Pairs the dispatched implementation identity with its output; identity is independent of heuristic metadata.</summary>
public sealed record RouteLabRun(RouteLabAlgorithm Algorithm, RouteSearchResult Result)
{
    public static RouteLabRun Execute(ScenarioSnapshot snapshot, int originId, int destinationId,
        RouteMetric metric, RouteLabAlgorithm algorithm) =>
        new(algorithm, ScenarioExecutionService.Route(snapshot, originId, destinationId, metric,
            useAStar: algorithm == RouteLabAlgorithm.AStar));
}
