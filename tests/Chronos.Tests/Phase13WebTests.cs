using Chronos.Algorithms.Simulation;
using Chronos.Evaluation.Planning;
using Chronos.Evaluation.Scenarios;
using Chronos.Pulse;
using Chronos.Web.Services;
using Chronos.Core.Domain;

namespace Chronos.Tests;

public sealed class Phase13WebTests
{
    [Fact]
    public void AutonomousRescueDemoRepairsTheScheduledMissionBeforeDispatch()
    {
        var session = new ScenarioSession();
        var service = new ChronosWebService(session);
        var scenario = session.Examples["autonomous-rescue"];

        var result = service.RunAutonomous(scenario,
            AutonomousOperationsOptions.ForHorizon(scenario.HorizonHours),
            new PulseSimulationReplanningStrategy());

        Assert.Contains(new ForecastKey(3, ResourceType.Food), result.CriticalShortages);
        var proposal = Assert.Single(result.SupplyMissions);
        Assert.Equal(MissionState.Completed, result.Simulation.Missions.Single().State);
        Assert.Equal(new[] { 13, 11 }, result.Simulation.ReplanningDiagnostics
            .Single(item => item.EventType == nameof(RouteChangedEvent))
            .Assignments.Single().DeliveryRouteIds);
        var routeClosure = result.Simulation.ReplanningDiagnostics
            .Single(item => item.EventType == nameof(RouteChangedEvent));
        Assert.True(routeClosure.UsedLocalizedRepair);
        Assert.False(routeClosure.UsedFullReplan);
        Assert.Null(routeClosure.FallbackReason);
        Assert.Equal(1, result.Simulation.ReplanningSummary.Fallbacks); // initial plan has no prior plan to repair
        Assert.Equal(0, result.Simulation.Statistics.ResourceShortageUnits);
        Assert.Equal(proposal.Mission.Id, result.Simulation.Missions.Single().Id);
        Assert.False(result.Simulation.Galaxy.GetRoute(10).Metrics.IsAvailable);
    }

    [Fact]
    public void AutonomousStrategyPreferenceIsValidatedAndScopedToOneSession()
    {
        var first = new ScenarioSession();
        var second = new ScenarioSession();

        first.SetAutonomousStrategy("pulse-fallback");

        Assert.Equal("pulse-fallback", first.AutonomousStrategy);
        Assert.Equal("global-baseline", second.AutonomousStrategy);
        Assert.Throws<ArgumentException>(() => first.SetAutonomousStrategy("unknown"));
        Assert.Equal(0, first.Revision);
    }
}
