namespace Chronos.Evaluation.Selection;

public enum RouteSearchChoice { Dijkstra, AStar }
public enum MissionPlanningChoice { FirstFeasible, ImprovedSchedule, PulseLocalizedRepair }

public sealed record StrategyContext(int LocationCount, int RouteCount, int MissionCount,
    int AffectedMissionCount, double UrgencyHours, double Uncertainty, long WorkBudget,
    bool HasPreviousPlan, bool HasDynamicEvent);

public sealed record StrategyRecommendation(RouteSearchChoice RouteSearch,
    MissionPlanningChoice MissionPlanning, string Explanation);

/// <summary>Deterministic policy recommendation; does not claim prediction of actual algorithm quality.</summary>
public static class AdaptiveStrategySelector
{
    public static StrategyRecommendation Recommend(StrategyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.LocationCount < 0 || context.RouteCount < 0 || context.MissionCount < 0 ||
            context.AffectedMissionCount < 0 || context.AffectedMissionCount > context.MissionCount ||
            !double.IsFinite(context.UrgencyHours) || context.UrgencyHours < 0 ||
            !double.IsFinite(context.Uncertainty) || context.Uncertainty is < 0 or > 1 || context.WorkBudget < 0)
            throw new ArgumentOutOfRangeException(nameof(context));

        var route = context.LocationCount >= 10_000 && context.RouteCount >= 50_000 &&
            context.Uncertainty < 0.20 && context.WorkBudget >= (long)context.LocationCount + context.RouteCount
            ? RouteSearchChoice.AStar : RouteSearchChoice.Dijkstra;

        MissionPlanningChoice missions;
        string reason;
        var localizedFraction = context.MissionCount == 0 ? 1 :
            context.AffectedMissionCount / (double)context.MissionCount;
        if (context.HasDynamicEvent && context.HasPreviousPlan && localizedFraction <= 0.20 &&
            context.AffectedMissionCount <= 64 && context.WorkBudget >= Math.Max(1, context.AffectedMissionCount * 16L))
        {
            missions = MissionPlanningChoice.PulseLocalizedRepair;
            reason = "event scope is small, a previous plan exists, and the budget covers the bounded local repair";
        }
        else if (context.WorkBudget >= Math.Max(1, context.MissionCount * 4L) &&
            context.UrgencyHours > 1 && context.MissionCount <= 10_000)
        {
            missions = MissionPlanningChoice.ImprovedSchedule;
            reason = "mission count and budget permit the configured bounded improvement pass";
        }
        else
        {
            missions = MissionPlanningChoice.FirstFeasible;
            reason = "the deterministic feasibility-first pass matches the available compute budget";
        }

        var routeReason = route == RouteSearchChoice.AStar
            ? "large low-uncertainty graph with budget for heuristic validation"
            : "small, uncertain, or budget-constrained route query";
        return new(route, missions, $"Route: {routeReason}; missions: {reason}.");
    }
}
