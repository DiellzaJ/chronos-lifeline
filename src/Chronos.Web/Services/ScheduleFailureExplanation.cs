using Chronos.Algorithms.Scheduling;

namespace Chronos.Web.Services;

public static class ScheduleFailureExplanation
{
    public static string Describe(MissionScheduleFailure reason) => reason switch
    {
        MissionScheduleFailure.MissingSourceInventory => "The origin has no modeled inventory for this cargo resource.",
        MissionScheduleFailure.MissingDestinationInventory => "The destination has no modeled inventory for this cargo resource.",
        MissionScheduleFailure.SourceUnavailable => "The source inventory is marked unavailable.",
        MissionScheduleFailure.DestinationUnavailable => "The destination inventory is marked unavailable.",
        MissionScheduleFailure.InsufficientSourceStock => "The current source stock cannot cover the mission cargo after existing reservations.",
        MissionScheduleFailure.InsufficientDestinationStorage => "The destination has insufficient free storage after existing reservations.",
        MissionScheduleFailure.NoCapableShip => "No spacecraft matched the mission's required capability flags.",
        MissionScheduleFailure.SearchInconclusive => "The bounded route search reached a configured limit; absence of an assignment is inconclusive.",
        MissionScheduleFailure.NoFeasibleRoute => "No assignment was found. The scheduler groups route availability, ship cargo/fuel, route capacity, timing/deadline, and reliability checks here; it does not identify a single failing constraint.",
        _ => "This mission is not currently awaiting execution."
    };
}
