using System.Globalization;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Examples;

internal static class SimulationDemonstration
{
    public static int Show(double horizonHours)
    {
        try
        {
            var example = ExampleGalaxy.Create();
            var result = SimulationEngine.Run(new SimulationScenario(example.Graph,
                example.Spacecraft, example.Missions,
                example.Events.Where(item => item.OccursAtHours <= horizonHours), horizonHours));
            Console.WriteLine(FormattableString.Invariant(
                $"Phase 8 deterministic event simulation — horizon {horizonHours:G} hours"));
            Console.WriteLine($"Dynamic events: {result.Statistics.DynamicEventsHandled}; global replans: {result.Statistics.GlobalReplans}; " +
                $"graph revision: {result.Galaxy.Revision}");
            foreach (var checkpoint in result.Checkpoints)
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"  t={checkpoint.AtHours:G}: event {checkpoint.EventId} ({checkpoint.EventType}); planned {checkpoint.AssignedMissions}, unscheduled {checkpoint.UnscheduledMissions}"));
            Console.WriteLine($"Missions: dispatched {result.Statistics.MissionsDispatched}; " +
                $"completed {result.Statistics.MissionsCompleted}; failed {result.Statistics.MissionsFailed}; " +
                $"still in transit {result.Missions.Count(item => item.State == Chronos.Core.Domain.MissionState.InTransit)}");
            Console.WriteLine(FormattableString.Invariant(
                $"Resource shortage {result.Statistics.ResourceShortageUnits:G6} units; waste {result.Statistics.ResourceWasteUnits:G6} units"));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Score {result.Score.Total:F2}/100 (population {result.Score.PopulationSurvival:P1}, resource security {result.Score.ResourceSecurity:P1}, mission completion {result.Score.MissionCompletion:P1}, reliability {result.Score.Reliability:P1})"));
            Console.WriteLine(FormattableString.Invariant(
                $"Elapsed {result.Statistics.Elapsed.TotalMilliseconds:F3} ms; global replanning {result.Statistics.ReplanningElapsed.TotalMilliseconds:F3} ms"));
            Console.WriteLine("Scoring is a normalized illustrative policy; this run is a deterministic fixture, not a benchmark.");
            return 0;
        }
        catch (OverflowException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 3;
        }
        catch (InvalidOperationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 4;
        }
    }

    public static bool TryHorizon(string text, out double hours) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out hours) &&
        double.IsFinite(hours) && hours >= 0;
}
