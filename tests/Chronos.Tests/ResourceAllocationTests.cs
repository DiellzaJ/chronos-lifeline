using Chronos.Algorithms.Allocation;
using Chronos.Algorithms.Flow;
using Chronos.Algorithms.Forecasting;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class ResourceAllocationTests
{
    [Fact]
    public void ScarcityPrioritizesHigherPenaltyDemandAndPreservesStock()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 3, 10);
        Location(graph, 1, 0, 10, consumption: 3);
        Location(graph, 2, 0, 10, consumption: 3, importance: 2);
        Route(graph, 0, 0, 1, 1, 10);
        Route(graph, 1, 0, 2, 2, 10);
        var network = AllocationNetworkBuilder.Build(graph, ResourceType.Food, Policy(penalty: 10));
        var plan = ResourceAllocator.Allocate(network);
        Assert.True(plan.OptimizationCompleted);
        Assert.False(plan.AllDemandSatisfied);
        Assert.Equal(3, plan.TotalExportedUnits);
        Assert.Equal(3, plan.Receipts.Single(receipt => receipt.LocationId == 2).ReceivedUnits);
        Assert.Equal(0, plan.Receipts.Single(receipt => receipt.LocationId == 1).ReceivedUnits);
        Assert.Equal(6, plan.TransportationCostTicks);
        Assert.Equal(30, plan.ShortageCostTicks);
        Assert.Equal(36, plan.TotalCostTicks);
        Assert.Equal(3, graph.GetLocation(0).Resources[ResourceType.Food].Stock);
        Assert.True(plan.RequiresFleetScheduling);
    }

    [Fact]
    public void ASharedBridgeLimitsAggregateFlowAcrossCompetingDemands()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 10, 10);
        Location(graph, 1, 0, 0);
        Location(graph, 2, 0, 10, consumption: 4);
        Location(graph, 3, 0, 10, consumption: 4);
        Route(graph, 0, 0, 1, 1, 3);
        Route(graph, 1, 1, 2, 1, 10);
        Route(graph, 2, 1, 3, 1, 10);
        var plan = Allocate(graph);
        Assert.Equal(3, plan.TotalExportedUnits);
        Assert.Equal(3, plan.RouteFlows.Single(route => route.RouteId == 0).Units);
        Assert.Equal(5, plan.Receipts.Sum(receipt => receipt.UnmetUnits));
        Assert.Equal(6, plan.TransportationCostTicks);
        Assert.Equal(3, plan.Receipts.Sum(receipt => receipt.ReceivedUnits));
    }

    [Fact]
    public void StorageLimitsReceiptsEvenWhenHorizonNeedExceedsHeadroom()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 20, 20);
        Location(graph, 1, 8, 10, consumption: 15);
        Route(graph, 0, 0, 1, 1, 20);
        var plan = Allocate(graph);
        var receipt = Assert.Single(plan.Receipts);
        Assert.Equal(7, receipt.RequestedUnits);
        Assert.Equal(2, receipt.ReceivedUnits);
        Assert.Equal(5, receipt.UnmetUnits);
        Assert.Equal(10, receipt.ResultingStock);
        Assert.Equal(18, Assert.Single(plan.Exports).RemainingStock);
    }

    [Fact]
    public void ForecastReservesAreProtectedAndFutureProductionIsNotExported()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 10, 20, consumption: 1);
        Location(graph, 1, 0, 20, consumption: 2);
        Route(graph, 0, 0, 1, 1, 20);
        var network = AllocationNetworkBuilder.Build(graph, ResourceType.Food, Policy(horizon: 4, safety: 2));
        var plan = ResourceAllocator.Allocate(network);
        Assert.Equal(4, plan.TotalExportedUnits);
        Assert.Equal(6, Assert.Single(plan.Exports).RemainingStock);
        var futureOnly = new GalaxyGraph();
        Location(futureOnly, 0, 0, 100, production: 10);
        Location(futureOnly, 1, 0, 100, consumption: 2);
        Route(futureOnly, 0, 0, 1, 1, 100);
        Assert.Equal(0, Allocate(futureOnly).TotalExportedUnits);
    }

    [Fact]
    public void ExpensiveTransportMayBeDeclinedInFavorOfExplicitPenalty()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 3, 10);
        Location(graph, 1, 0, 10, consumption: 3);
        Route(graph, 0, 0, 1, 5, 10);
        var plan = Allocate(graph, Policy(penalty: 3));
        Assert.Equal(0, plan.TotalExportedUnits);
        Assert.Equal(9, plan.ShortageCostTicks);
        Assert.True(plan.OptimizationCompleted);
        Assert.False(plan.AllDemandSatisfied);
    }

    [Fact]
    public void RiskPricesAndZeroShortagePenaltyHaveExplicitEffects()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 1, 10);
        Location(graph, 1, 0, 10, consumption: 1);
        graph.AddRoute(new(0, 0, 1, new(0, 1, 1, 0.5, 10, 1)));
        graph.AddRoute(new(1, 0, 1, new(1, 1, 1, 0, 10, 1)));
        var policy = new AllocationPolicy(new(1), riskTicksPerUnit: 10);
        var plan = Allocate(graph, policy);
        Assert.Equal(1, Assert.Single(plan.RouteFlows).RouteId);
        Assert.Equal(1, plan.TotalCostTicks);
        var freeShortage = Allocate(graph, new AllocationPolicy(new(1), riskTicksPerUnit: 10, shortagePenaltyPerQuantum: 0));
        Assert.Equal(0, freeShortage.TotalExportedUnits);
        Assert.Equal(0, freeShortage.TotalCostTicks);
        Assert.False(freeShortage.AllDemandSatisfied);
    }

    [Fact]
    public void BlockedAndUnavailableResourcesCannotInventDelivery()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 10, 20, available: false);
        Location(graph, 1, 0, 20, consumption: 5);
        Route(graph, 0, 0, 1, 0, 10);
        Assert.Equal(0, Allocate(graph).TotalExportedUnits);
        var blocked = new GalaxyGraph();
        Location(blocked, 0, 10, 20);
        Location(blocked, 1, 0, 20, consumption: 5);
        Route(blocked, 0, 0, 1, 0, 10, available: false);
        Assert.Equal(0, Allocate(blocked).TotalExportedUnits);
        blocked.SetRouteAvailability(0, true);
        blocked.UpdateRouteMetrics(0, new(0, 1, 1, 0, 10, 0));
        Assert.Equal(0, Allocate(blocked).TotalExportedUnits);
        var inaccessibleDestination = new GalaxyGraph();
        Location(inaccessibleDestination, 0, 10, 20);
        Location(inaccessibleDestination, 1, 5, 20, consumption: 5, available: false);
        Route(inaccessibleDestination, 0, 0, 1, 0, 10);
        var receipt = Assert.Single(Allocate(inaccessibleDestination).Receipts);
        Assert.Equal(0, receipt.ReceivedUnits);
        Assert.Equal(5, receipt.ResultingStock);
    }

    [Fact]
    public void ReductionRemovesDeadCorridorsAndRestrictionsRemainExplicit()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 5, 10);
        Location(graph, 1, 0, 10, consumption: 5);
        Location(graph, int.MaxValue, 0, 0);
        Route(graph, 0, 0, 1, 1, 10);
        Route(graph, 1, 0, int.MaxValue, 0, 10);
        var full = AllocationNetworkBuilder.Build(graph, ResourceType.Food, Policy());
        Assert.Equal(2, full.Statistics.CandidateRoutes);
        Assert.Equal(1, full.Statistics.RetainedRoutes);
        Assert.Equal(2, full.Statistics.RetainedGalaxyVertices);
        Assert.False(full.CandidateSetRestricted);
        var restricted = AllocationNetworkBuilder.Build(graph, ResourceType.Food, Policy(), candidateRouteIds: [1]);
        Assert.True(restricted.CandidateSetRestricted);
        Assert.Equal(0, ResourceAllocator.Allocate(restricted).TotalExportedUnits);
        Assert.Throws<ArgumentException>(() => AllocationNetworkBuilder.Build(graph, ResourceType.Food, Policy(), candidateRouteIds: [0, 0]));
        Assert.Throws<KeyNotFoundException>(() => AllocationNetworkBuilder.Build(graph, ResourceType.Food, Policy(), candidateRouteIds: [99]));
        Assert.Throws<ArgumentOutOfRangeException>(() => AllocationNetworkBuilder.Build(graph, ResourceType.Food, Policy(), candidateRouteIds: [-1]));
    }

    [Fact]
    public void FractionalQuantaReportUnrepresentedAndUnmetQuantities()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 1.2, 2);
        Location(graph, 1, 0, 2, consumption: 1.1);
        Route(graph, 0, 0, 1, 1, 0.8);
        var plan = Allocate(graph, Policy(quantum: 0.25));
        Assert.Equal(3, plan.TotalExportedUnits);
        Assert.Equal(0.75, Assert.Single(plan.RouteFlows).Quantity);
        var receipt = Assert.Single(plan.Receipts);
        Assert.Equal(4, receipt.RequestedUnits);
        Assert.InRange(receipt.UnrepresentedQuantity, 0.099, 0.101);
        Assert.InRange(receipt.UnmetQuantity, 0.349, 0.351);
        Assert.False(plan.AllDemandSatisfied);
        Assert.True(plan.OptimizationCompleted);
        Assert.Equal(103, plan.TotalCostTicks);
    }

    [Fact]
    public void SubQuantumDemandAndBoundaryStockAreNotRoundedAwayOrUp()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, Math.BitDecrement(1), 2);
        Location(graph, 1, 0, 2, consumption: 0.5);
        Route(graph, 0, 0, 1, 0, 10);
        var plan = Allocate(graph);
        Assert.Equal(0, plan.TotalExportedUnits);
        Assert.Equal(0.5, Assert.Single(plan.Receipts).UnmetQuantity);
        Assert.False(plan.AllDemandSatisfied);
        Assert.Equal(0, plan.Network.RequiredUnits);
    }

    [Fact]
    public void PartialOptimizationReturnsConservedProposalAndPenalizesAllUnservedDemand()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 1, 10);
        Location(graph, 1, 0, 10, consumption: 1);
        Location(graph, 2, 0, 10, consumption: 1);
        Route(graph, 0, 0, 1, 1, 1);
        Route(graph, 1, 0, 2, 2, 1);
        var plan = Allocate(graph, Policy(maxAugmentations: 1));
        Assert.False(plan.OptimizationCompleted);
        Assert.Equal(FlowTermination.AugmentationLimit, plan.Flow.Termination);
        Assert.Equal(1, plan.TotalExportedUnits);
        Assert.Equal(1, plan.Receipts.Sum(receipt => receipt.UnoptimizedUnits));
        Assert.Equal(101, plan.TotalCostTicks);
    }

    [Fact]
    public void EmptyZeroDemandAndResourceTypesRemainIndependent()
    {
        var empty = Allocate(new GalaxyGraph());
        Assert.True(empty.OptimizationCompleted);
        Assert.True(empty.AllDemandSatisfied);
        Assert.Empty(empty.RouteFlows);
        var graph = new GalaxyGraph();
        Location(graph, 0, 5, 10);
        var water = ResourceAllocator.Allocate(AllocationNetworkBuilder.Build(graph, ResourceType.Water, Policy()));
        Assert.Equal(0, water.Network.Statistics.ModeledInventories);
        Assert.Empty(water.Exports);
    }

    [Fact]
    public void SnapshotResultsAndCollectionsAreImmutable()
    {
        var graph = new GalaxyGraph();
        Location(graph, 0, 5, 10);
        Location(graph, 1, 0, 10, consumption: 5);
        Route(graph, 0, 0, 1, 1, 10);
        var old = AllocationNetworkBuilder.Build(graph, ResourceType.Food, Policy());
        graph.SetRouteAvailability(0, false);
        var oldPlan = ResourceAllocator.Allocate(old);
        Assert.Equal(5, oldPlan.TotalExportedUnits);
        Assert.True(old.GraphRevision < graph.Revision);
        Assert.Equal(0, Allocate(graph).TotalExportedUnits);
        Assert.Throws<NotSupportedException>(() => ((IList<ResourceExport>)oldPlan.Exports).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<ResourceReceipt>)oldPlan.Receipts).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<AllocationRoute>)old.Routes).Clear());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void InvalidNumericPoliciesAndObservationTimesAreRejected(double invalid)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AllocationPolicy(new(1), quantityQuantum: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AllocationPolicy(new(1), distanceTicksPerUnit: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AllocationPolicy(new(1), riskTicksPerUnit: invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => AllocationNetworkBuilder.Build(new(), ResourceType.Food, Policy(), invalid));
    }

    [Fact]
    public void InvalidInputsAndNumericOverflowFailExplicitly()
    {
        Assert.Throws<ArgumentNullException>(() => new AllocationPolicy(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AllocationPolicy(new(1), quantityQuantum: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AllocationPolicy(new(1), shortagePenaltyPerQuantum: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AllocationPolicy(new(1), maxAugmentations: 0));
        Assert.Throws<ArgumentNullException>(() => AllocationNetworkBuilder.Build(null!, ResourceType.Food, Policy()));
        Assert.Throws<ArgumentNullException>(() => AllocationNetworkBuilder.Build(new(), ResourceType.Food, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => AllocationNetworkBuilder.Build(new(), (ResourceType)99, Policy()));
        Assert.Throws<ArgumentNullException>(() => ResourceAllocator.Allocate(null!));
        var graph = new GalaxyGraph();
        Location(graph, 0, 1, 10);
        Assert.Throws<OverflowException>(() => AllocationNetworkBuilder.Build(graph, ResourceType.Food, Policy(quantum: double.Epsilon)));
    }

    internal static AllocationPolicy Policy(double horizon = 1, double safety = 0, double quantum = 1, long penalty = 100,
        int maxAugmentations = 100000) => new(new ForecastPolicy(horizon, safetyStock: safety), quantum,
            shortagePenaltyPerQuantum: penalty, maxAugmentations: maxAugmentations);
    internal static ResourceAllocationPlan Allocate(GalaxyGraph graph, AllocationPolicy? policy = null) =>
        ResourceAllocator.Allocate(AllocationNetworkBuilder.Build(graph, ResourceType.Food, policy ?? Policy()));
    internal static void Location(GalaxyGraph graph, int id, double stock, double capacity, double production = 0,
        double consumption = 0, double importance = 1, bool available = true) =>
        graph.AddLocation(new(id, $"Location {id}", LocationKind.Planet, default, 10, 0, 0, 1,
            [new(ResourceType.Food, stock, capacity, production, consumption, importance, available)]));
    internal static void Route(GalaxyGraph graph, int id, int from, int to, double cost, double capacity, bool available = true) =>
        graph.AddRoute(new(id, from, to, new(cost, 1, 1, 0, capacity, 1, available)));
}
