using Chronos.Algorithms.Routing;
using Chronos.Core.Domain;
using Chronos.Algorithms.Simulation;
using Chronos.Evaluation.Scenarios;
using Chronos.Evaluation.Planning;
using Chronos.Pulse;

namespace Chronos.Web.Services;

/// <summary>Thin UI orchestration layer; algorithm work remains in existing evaluation adapters.</summary>
public sealed class ChronosWebService(ScenarioSession session)
{
    public ScenarioSession Session { get; } = session;
    public RouteSearchResult Route(ScenarioSnapshot snapshot, int origin, int destination, RouteMetric metric, bool astar = false) =>
        ScenarioExecutionService.Route(snapshot, origin, destination, metric, astar);
    public object Forecast(ScenarioSnapshot s, int location, ResourceType resource, double hours, double lead=0, double buffer=0, double safety=0) => ScenarioExecutionService.Forecast(s, location, resource, hours, lead, buffer, safety);
    public object Allocate(ScenarioSnapshot s, ResourceType resource, double hours) => ScenarioExecutionService.Allocate(s, resource, hours);
    public object Schedule(ScenarioSnapshot s) => ScenarioExecutionService.Schedule(s);
    public object Infrastructure(ScenarioSnapshot s, double budget) => ScenarioExecutionService.Infrastructure(s, budget);
    public object Simulate(ScenarioSnapshot s) => ScenarioExecutionService.Simulate(s);
    public AutonomousOperationsResult RunAutonomous(ScenarioSnapshot snapshot,
        AutonomousOperationsOptions options, ISimulationReplanningStrategy strategy,
        CancellationToken cancellationToken = default) =>
        AutonomousOperationsService.Run(snapshot, options, cancellationToken, strategy);
    public PulseRepairResult Pulse(ScenarioSnapshot s, int eventId) => ScenarioExecutionService.PulsePreview(s, eventId);
    public ScenarioSnapshot ParseScenario(string json) => ScenarioJson.Parse(json);
    public string SerializeScenario(ScenarioSnapshot snapshot) => ScenarioJson.SerializeText(snapshot);
}
