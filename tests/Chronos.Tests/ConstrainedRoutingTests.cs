using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class ConstrainedRoutingTests
{
    [Fact]
    public void KeepsFuelTradeoffsThatASingleLabelWouldLose()
    {
        var graph = Bridge();
        var result = ConstrainedRouter.FindRoutes(graph, Request(), new RouteObjective());
        var route = Assert.Single(result.Routes);
        Assert.Equal(new[] { 1, 2 }, route.RouteIds);
        Assert.Equal(new[] { 0, 1, 2 }, route.LocationIds);
        Assert.Equal(3, route.Totals.Distance);
        Assert.Equal(4, route.Totals.Fuel);
        Assert.Equal(3, route.Totals.TravelTimeHours);
        Assert.Equal(3, route.Totals.Score);
        Assert.Equal(3, route.ArrivalHours);
        Assert.Equal(RouteSearchConclusion.Feasible, result.Conclusion);
        Assert.True(result.ParetoFrontComplete);
        Assert.Equal(graph.Revision, result.GraphRevision);
        Assert.True(result.Statistics.FeasibilityPruned > 0);
        Assert.True(result.Statistics.Elapsed >= TimeSpan.Zero);
    }

    [Fact]
    public void CapCanHideTheOnlyFeasibleRouteAndMustReportInconclusive()
    {
        var result = ConstrainedRouter.FindRoutes(Bridge(), Request(), new RouteObjective(), new(maxLabelsPerVertex: 1));
        Assert.Empty(result.Routes);
        Assert.Equal(RouteSearchConclusion.Inconclusive, result.Conclusion);
        Assert.True(result.LimitsReached.HasFlag(RouteSearchLimits.PerVertexLabels));
        Assert.True(result.Statistics.LabelCapDrops > 0);
        Assert.False(result.ParetoFrontComplete);
    }

    [Fact]
    public void ReturnsDistinctTradeoffsAndObjectiveChangesTheirRanking()
    {
        var graph = Bridge();
        Add(graph, 3, 0, 2, 4, 1, 6, risk: 0.3, reliability: 0.8);
        var distance = ConstrainedRouter.FindRoutes(graph, Request(minReliability: 0.8), new RouteObjective());
        Assert.Equal(2, distance.Routes.Count);
        Assert.Equal(new[] { 1, 2 }, distance.Routes[0].RouteIds);
        Assert.Equal(new[] { 3 }, distance.Routes[1].RouteIds);
        var emergency = ConstrainedRouter.FindRoutes(graph, Request(minReliability: 0.8),
            new RouteObjective(distanceWeight: 0, timeWeight: 1, timeScaleHours: 10));
        Assert.Equal(new[] { 3 }, emergency.Routes[0].RouteIds);
        Assert.Equal(0.1, emergency.Routes[0].Totals.Score);
        Assert.Equal(RouteHeuristic.ZeroNoDistanceWeight, emergency.Heuristic);
        var limited = ConstrainedRouter.FindRoutes(graph, Request(), new RouteObjective(), new(maxRoutes: 1));
        Assert.Single(limited.Routes);
        Assert.True(limited.OutputTruncated);
        Assert.False(limited.SearchTruncated);
        Assert.False(limited.ParetoFrontComplete);
    }

    [Fact]
    public void EnforcesEveryEdgeCapacityAvailabilityAndPositiveSuccessProbability()
    {
        var graph = Graph(0, 2);
        Add(graph, 0, 0, 2, 1, 1, 1, capacity: 4);
        Add(graph, 1, 0, 2, 1, 1, 1, available: false);
        Add(graph, 2, 0, 2, 1, 1, 1, reliability: 0);
        Add(graph, 3, 0, 2, 2, 2, 2, capacity: 5);
        var result = ConstrainedRouter.FindRoutes(graph, Request(), new RouteObjective());
        Assert.Equal(new[] { 3 }, Assert.Single(result.Routes).RouteIds);
        Assert.Equal(3, result.Statistics.FeasibilityPruned);
        graph.SetRouteAvailability(3, false);
        Assert.Equal(RouteSearchConclusion.Infeasible,
            ConstrainedRouter.FindRoutes(graph, Request(), new RouteObjective()).Conclusion);
    }

    [Fact]
    public void FuelAndDeadlineBoundariesAreHardWithoutEpsilon()
    {
        var request = Request(fuel: 4, deadline: 3);
        Assert.Single(ConstrainedRouter.FindRoutes(Bridge(), request, new RouteObjective()).Routes);
        Assert.Empty(ConstrainedRouter.FindRoutes(Bridge(), Request(fuel: Math.BitDecrement(4)), new RouteObjective()).Routes);
        Assert.Empty(ConstrainedRouter.FindRoutes(Bridge(), Request(deadline: Math.BitDecrement(3)), new RouteObjective()).Routes);
    }

    [Fact]
    public void ReliabilityIncludesShipOnceAndIndependentRouteProducts()
    {
        var graph = Graph(0, 1, 2);
        Add(graph, 0, 0, 1, 1, 1, 1, risk: 0.2, reliability: 0.5);
        Add(graph, 1, 1, 2, 1, 1, 1, risk: 0.3, reliability: 0.5);
        var result = ConstrainedRouter.FindRoutes(graph, Request(shipReliability: 0.5, minReliability: 0.125), new RouteObjective());
        var route = Assert.Single(result.Routes);
        Assert.Equal(0.125, route.Totals.Reliability);
        Assert.Equal(0.5, route.Totals.RiskExposure);
        Assert.Empty(ConstrainedRouter.FindRoutes(graph, Request(shipReliability: 0.5, minReliability: Math.BitIncrement(0.125)), new RouteObjective()).Routes);
    }

    [Fact]
    public void SpeedBoundsNormalTravelAndWormholesKeepNominalTime()
    {
        var graph = Graph(0, 2);
        graph.AddRoute(new Route(0, 0, 2, new(10, 1, 0, 0, 5, 1)));
        Assert.Empty(ConstrainedRouter.FindRoutes(graph, Request(speed: 2, deadline: 4), new RouteObjective()).Routes);
        var slow = Assert.Single(ConstrainedRouter.FindRoutes(graph, Request(speed: 2, deadline: 5), new RouteObjective()).Routes);
        Assert.Equal(5, slow.Totals.TravelTimeHours);
        graph.AddRoute(new Route(1, 0, 2, new(10, 1, 0, 0, 5, 1), isWormhole: true));
        var wormhole = ConstrainedRouter.FindRoutes(graph, Request(speed: 2, deadline: 4), new RouteObjective());
        Assert.Equal(new[] { 1 }, Assert.Single(wormhole.Routes).RouteIds);
        Assert.Equal(RouteHeuristic.ZeroWormhole, wormhole.Heuristic);
    }

    [Fact]
    public void ShipAndMissionRequirementsAreCheckedBeforeSearch()
    {
        var graph = Graph(0, 1, 2);
        var invalid = new[]
        {
            Request(shipLocation: 1), Request(shipCargo: 4), Request(available: 1), Request(departure: 2, deadline: 1),
            Request(shipReliability: 0), Request(shipReliability: 0.5, minReliability: 0.6),
            Request(required: ShipCapabilities.Medical), Request(state: MissionState.Completed)
        };
        foreach (var request in invalid)
        {
            var result = ConstrainedRouter.FindRoutes(graph, request, new RouteObjective());
            Assert.Equal(RouteSearchConclusion.Infeasible, result.Conclusion);
            Assert.NotNull(result.RequestInfeasibility);
            Assert.Equal(0, result.Statistics.GeneratedLabels);
        }
        var matching = Request(departure: 1, available: 1, required: ShipCapabilities.Medical, capabilities: ShipCapabilities.Medical);
        Assert.Null(ConstrainedRouter.FindRoutes(graph, matching, new RouteObjective()).RequestInfeasibility);
    }

    [Fact]
    public void OriginEqualsDestinationHasNoTravelAndStillChecksShipConstraints()
    {
        var graph = Graph(0);
        var result = ConstrainedRouter.FindRoutes(graph, Request(destination: 0, departure: 1, deadline: 1), new RouteObjective());
        var route = Assert.Single(result.Routes);
        Assert.Empty(route.RouteIds);
        Assert.Equal(new[] { 0 }, route.LocationIds);
        Assert.Equal(1, route.ArrivalHours);
        Assert.Equal(0, route.Totals.Score);
        Assert.Equal(1, result.Statistics.GeneratedLabels);
    }

    [Fact]
    public void GenerationAndExpansionBudgetsAreExplicit()
    {
        var generated = ConstrainedRouter.FindRoutes(Bridge(), Request(), new RouteObjective(), new(maxGeneratedLabels: 1));
        Assert.Equal(RouteSearchConclusion.Inconclusive, generated.Conclusion);
        Assert.True(generated.LimitsReached.HasFlag(RouteSearchLimits.GeneratedLabels));
        Assert.Equal(1, generated.Statistics.GeneratedLabels);
        var expanded = ConstrainedRouter.FindRoutes(Bridge(), Request(), new RouteObjective(), new(maxExpandedLabels: 1));
        Assert.Equal(RouteSearchConclusion.Inconclusive, expanded.Conclusion);
        Assert.True(expanded.LimitsReached.HasFlag(RouteSearchLimits.ExpandedLabels));
        Assert.Equal(1, expanded.Statistics.ExpandedLabels);
    }

    [Fact]
    public void ZeroCostCyclesAreDominatedAndUnprunedSearchIsStillBounded()
    {
        var graph = Graph(0, 1, 2);
        Add(graph, 0, 0, 1, 0, 0, 0);
        Add(graph, 1, 1, 0, 0, 0, 0);
        var pruned = ConstrainedRouter.FindRoutes(graph, Request(), new RouteObjective());
        Assert.Equal(RouteSearchConclusion.Infeasible, pruned.Conclusion);
        Assert.True(pruned.Statistics.DominancePruned > 0);
        var unpruned = ConstrainedRouter.FindRoutes(graph, Request(), new RouteObjective(),
            new(maxLabelsPerVertex: 100, maxGeneratedLabels: 10, useDominance: false));
        Assert.Equal(RouteSearchConclusion.Inconclusive, unpruned.Conclusion);
        Assert.Equal(10, unpruned.Statistics.GeneratedLabels);
    }

    [Fact]
    public void ResultsAreReadOnlyAndNewSearchesReadCurrentRevision()
    {
        var graph = Bridge();
        var original = ConstrainedRouter.FindRoutes(graph, Request(), new RouteObjective());
        Assert.Throws<NotSupportedException>(() => ((IList<FeasibleRoute>)original.Routes).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<int>)original.Routes[0].RouteIds).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<int>)original.Routes[0].LocationIds).Clear());
        graph.SetRouteAvailability(2, false);
        Assert.Equal(RouteSearchConclusion.Infeasible, ConstrainedRouter.FindRoutes(graph, Request(), new RouteObjective()).Conclusion);
        Assert.True(graph.Revision > original.GraphRevision);
        Assert.Single(original.Routes);
    }

    [Fact]
    public void MissingLocationsAndNullArgumentsAreInputErrors()
    {
        Assert.Throws<ArgumentNullException>(() => ConstrainedRouter.FindRoutes(null!, Request(), new RouteObjective()));
        Assert.Throws<ArgumentNullException>(() => ConstrainedRouter.FindRoutes(Graph(0, 2), null!, new RouteObjective()));
        Assert.Throws<ArgumentNullException>(() => ConstrainedRouter.FindRoutes(Graph(0, 2), Request(), null!));
        Assert.Throws<KeyNotFoundException>(() => ConstrainedRouter.FindRoutes(new GalaxyGraph(), Request(), new RouteObjective()));
        Assert.Throws<ArgumentNullException>(() => new ConstrainedRouteRequest(null!, Request().Mission, 0));
        Assert.Throws<ArgumentNullException>(() => new ConstrainedRouteRequest(Request().Ship, null!, 0));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ObjectiveRequestAndScalesRejectInvalidNumbers(double invalid)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(distanceWeight: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(timeWeight: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(fuelWeight: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(riskWeight: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(distanceScale: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(timeScaleHours: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(fuelScale: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(riskScale: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => Request(departure: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => Request(minReliability: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective().Evaluate(invalid, 0, 0, 0));
    }

    [Fact]
    public void ObjectiveNormalizationAndOptionBoundariesAreExplicit()
    {
        var objective = new RouteObjective(1, 2, 3, 4, 10, 20, 30, 2);
        Assert.Equal(10, objective.Evaluate(10, 20, 30, 2));
        Assert.Throws<ArgumentException>(() => new RouteObjective(distanceWeight: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(distanceScale: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(timeScaleHours: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(fuelScale: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteObjective(riskScale: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Request(minReliability: 1.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteSearchOptions(maxLabelsPerVertex: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteSearchOptions(maxGeneratedLabels: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteSearchOptions(maxExpandedLabels: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteSearchOptions(maxRoutes: 0));
        Assert.Throws<OverflowException>(() => new RouteObjective(distanceWeight: double.MaxValue).Evaluate(2, 0, 0, 0));
    }

    internal static GalaxyGraph Bridge()
    {
        var graph = Graph(0, 1, 2);
        Add(graph, 0, 0, 1, 1, 1, 8);
        Add(graph, 1, 0, 1, 2, 2, 1, risk: 0.1, reliability: 0.9);
        Add(graph, 2, 1, 2, 1, 1, 3, risk: 0.1, reliability: 0.9);
        return graph;
    }

    internal static GalaxyGraph Graph(params int[] ids)
    {
        var graph = new GalaxyGraph();
        foreach (var id in ids) graph.AddLocation(new(id, $"Node {id}", LocationKind.Planet, default, 0, 0, 0, 0, []));
        return graph;
    }

    internal static void Add(GalaxyGraph graph, int id, int from, int to, double distance, double time,
        double fuel, double capacity = 10, double risk = 0, double reliability = 1, bool available = true) =>
        graph.AddRoute(new(id, from, to, new(distance, time, fuel, risk, capacity, reliability, available)));

    internal static ConstrainedRouteRequest Request(double fuel = 10, double deadline = 100, double departure = 0,
        double shipCargo = 10, int shipLocation = 0, double available = 0, double shipReliability = 1,
        double minReliability = 0, double speed = 100, int destination = 2,
        ShipCapabilities capabilities = ShipCapabilities.None, ShipCapabilities required = ShipCapabilities.None,
        MissionState state = MissionState.Pending) =>
        new(new Spacecraft(0, "Ship", shipLocation, shipCargo, 100, fuel, speed, available, shipReliability, 1, capabilities),
            new Mission(0, 0, destination, ResourceType.Food, 5, deadline, 1, 1, required, state), departure, minReliability);
}
