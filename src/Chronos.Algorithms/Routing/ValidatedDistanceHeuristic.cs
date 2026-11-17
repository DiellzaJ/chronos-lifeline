using Chronos.Core.Graph;

namespace Chronos.Algorithms.Routing;

/// <summary>Query-local consistency validation; coordinates are never assumed to be route lower bounds.</summary>
internal sealed class ValidatedDistanceHeuristic
{
    private readonly Dictionary<int, double> values = [];
    public RouteHeuristic Kind { get; private set; }
    public long VerticesChecked { get; private set; }
    public long EdgesChecked { get; private set; }
    public double At(int vertex) => Kind == RouteHeuristic.ValidatedEuclidean ? values[vertex] : 0;

    public static ValidatedDistanceHeuristic Create(GalaxyGraph graph, int targetId,
        RouteObjective objective, bool enabled, Func<int, double> edgeScore)
    {
        var result = new ValidatedDistanceHeuristic();
        if (!enabled) { result.Kind = RouteHeuristic.ZeroDisabled; return result; }
        if (objective.DistanceWeight == 0) { result.Kind = RouteHeuristic.ZeroNoDistanceWeight; return result; }
        result.Kind = RouteHeuristic.ZeroUnsafeGeometry;
        var coefficient = objective.DistanceWeight / objective.DistanceScale;
        if (!double.IsFinite(coefficient)) return result;
        var target = graph.GetLocation(targetId).Position;
        foreach (var location in graph.Locations)
        {
            result.VerticesChecked++;
            var dx = location.Position.X - target.X;
            var dy = location.Position.Y - target.Y;
            var dz = location.Position.Z - target.Z;
            var h = coefficient * Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (!double.IsFinite(h)) { result.values.Clear(); return result; }
            result.values.Add(location.Id, h);
        }
        foreach (var route in graph.Routes)
        {
            result.EdgesChecked++;
            if (!route.Metrics.IsAvailable) continue;
            if (route.IsWormhole)
            {
                result.Kind = RouteHeuristic.ZeroWormhole;
                result.values.Clear();
                return result;
            }
            double bound;
            try { bound = RoutingValidation.FiniteCost(edgeScore(route.Id) + result.values[route.DestinationId]); }
            catch (OverflowException) { result.values.Clear(); return result; }
            if (result.values[route.OriginId] > bound)
            {
                result.values.Clear();
                return result;
            }
        }
        result.Kind = RouteHeuristic.ValidatedEuclidean;
        return result;
    }
}
