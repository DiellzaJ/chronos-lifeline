using System.Globalization;
using Chronos.Algorithms.Allocation;
using Chronos.Algorithms.Forecasting;
using Chronos.Core.Domain;
using Chronos.Core.Examples;

internal static class AllocationDemonstration
{
    public static int Show(ResourceType resource, double horizon, double quantum)
    {
        try
        {
            var galaxy = ExampleGalaxy.Create();
            var policy = new AllocationPolicy(new ForecastPolicy(horizon), quantum,
                distanceTicksPerUnit: 1, riskTicksPerUnit: 10, shortagePenaltyPerQuantum: 100);
            var network = AllocationNetworkBuilder.Build(galaxy.Graph, resource, policy);
            var plan = ResourceAllocator.Allocate(network);
            var statistics = network.Statistics;
            Console.WriteLine(FormattableString.Invariant($"Resource allocation proposal — {resource}; snapshot 0 hours; horizon {horizon:G17}; quantity quantum {quantum:G17}"));
            Console.WriteLine("Linear allocation costs: distance price 1, risk exposure price 10; shortage penalty 100 ticks/quantum times inventory importance.");
            Console.WriteLine($"Modeled inventories: {statistics.ModeledInventories}; candidate/eligible/retained routes: " +
                $"{statistics.CandidateRoutes}/{statistics.EligibleRoutes}/{statistics.RetainedRoutes}; " +
                $"flow vertices/arcs: {network.FlowProblem.VertexCount}/{network.FlowProblem.Arcs.Count}; restricted candidates: {network.CandidateSetRestricted}");
            Console.WriteLine($"Optimization: {plan.Flow.Termination}; complete: {plan.OptimizationCompleted}; " +
                $"all modeled demand supplied: {plan.AllDemandSatisfied}; graph revision: {network.GraphRevision}");
            foreach (var export in plan.Exports)
                Console.WriteLine(FormattableString.Invariant($"Source {export.LocationId}: proposed export {export.Quantity:G17} ({export.Units} quanta); remaining stock {export.RemainingStock:G17}"));
            foreach (var receipt in plan.Receipts)
                Console.WriteLine(FormattableString.Invariant($"Destination {receipt.LocationId}: required {receipt.RequiredQuantity:G17}; proposed receipt {receipt.ReceivedUnits} quanta; unmet quantity {receipt.UnmetQuantity:G17}; unrepresented {receipt.UnrepresentedQuantity:G17}; unoptimized {receipt.UnoptimizedUnits} quanta; resulting stock {receipt.ResultingStock:G17}"));
            foreach (var route in plan.RouteFlows)
                Console.WriteLine(FormattableString.Invariant($"Route {route.RouteId} ({route.OriginId}->{route.DestinationId}): {route.Quantity:G17} units ({route.Units} quanta)"));
            Console.WriteLine($"Cost ticks: transport/risk {plan.TransportationCostTicks}; shortage {plan.ShortageCostTicks}; total {plan.TotalCostTicks}");
            var s = plan.Flow.Statistics;
            Console.WriteLine($"SSP augmentations: {s.Augmentations}; searches: {s.ShortestPathSearches}; " +
                $"settled nodes: {s.NodesSettled}; residual entries examined: {s.ResidualEdgesExamined}; reverse arcs used: {s.ReverseArcsUsed}");
            Console.WriteLine("Proposal requires fleet scheduling and fresh-state validation. No stock, route reservations or spacecraft assignments were changed.");
            return plan.OptimizationCompleted ? 0 : 4;
        }
        catch (OverflowException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 3;
        }
    }

    public static bool TryResource(string text, out ResourceType resource)
    {
        ResourceType? parsed = text switch
        {
            "food" => ResourceType.Food,
            "water" => ResourceType.Water,
            "energy" => ResourceType.Energy,
            "fuel" => ResourceType.Fuel,
            "medicine" => ResourceType.Medicine,
            "rare-minerals" => ResourceType.RareMinerals,
            "construction-materials" => ResourceType.ConstructionMaterials,
            _ => null
        };
        resource = parsed.GetValueOrDefault();
        return parsed.HasValue;
    }

    public static bool TryQuantity(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value) && value >= 0;
}
