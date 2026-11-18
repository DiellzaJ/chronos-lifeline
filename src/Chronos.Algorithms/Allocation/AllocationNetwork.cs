using Chronos.Algorithms.Flow;
using Chronos.Algorithms.Forecasting;
using Chronos.Core.Domain;

namespace Chronos.Algorithms.Allocation;

public readonly record struct SupplyBudget(int LocationId, ResourceInventory Inventory,
    double ExportableQuantity, long ExportableUnits, int SupplyArcIndex);
public readonly record struct DemandBudget(int LocationId, ResourceForecast Forecast,
    double RequiredQuantity, long RequestedUnits, long ReceiptCapacityUnits, long PenaltyPerQuantum,
    int ReceiptArcIndex, int ShortageArcIndex, int SinkArcIndex);
public readonly record struct AllocationRoute(Route Route, long CapacityUnits, long UnitCostTicks, int ArcIndex);
public readonly record struct AllocationNetworkStatistics(int ModeledInventories, int CandidateRoutes,
    int EligibleRoutes, int RetainedRoutes, int RetainedGalaxyVertices);

/// <summary>Immutable reduced flow network for a graph/inventory snapshot. Artificial shortage flow is not resource supply.</summary>
public sealed class AllocationNetwork
{
    public FlowProblem FlowProblem { get; }
    public int SourceVertex => 0;
    public int SinkVertex => 1;
    public long RequiredUnits { get; }
    public ResourceType Resource { get; }
    public AllocationPolicy Policy { get; }
    public double AtHours { get; }
    public long GraphRevision { get; }
    public bool CandidateSetRestricted { get; }
    public IReadOnlyList<SupplyBudget> Supplies { get; }
    public IReadOnlyList<DemandBudget> Demands { get; }
    public IReadOnlyList<AllocationRoute> Routes { get; }
    public AllocationNetworkStatistics Statistics { get; }

    internal AllocationNetwork(FlowProblem problem, long requiredUnits, ResourceType resource, AllocationPolicy policy,
        double atHours, long revision, bool restricted, List<SupplyBudget> supplies, List<DemandBudget> demands,
        List<AllocationRoute> routes, AllocationNetworkStatistics statistics)
    {
        FlowProblem = problem;
        RequiredUnits = requiredUnits;
        Resource = resource;
        Policy = policy;
        AtHours = atHours;
        GraphRevision = revision;
        CandidateSetRestricted = restricted;
        Supplies = supplies.AsReadOnly();
        Demands = demands.AsReadOnly();
        Routes = routes.AsReadOnly();
        Statistics = statistics;
    }
}
