using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class ConstrainedRoutingOracleTests
{
    [Theory]
    [InlineData(104729)]
    [InlineData(1729)]
    [InlineData(42)]
    public void MatchesExhaustiveDagPathsWithAndWithoutSearchPruning(int seed)
    {
        var random = new Random(seed);
        for (var scenario = 0; scenario < 8; scenario++)
        {
            var graph = ConstrainedRoutingTests.Graph(0, 1, 2, 3, 4);
            var edges = new List<Route>();
            for (var from = 0; from < 4; from++)
            for (var to = from + 1; to < 5; to++)
            for (var parallel = 0; parallel < 2; parallel++)
            {
                var route = new Route(edges.Count, from, to,
                    new(random.Next(12) / 4.0, 1 + random.Next(3), random.Next(5), random.Next(4) / 4.0,
                        random.Next(4) == 0 ? 4 : 10, random.Next(2) == 0 ? 0.5 : 1, random.Next(5) != 0));
                graph.AddRoute(route);
                edges.Add(route);
            }
            var request = ConstrainedRoutingTests.Request(destination: 4, fuel: 8, deadline: 8, minReliability: 0.125);
            var objective = new RouteObjective();
            var allPaths = new List<RouteTotals>();
            Enumerate(0, new(0, 0, 0, 0, 1, 0));
            var expected = allPaths.Distinct().Where(candidate => !allPaths.Any(other => other != candidate && Dominates(other, candidate)))
                .OrderBy(Key).ToArray();
            foreach (var pruning in new[] { true, false })
            foreach (var astar in new[] { true, false })
            {
                var result = ConstrainedRouter.FindRoutes(graph, request, objective,
                    new(maxLabelsPerVertex: 10000, maxGeneratedLabels: 100000, maxExpandedLabels: 100000,
                        maxRoutes: 10000, useDominance: pruning, useAStar: astar));
                Assert.True(result.ParetoFrontComplete);
                Assert.Equal(expected, result.Routes.Select(route => route.Totals).OrderBy(Key));
                foreach (var route in result.Routes) VerifyPath(graph, request, route);
            }

            // Independent exhaustive enumeration is only practical on these tiny acyclic graphs.
            void Enumerate(int location, RouteTotals totals)
            {
                if (location == 4) { allPaths.Add(totals); return; }
                foreach (var route in edges.Where(route => route.OriginId == location))
                {
                    var edge = route.Metrics;
                    if (!edge.IsAvailable || edge.MaximumCapacity < 5 || edge.Reliability == 0) continue;
                    var next = new RouteTotals(totals.Distance + edge.Distance,
                        totals.TravelTimeHours + edge.TravelTimeHours, totals.Fuel + edge.FuelConsumption,
                        totals.RiskExposure + edge.Risk, totals.Reliability * edge.Reliability, totals.Score + edge.Distance);
                    if (next.Fuel <= 8 && next.TravelTimeHours <= 8 && next.Reliability >= 0.125)
                        Enumerate(route.DestinationId, next);
                }
            }
        }
    }

    [Fact]
    public void PruningReducesGeneratedLabelsWithoutChangingTheFrontierOnDuplicateEdges()
    {
        var graph = ConstrainedRoutingTests.Graph(0, 1, 2);
        for (var edge = 0; edge < 10; edge++) ConstrainedRoutingTests.Add(graph, edge, 0, 1, 1, 1, 1);
        ConstrainedRoutingTests.Add(graph, 10, 1, 2, 1, 1, 1);
        var request = ConstrainedRoutingTests.Request();
        var pruned = ConstrainedRouter.FindRoutes(graph, request, new RouteObjective());
        var unpruned = ConstrainedRouter.FindRoutes(graph, request, new RouteObjective(), new(useDominance: false));
        Assert.Equal(Assert.Single(pruned.Routes).Totals, Assert.Single(unpruned.Routes).Totals);
        Assert.True(pruned.ParetoFrontComplete);
        Assert.True(unpruned.ParetoFrontComplete);
        Assert.Equal(3, pruned.Statistics.GeneratedLabels);
        Assert.Equal(21, unpruned.Statistics.GeneratedLabels);
        Assert.True(pruned.Statistics.PeakActiveLabels < unpruned.Statistics.PeakActiveLabels);
    }

    private static (double, double, double, double, double, double) Key(RouteTotals totals) =>
        (totals.Distance, totals.TravelTimeHours, totals.Fuel, totals.RiskExposure, totals.Reliability, totals.Score);

    private static bool Dominates(RouteTotals left, RouteTotals right) => left.Distance <= right.Distance
        && left.TravelTimeHours <= right.TravelTimeHours && left.Fuel <= right.Fuel
        && left.RiskExposure <= right.RiskExposure && left.Reliability >= right.Reliability && left.Score <= right.Score;

    private static void VerifyPath(GalaxyGraph graph, ConstrainedRouteRequest request, FeasibleRoute result)
    {
        Assert.Equal(request.Mission.OriginId, result.LocationIds[0]);
        Assert.Equal(request.Mission.DestinationId, result.LocationIds[^1]);
        Assert.Equal(result.RouteIds.Count + 1, result.LocationIds.Count);
        double distance = 0, time = 0, fuel = 0, risk = 0, reliability = request.Ship.Reliability;
        for (var index = 0; index < result.RouteIds.Count; index++)
        {
            var route = graph.GetRoute(result.RouteIds[index]);
            Assert.Equal(result.LocationIds[index], route.OriginId);
            Assert.Equal(result.LocationIds[index + 1], route.DestinationId);
            Assert.True(route.Metrics.IsAvailable);
            Assert.True(route.Metrics.MaximumCapacity >= request.Mission.CargoAmount);
            distance += route.Metrics.Distance;
            time += Math.Max(route.Metrics.TravelTimeHours, route.Metrics.Distance / request.Ship.Speed);
            fuel += route.Metrics.FuelConsumption;
            risk += route.Metrics.Risk;
            reliability *= route.Metrics.Reliability;
        }
        Assert.Equal(new RouteTotals(distance, time, fuel, risk, reliability, distance), result.Totals);
        Assert.True(fuel <= request.Ship.CurrentFuel);
        Assert.True(result.ArrivalHours <= request.Mission.DeadlineHours);
        Assert.True(reliability >= request.MinimumReliability);
    }
}
