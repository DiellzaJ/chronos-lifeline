using System.Globalization;
using Chronos.Algorithms.Scheduling;
using Chronos.Core.Examples;

internal static class SchedulingDemonstration
{
    public static int Show(int improvementBudget)
    {
        try
        {
            var galaxy = ExampleGalaxy.Create();
            var report = MissionScheduler.Schedule(galaxy.Graph, galaxy.Spacecraft, galaxy.Missions,
                new MissionSchedulingOptions(maxImprovementAttempts: improvementBudget));
            Console.WriteLine($"Phase 6 mission schedule proposal — graph revision {report.Improved.GraphRevision}");
            Console.WriteLine($"First-feasible baseline: {report.FirstFeasibleBaseline.Assignments.Count} scheduled, " +
                $"{report.FirstFeasibleBaseline.Unscheduled.Count} unscheduled, route score {report.FirstFeasibleBaseline.TotalRouteScore.ToString("G17", CultureInfo.InvariantCulture)}");
            Console.WriteLine($"Greedy plus bounded order repair: {report.Improved.Assignments.Count} scheduled, " +
                $"{report.Improved.Unscheduled.Count} unscheduled, utility {report.Improved.TotalMissionUtility.ToString("G17", CultureInfo.InvariantCulture)}, " +
                $"route score {report.Improved.TotalRouteScore.ToString("G17", CultureInfo.InvariantCulture)}; " +
                $"repair attempts/accepted {report.Improved.Statistics.ImprovementAttempts}/{report.Improved.Statistics.AcceptedImprovements}");
            foreach (var assignment in report.Improved.Assignments.OrderBy(item => item.DepartureHours).ThenBy(item => item.SpacecraftId))
            {
                var totalFuel = assignment.DeliveryLeg.Totals.Fuel + (assignment.PositioningLeg?.Totals.Fuel ?? 0);
                Console.WriteLine($"Mission {assignment.Mission.Id} -> ship {assignment.SpacecraftId}: " +
                    $"departure {assignment.DepartureHours.ToString("G17", CultureInfo.InvariantCulture)}h, " +
                    $"arrival {assignment.ArrivalHours.ToString("G17", CultureInfo.InvariantCulture)}h, " +
                    $"fuel {totalFuel.ToString("G17", CultureInfo.InvariantCulture)}, " +
                    $"reliability {assignment.Reliability.ToString("G17", CultureInfo.InvariantCulture)}");
                if (assignment.PositioningLeg is not null)
                    Console.WriteLine($"  Positioning routes: {string.Join(",", assignment.PositioningLeg.RouteIds)}");
                Console.WriteLine($"  Delivery routes: {string.Join(",", assignment.DeliveryLeg.RouteIds)}; " +
                    $"cargo reserved: {assignment.ReservedCargo.ToString("G17", CultureInfo.InvariantCulture)} {assignment.Mission.CargoType}; " +
                    $"route search incomplete: {assignment.RouteSearchIncomplete}");
            }
            foreach (var unscheduled in report.Improved.Unscheduled)
                Console.WriteLine($"Mission {unscheduled.Mission.Id} remains unscheduled: {unscheduled.Reason}");
            var stats = report.Improved.Statistics;
            Console.WriteLine($"Candidates: {stats.ShipCandidates}; route searches: {stats.RouteSearches}; " +
                $"generated route labels: {stats.GeneratedRouteLabels}; elapsed: {stats.Elapsed.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture)} ms");
            Console.WriteLine("This is a schedule proposal. It does not execute missions or mutate galaxy inventories/ships.");
            return 0;
        }
        catch (OverflowException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 3;
        }
    }
}
