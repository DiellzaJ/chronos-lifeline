using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Simulation;

public readonly record struct SimulationScore(double Total, double PopulationSurvival,
    double ResourceSecurity, double MissionCompletion, double Reliability);

/// <summary>Totals for cargo missions that actually dispatched. Units follow the route metrics and ship cost model.</summary>
public readonly record struct SimulationTransportTotals(double Distance, double TravelTimeHours,
    double Fuel, double RiskExposure, double OperatingCostCredits);

/// <summary>A factual record created only after the simulator successfully deducts cargo at dispatch.</summary>
public sealed record SimulationMissionExecution(int MissionId, int SpacecraftId, double DepartureHours,
    double ArrivalHours, IReadOnlyList<int> DispatchedRouteIds, ResourceType CargoType, double CargoAmount,
    MissionState StateAtDispatch, MissionState FinalState, SimulationTransportTotals TransportTotals);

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
    public IReadOnlyList<SimulationMissionExecution> ExecutedMissions { get; }
    public IReadOnlyList<SimulationShortageReassessmentDiagnostic> ShortageReassessments { get; }

    internal SimulationResult(GalaxyGraph galaxy, IEnumerable<Spacecraft> ships, IEnumerable<Mission> missions,
        IEnumerable<SimulationCheckpoint> checkpoints, MissionScheduleResult? finalPlan, SimulationScore score,
        SimulationStatistics statistics, SimulationReplanningStrategyKind replanningStrategy,
        IEnumerable<SimulationReplanningDiagnostic> replanningDiagnostics,
        SimulationReplanningSummary replanningSummary, SimulationTransportTotals transportTotals,
        IEnumerable<SimulationMissionExecution> executedMissions,
        IEnumerable<SimulationShortageReassessmentDiagnostic> shortageReassessments)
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
        ExecutedMissions = Array.AsReadOnly(executedMissions.OrderBy(item => item.DepartureHours)
            .ThenBy(item => item.MissionId).ToArray());
        ShortageReassessments = Array.AsReadOnly(shortageReassessments.ToArray());
    }
}
