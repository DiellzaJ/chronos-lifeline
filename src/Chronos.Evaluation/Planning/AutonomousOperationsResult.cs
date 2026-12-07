using Chronos.Algorithms.Allocation;
using Chronos.Algorithms.Forecasting;
using Chronos.Algorithms.Infrastructure;
using Chronos.Algorithms.Scheduling;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;

namespace Chronos.Evaluation.Planning;

public readonly record struct ForecastKey(int LocationId, ResourceType Resource);

public sealed record SupplyMissionProvenance(string ScenarioName, long GraphRevision, ResourceType Resource,
    int SourceLocationId, int DestinationLocationId, double AllocatedQuantity,
    IReadOnlyList<int> ProposedRouteIds, double? ForecastStockoutAtHours,
    double? DeliveryDeadlineHours);

public sealed record GeneratedSupplyMission(Mission Mission, SupplyMissionProvenance Provenance);

public enum SupplyMissionProposalIssue
{
    SameLocationAllocation,
    QuantityBelowMissionQuantum,
    MissionLimitReached,
    UnmatchedFlow
}

public readonly record struct UnconvertedAllocation(ResourceType Resource, int SourceLocationId,
    int DestinationLocationId, double Quantity, SupplyMissionProposalIssue Issue, string Explanation);

public sealed class AutonomousOperationsResult
{
    public string ScenarioName { get; }
    public int? Seed { get; }
    public long ScenarioRevision { get; }
    public double PlanningHorizonHours { get; }
    public IReadOnlyDictionary<ForecastKey, ResourceForecast> Forecasts { get; }
    public IReadOnlyList<ForecastKey> CriticalShortages { get; }
    public IReadOnlyList<ResourceAllocationPlan> Allocations { get; }
    public IReadOnlyList<GeneratedSupplyMission> SupplyMissions { get; }
    public IReadOnlyList<UnconvertedAllocation> UnconvertedAllocations { get; }
    public MissionSchedulingReport Scheduling { get; }
    public InfrastructurePlanningReport InfrastructureRecommendations { get; }
    public SimulationResult Simulation { get; }

    internal AutonomousOperationsResult(string scenarioName, int? seed, long revision, double horizon,
        Dictionary<ForecastKey, ResourceForecast> forecasts, List<ForecastKey> shortages,
        List<ResourceAllocationPlan> allocations, List<GeneratedSupplyMission> supplyMissions,
        List<UnconvertedAllocation> unconverted, MissionSchedulingReport scheduling,
        InfrastructurePlanningReport infrastructure, SimulationResult simulation)
    {
        ScenarioName = scenarioName;
        Seed = seed;
        ScenarioRevision = revision;
        PlanningHorizonHours = horizon;
        Forecasts = new System.Collections.ObjectModel.ReadOnlyDictionary<ForecastKey, ResourceForecast>(forecasts);
        CriticalShortages = shortages.AsReadOnly();
        Allocations = allocations.AsReadOnly();
        SupplyMissions = supplyMissions.AsReadOnly();
        UnconvertedAllocations = unconverted.AsReadOnly();
        Scheduling = scheduling;
        InfrastructureRecommendations = infrastructure;
        Simulation = simulation;
    }

    public IReadOnlyList<UnscheduledMission> UnscheduledGeneratedMissions =>
        Scheduling.Improved.Unscheduled.Where(item => SupplyMissions.Any(proposal => proposal.Mission.Id == item.Mission.Id)).ToArray();
}
