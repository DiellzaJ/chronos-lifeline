using Chronos.Algorithms.Flow;
using Chronos.Algorithms.Forecasting;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Allocation;

public static class AllocationNetworkBuilder
{
    public static AllocationNetwork Build(GalaxyGraph graph, ResourceType resource, AllocationPolicy policy,
        double atHours = 0, IEnumerable<int>? candidateRouteIds = null,
        IReadOnlyDictionary<int, double>? requiredQuantityOverrides = null,
        IReadOnlyDictionary<int, double>? availableSupplyOverrides = null,
        IReadOnlyDictionary<int, double>? reservedStorageOverrides = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(policy);
        if (!Enum.IsDefined(resource)) throw new ArgumentOutOfRangeException(nameof(resource));
        AllocationArithmetic.Nonnegative(atHours, nameof(atHours));
        var revision = graph.Revision;
        var quantum = policy.QuantityQuantum;
        var supplies = new List<SupplyBudget>();
        var demands = new List<DemandBudget>();
        var modeled = 0;
        foreach (var location in graph.Locations.OrderBy(location => location.Id))
        {
            if (!location.Resources.TryGetValue(resource, out var inventory)) continue;
            modeled++;
            var forecast = ResourceForecaster.Forecast(inventory, atHours, policy.Forecast);
            var surplus = availableSupplyOverrides is not null && availableSupplyOverrides.TryGetValue(location.Id, out var supplyOverride)
                ? AllocationArithmetic.Nonnegative(supplyOverride, nameof(availableSupplyOverrides))
                : inventory.IsAvailable ? Math.Max(0,
                    Math.Min(inventory.Stock - policy.Forecast.SafetyStock, forecast.Projection.Stock - policy.Forecast.SafetyStock)) : 0;
            if (surplus > 0)
                supplies.Add(new(location.Id, inventory, surplus, AllocationArithmetic.FloorUnits(surplus, quantum), -1));
            var required = requiredQuantityOverrides is not null && requiredQuantityOverrides.TryGetValue(location.Id, out var requiredOverride)
                ? AllocationArithmetic.Nonnegative(requiredOverride, nameof(requiredQuantityOverrides))
                : AllocationArithmetic.Finite(forecast.Projection.UnmetDemand +
                    Math.Max(0, policy.Forecast.SafetyStock - forecast.Projection.Stock));
            if (required <= 0) continue;
            var requested = AllocationArithmetic.FloorUnits(required, quantum);
            var reserved = reservedStorageOverrides is not null && reservedStorageOverrides.TryGetValue(location.Id, out var reservedOverride)
                ? AllocationArithmetic.Nonnegative(reservedOverride, nameof(reservedStorageOverrides)) : 0;
            var free = inventory.IsAvailable ? Math.Max(0, inventory.StorageCapacity - inventory.Stock - reserved) : 0;
            var receipt = Math.Min(requested, AllocationArithmetic.FloorUnits(free, quantum));
            while (receipt > 0 && inventory.Stock + AllocationArithmetic.Quantity(receipt, quantum) > inventory.StorageCapacity) receipt--;
            var penalty = AllocationArithmetic.CeilCost(policy.ShortagePenaltyPerQuantum * inventory.Importance);
            demands.Add(new(location.Id, forecast, required, requested, receipt, penalty, -1, -1, -1));
        }

        var selected = new HashSet<int>();
        foreach (var id in candidateRouteIds ?? graph.Routes.Select(route => route.Id))
        {
            _ = graph.GetRoute(id);
            if (!selected.Add(id)) throw new ArgumentException("Duplicate candidate route ID.", nameof(candidateRouteIds));
        }
        var eligible = new List<AllocationRoute>();
        var outgoing = new Dictionary<int, List<int>>();
        var incoming = new Dictionary<int, List<int>>();
        foreach (var id in selected.Order())
        {
            var route = graph.GetRoute(id);
            if (!route.Metrics.IsAvailable || route.Metrics.Reliability == 0) continue;
            var capacity = AllocationArithmetic.FloorUnits(route.Metrics.MaximumCapacity, quantum);
            if (capacity == 0) continue;
            var rawCost = AllocationArithmetic.Finite(route.Metrics.Distance * policy.DistanceTicksPerUnit +
                route.Metrics.Risk * policy.RiskTicksPerUnit);
            var cost = AllocationArithmetic.CeilCost(AllocationArithmetic.Finite(rawCost * quantum));
            var index = eligible.Count;
            eligible.Add(new(route, capacity, cost, -1));
            if (!outgoing.TryGetValue(route.OriginId, out var forward)) outgoing.Add(route.OriginId, forward = []);
            if (!incoming.TryGetValue(route.DestinationId, out var backward)) incoming.Add(route.DestinationId, backward = []);
            forward.Add(index);
            backward.Add(index);
        }
        var fromSupply = Reach(supplies.Where(supply => supply.ExportableUnits > 0).Select(supply => supply.LocationId), outgoing, false);
        var toDemand = Reach(demands.Where(demand => demand.ReceiptCapacityUnits > 0).Select(demand => demand.LocationId), incoming, true);
        var ids = fromSupply.Where(toDemand.Contains).Order().ToArray();
        var compact = new Dictionary<int, int>();
        for (var index = 0; index < ids.Length; index++) compact.Add(ids[index], index + 2);
        var arcs = new List<FlowArc>();
        var retained = new List<AllocationRoute>();
        foreach (var route in eligible)
        {
            if (!fromSupply.Contains(route.Route.OriginId) || !toDemand.Contains(route.Route.DestinationId)) continue;
            var index = arcs.Count;
            arcs.Add(new(compact[route.Route.OriginId], compact[route.Route.DestinationId], route.CapacityUnits, route.UnitCostTicks));
            retained.Add(route with { ArcIndex = index });
        }
        for (var index = 0; index < supplies.Count; index++)
        {
            var supply = supplies[index];
            if (!compact.TryGetValue(supply.LocationId, out var vertex) || supply.ExportableUnits == 0) continue;
            supplies[index] = supply with { SupplyArcIndex = arcs.Count };
            arcs.Add(new(0, vertex, supply.ExportableUnits, 0));
        }
        long requiredUnits = 0;
        for (var index = 0; index < demands.Count; index++)
        {
            var demand = demands[index];
            var terminal = checked(2 + ids.Length + index);
            var receiptIndex = -1;
            if (compact.TryGetValue(demand.LocationId, out var vertex))
            {
                receiptIndex = arcs.Count;
                arcs.Add(new(vertex, terminal, demand.ReceiptCapacityUnits, 0));
            }
            var shortageIndex = arcs.Count;
            arcs.Add(new(0, terminal, demand.RequestedUnits, demand.PenaltyPerQuantum));
            var sinkIndex = arcs.Count;
            arcs.Add(new(terminal, 1, demand.RequestedUnits, 0));
            demands[index] = demand with { ReceiptArcIndex = receiptIndex, ShortageArcIndex = shortageIndex, SinkArcIndex = sinkIndex };
            requiredUnits = checked(requiredUnits + demand.RequestedUnits);
        }
        return new AllocationNetwork(new(checked(2 + ids.Length + demands.Count), arcs), requiredUnits, resource, policy,
            atHours, revision, selected.Count < graph.RouteCount, supplies, demands, retained,
            new(modeled, selected.Count, eligible.Count, retained.Count, ids.Length));

        HashSet<int> Reach(IEnumerable<int> roots, Dictionary<int, List<int>> adjacency, bool reverse)
        {
            var seen = new HashSet<int>();
            var queue = new Queue<int>();
            foreach (var root in roots) if (seen.Add(root)) queue.Enqueue(root);
            while (queue.TryDequeue(out var vertex))
            {
                if (!adjacency.TryGetValue(vertex, out var neighbors)) continue;
                foreach (var edgeIndex in neighbors)
                {
                    var edge = eligible[edgeIndex].Route;
                    var next = reverse ? edge.OriginId : edge.DestinationId;
                    if (seen.Add(next)) queue.Enqueue(next);
                }
            }
            return seen;
        }
    }
}
