using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Simulation;

public readonly record struct SimulationScore(double Total, double PopulationSurvival,
    double ResourceSecurity, double MissionCompletion, double Reliability);

/// <summary>Totals for cargo missions that actually dispatched. Units follow the route metrics and ship cost model.</summary>
public readonly record struct SimulationTransportTotals(double Distance, double TravelTimeHours,
    double Fuel, double RiskExposure, double OperatingCostCredits);

public readonly record struct SimulationStatistics(int DynamicEventsHandled, int GlobalReplans,
    int MissionsDispatched, int MissionsCompleted, int MissionsFailed, int UnsupportedPositioningAssignments,
    double ResourceShortageUnits, double ResourceWasteUnits, TimeSpan Elapsed, TimeSpan ReplanningElapsed);

public readonly record struct SimulationCheckpoint(int EventId, string EventType, double AtHours,
    int AssignedMissions, int UnscheduledMissions, long GraphRevision, TimeSpan ReplanElapsed);

public sealed class SimulationResult
{
    public GalaxyGraph Galaxy { get; }
    public IReadOnlyList<Spacecraft> AvailableSpacecraft { get; }
    public IReadOnlyList<Mission> Missions { get; }
    public IReadOnlyList<SimulationCheckpoint> Checkpoints { get; }
    public MissionScheduleResult? FinalPlan { get; }
    public SimulationScore Score { get; }
    public SimulationStatistics Statistics { get; }
    public SimulationReplanningStrategyKind ReplanningStrategy { get; }
    public IReadOnlyList<SimulationReplanningDiagnostic> ReplanningDiagnostics { get; }
    public SimulationReplanningSummary ReplanningSummary { get; }
    public SimulationTransportTotals TransportTotals { get; }

    internal SimulationResult(GalaxyGraph galaxy, IEnumerable<Spacecraft> ships, IEnumerable<Mission> missions,
        IEnumerable<SimulationCheckpoint> checkpoints, MissionScheduleResult? finalPlan, SimulationScore score,
        SimulationStatistics statistics, SimulationReplanningStrategyKind replanningStrategy,
        IEnumerable<SimulationReplanningDiagnostic> replanningDiagnostics,
        SimulationReplanningSummary replanningSummary, SimulationTransportTotals transportTotals)
    {
        Galaxy = galaxy;
        AvailableSpacecraft = Array.AsReadOnly(ships.OrderBy(ship => ship.Id).ToArray());
        Missions = Array.AsReadOnly(missions.OrderBy(mission => mission.Id).ToArray());
        Checkpoints = Array.AsReadOnly(checkpoints.ToArray());
        FinalPlan = finalPlan;
        Score = score;
        Statistics = statistics;
        ReplanningStrategy = replanningStrategy;
        ReplanningDiagnostics = Array.AsReadOnly(replanningDiagnostics.ToArray());
        ReplanningSummary = replanningSummary;
        TransportTotals = transportTotals;
    }
}
