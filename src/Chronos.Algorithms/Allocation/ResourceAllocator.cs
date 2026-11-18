using Chronos.Algorithms.Flow;

namespace Chronos.Algorithms.Allocation;

public readonly record struct ResourceExport(int LocationId, long Units, double Quantity, double RemainingStock);
public readonly record struct ResourceReceipt(int LocationId, long RequestedUnits, long ReceivedUnits,
    long UnmetUnits, long UnoptimizedUnits, double RequiredQuantity, double UnmetQuantity,
    double UnrepresentedQuantity, double ResultingStock);
public readonly record struct ResourceRouteFlow(int RouteId, int OriginId, int DestinationId, long Units, double Quantity);

public sealed class ResourceAllocationPlan
{
    public AllocationNetwork Network { get; }
    public MinCostFlowResult Flow { get; }
    public bool OptimizationCompleted => Flow.IsComplete;
    public bool RequiresFleetScheduling => true;
    public IReadOnlyList<ResourceExport> Exports { get; }
    public IReadOnlyList<ResourceReceipt> Receipts { get; }
    public IReadOnlyList<ResourceRouteFlow> RouteFlows { get; }
    public long TotalExportedUnits { get; }
    public long TransportationCostTicks { get; }
    public long ShortageCostTicks { get; }
    public long TotalCostTicks => checked(TransportationCostTicks + ShortageCostTicks);
    public bool AllDemandSatisfied => Receipts.All(receipt => receipt.UnmetQuantity == 0);

    internal ResourceAllocationPlan(AllocationNetwork network, MinCostFlowResult flow, List<ResourceExport> exports,
        List<ResourceReceipt> receipts, List<ResourceRouteFlow> routes, long exported, long transportCost, long shortageCost)
    {
        Network = network;
        Flow = flow;
        Exports = exports.AsReadOnly();
        Receipts = receipts.AsReadOnly();
        RouteFlows = routes.AsReadOnly();
        TotalExportedUnits = exported;
        TransportationCostTicks = transportCost;
        ShortageCostTicks = shortageCost;
    }
}

public static class ResourceAllocator
{
    public static ResourceAllocationPlan Allocate(AllocationNetwork network)
    {
        ArgumentNullException.ThrowIfNull(network);
        var flow = MinCostFlowSolver.Solve(network.FlowProblem, network.SourceVertex, network.SinkVertex,
            network.RequiredUnits, network.Policy.MaxAugmentations);
        var quantum = network.Policy.QuantityQuantum;
        var exports = new List<ResourceExport>();
        var receipts = new List<ResourceReceipt>();
        var routes = new List<ResourceRouteFlow>();
        var balance = new Dictionary<int, long>();
        long exported = 0, received = 0, transportCost = 0, shortageCost = 0, completionPenalty = 0;
        foreach (var route in network.Routes)
        {
            var units = flow.ArcFlows[route.ArcIndex];
            if (units == 0) continue;
            var quantity = AllocationArithmetic.Quantity(units, quantum);
            if (units > route.CapacityUnits || quantity > route.Route.Metrics.MaximumCapacity)
                throw new InvalidOperationException("Route capacity conservation failed.");
            routes.Add(new(route.Route.Id, route.Route.OriginId, route.Route.DestinationId, units, quantity));
            Change(route.Route.OriginId, -units);
            Change(route.Route.DestinationId, units);
            transportCost = checked(transportCost + checked(units * route.UnitCostTicks));
        }
        foreach (var supply in network.Supplies)
        {
            var units = supply.SupplyArcIndex < 0 ? 0 : flow.ArcFlows[supply.SupplyArcIndex];
            var quantity = AllocationArithmetic.Quantity(units, quantum);
            var remaining = supply.Inventory.Stock - quantity;
            if (units > supply.ExportableUnits || quantity > supply.ExportableQuantity || remaining < 0)
                throw new InvalidOperationException("Source stock conservation failed.");
            exports.Add(new(supply.LocationId, units, quantity, remaining));
            exported = checked(exported + units);
            Change(supply.LocationId, units);
        }
        foreach (var demand in network.Demands)
        {
            var units = demand.ReceiptArcIndex < 0 ? 0 : flow.ArcFlows[demand.ReceiptArcIndex];
            var quantity = AllocationArithmetic.Quantity(units, quantum);
            var inventory = demand.Forecast.Inventory;
            var resultingStock = inventory.Stock + quantity;
            var unmet = demand.RequestedUnits - units;
            var unoptimized = demand.RequestedUnits - flow.ArcFlows[demand.SinkArcIndex];
            var unmetQuantity = demand.RequiredQuantity - quantity;
            if (units > demand.ReceiptCapacityUnits || unmet < 0 || unmetQuantity < 0 || resultingStock > inventory.StorageCapacity)
                throw new InvalidOperationException("Demand/storage conservation failed.");
            receipts.Add(new(demand.LocationId, demand.RequestedUnits, units, unmet, unoptimized, demand.RequiredQuantity,
                unmetQuantity, demand.RequiredQuantity - AllocationArithmetic.Quantity(demand.RequestedUnits, quantum), resultingStock));
            shortageCost = checked(shortageCost + checked(unmet * demand.PenaltyPerQuantum));
            completionPenalty = checked(completionPenalty + checked(unoptimized * demand.PenaltyPerQuantum));
            received = checked(received + units);
            Change(demand.LocationId, -units);
        }
        if (exported != received || balance.Values.Any(value => value != 0) ||
            checked(transportCost + shortageCost) != checked(flow.TotalCost + completionPenalty))
            throw new InvalidOperationException("Allocation flow/cost conservation failed.");
        return new ResourceAllocationPlan(network, flow, exports, receipts, routes, exported, transportCost, shortageCost);

        void Change(int location, long delta) => balance[location] = checked(balance.GetValueOrDefault(location) + delta);
    }
}
