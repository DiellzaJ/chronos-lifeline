using System.Diagnostics;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Routing;

/// <summary>Bounded multi-label uniform-cost/A* search. Returns hard-feasible route alternatives, not reservations.</summary>
public static class ConstrainedRouter
{
    private sealed class Label(int id, int locationId, RouteTotals totals, Label? parent, int? routeId)
    {
        public int Id { get; } = id;
        public int LocationId { get; } = locationId;
        public RouteTotals Totals { get; } = totals;
        public Label? Parent { get; } = parent;
        public int? RouteId { get; } = routeId;
        public bool Active { get; set; } = true;
    }

    public static ConstrainedRouteResult FindRoutes(GalaxyGraph graph, ConstrainedRouteRequest request,
        RouteObjective objective, RouteSearchOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(objective);
        options ??= new RouteSearchOptions();
        var ship = request.Ship;
        var mission = request.Mission;
        _ = graph.GetLocation(ship.LocationId);
        _ = graph.GetLocation(mission.OriginId);
        _ = graph.GetLocation(mission.DestinationId);
        var started = Stopwatch.GetTimestamp();
        var revision = graph.Revision;
        var issue = RequestIssue(request);
        if (issue is not null)
            return new ConstrainedRouteResult([], revision, RouteSearchLimits.None, false, issue,
                RouteHeuristic.ZeroDisabled, new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, Stopwatch.GetElapsedTime(started)));

        double EdgeTime(Route route) => TravelHours(route, ship);
        double EdgeScore(int routeId)
        {
            var route = graph.GetRoute(routeId);
            return objective.Evaluate(route.Metrics.Distance, EdgeTime(route), route.Metrics.FuelConsumption, route.Metrics.Risk);
        }
        var heuristic = ValidatedDistanceHeuristic.Create(graph, mission.DestinationId, objective, options.UseAStar, EdgeScore);
        var seed = new Label(0, mission.OriginId, new(0, 0, 0, 0, ship.Reliability, 0), null, null);
        var buckets = new Dictionary<int, List<Label>> { [seed.LocationId] = [seed] };
        var queue = new PriorityQueue<Label, (double Estimate, double Score, int LocationId, int LabelId)>();
        queue.Enqueue(seed, (heuristic.At(seed.LocationId), 0, seed.LocationId, seed.Id));
        int generated = 1, active = 1, peakActive = 1, peakQueue = 1;
        long expanded = 0, examined = 0, infeasible = 0, dominated = 0, capDrops = 0, stale = 0;
        var limits = RouteSearchLimits.None;
        var stop = false;

        while (!stop && queue.TryDequeue(out var current, out _))
        {
            if (!current.Active) { stale++; continue; }
            if (expanded >= options.MaxExpandedLabels) { limits |= RouteSearchLimits.ExpandedLabels; break; }
            expanded++;
            if (current.LocationId == mission.DestinationId) continue;
            foreach (var route in graph.GetOutgoingRoutes(current.LocationId))
            {
                examined++;
                var edge = route.Metrics;
                if (!edge.IsAvailable || edge.MaximumCapacity < mission.CargoAmount || edge.Reliability == 0)
                { infeasible++; continue; }

                var previous = current.Totals;
                var hours = EdgeTime(route);
                var totals = new RouteTotals(
                    RoutingValidation.FiniteCost(previous.Distance + edge.Distance),
                    RoutingValidation.FiniteCost(previous.TravelTimeHours + hours),
                    RoutingValidation.FiniteCost(previous.Fuel + edge.FuelConsumption),
                    RoutingValidation.FiniteCost(previous.RiskExposure + edge.Risk),
                    previous.Reliability * edge.Reliability,
                    RoutingValidation.FiniteCost(previous.Score + objective.Evaluate(edge.Distance, hours, edge.FuelConsumption, edge.Risk)));
                var arrival = RoutingValidation.FiniteCost(request.DepartureHours + totals.TravelTimeHours);
                if (totals.Fuel > ship.CurrentFuel || arrival > mission.DeadlineHours || totals.Reliability < request.MinimumReliability)
                { infeasible++; continue; }

                if (!buckets.TryGetValue(route.DestinationId, out var bucket))
                    buckets.Add(route.DestinationId, bucket = []);
                var isDominated = false;
                if (options.UseDominance)
                    foreach (var label in bucket)
                        if (Dominates(label.Totals, totals)) { isDominated = true; break; }
                if (isDominated)
                { dominated++; continue; }
                if (generated >= options.MaxGeneratedLabels)
                { limits |= RouteSearchLimits.GeneratedLabels; stop = true; break; }

                var candidate = new Label(generated++, route.DestinationId, totals, current, route.Id);
                if (options.UseDominance)
                {
                    for (var index = bucket.Count - 1; index >= 0; index--)
                    {
                        if (!Dominates(totals, bucket[index].Totals)) continue;
                        bucket[index].Active = false;
                        bucket[index] = bucket[^1];
                        bucket.RemoveAt(bucket.Count - 1);
                        active--;
                        dominated++;
                    }
                }
                if (bucket.Count >= options.MaxLabelsPerVertex)
                {
                    limits |= RouteSearchLimits.PerVertexLabels;
                    capDrops++;
                    var worst = bucket[0];
                    foreach (var label in bucket)
                        if ((label.Totals.Score, label.Id).CompareTo((worst.Totals.Score, worst.Id)) > 0) worst = label;
                    if (candidate.Totals.Score >= worst.Totals.Score) continue;
                    worst.Active = false;
                    bucket.Remove(worst);
                    active--;
                }
                bucket.Add(candidate);
                active++;
                var estimate = RoutingValidation.FiniteCost(totals.Score + heuristic.At(candidate.LocationId));
                queue.Enqueue(candidate, (estimate, totals.Score, candidate.LocationId, candidate.Id));
                peakQueue = Math.Max(peakQueue, queue.Count);
                peakActive = Math.Max(peakActive, active);
            }
        }

        // Filtering the output is required even when search-time dominance is disabled for ablation.
        var frontier = new List<Label>();
        if (buckets.TryGetValue(mission.DestinationId, out var goals))
        {
            foreach (var label in goals.OrderBy(label => label.Totals.Score).ThenBy(label => label.Id))
            {
                if (frontier.Any(other => Dominates(other.Totals, label.Totals))) continue;
                frontier.RemoveAll(other => Dominates(label.Totals, other.Totals));
                frontier.Add(label);
            }
        }
        var outputTruncated = frontier.Count > options.MaxRoutes;
        var routes = new List<FeasibleRoute>();
        foreach (var goal in frontier.OrderBy(label => label.Totals.Score).ThenBy(label => label.Id).Take(options.MaxRoutes))
        {
            var routeIds = new List<int>();
            var locations = new List<int>();
            for (Label? cursor = goal; cursor is not null; cursor = cursor.Parent)
            {
                locations.Add(cursor.LocationId);
                if (cursor.RouteId is int routeId) routeIds.Add(routeId);
            }
            locations.Reverse();
            routeIds.Reverse();
            routes.Add(new FeasibleRoute(locations, routeIds, goal.Totals,
                RoutingValidation.FiniteCost(request.DepartureHours + goal.Totals.TravelTimeHours)));
        }
        var stats = new ConstrainedRouteStatistics(generated, expanded, examined, infeasible, dominated, capDrops,
            stale, peakQueue, peakActive, heuristic.VerticesChecked, heuristic.EdgesChecked, Stopwatch.GetElapsedTime(started));
        return new ConstrainedRouteResult(routes, revision, limits, outputTruncated, null, heuristic.Kind, stats);
    }

    private static bool Dominates(RouteTotals left, RouteTotals right) =>
        left.Distance <= right.Distance && left.TravelTimeHours <= right.TravelTimeHours && left.Fuel <= right.Fuel
        && left.RiskExposure <= right.RiskExposure && left.Reliability >= right.Reliability && left.Score <= right.Score;

    private static double TravelHours(Route route, Spacecraft ship) => route.IsWormhole ? route.Metrics.TravelTimeHours
        : Math.Max(route.Metrics.TravelTimeHours, RoutingValidation.FiniteCost(route.Metrics.Distance / ship.Speed));

    private static string? RequestIssue(ConstrainedRouteRequest request)
    {
        var ship = request.Ship;
        var mission = request.Mission;
        if (ship.LocationId != mission.OriginId) return "Ship must already be at the mission origin.";
        if (mission.State is not (MissionState.Pending or MissionState.Assigned)) return "Mission is not awaiting a route.";
        if ((ship.Capabilities & mission.RequiredCapabilities) != mission.RequiredCapabilities) return "Ship lacks required capabilities.";
        if (mission.CargoAmount > ship.CargoCapacity) return "Cargo exceeds ship capacity.";
        if (request.DepartureHours < ship.AvailableAtHours) return "Departure precedes ship availability.";
        if (request.DepartureHours > mission.DeadlineHours) return "Departure exceeds the deadline.";
        if (ship.Reliability == 0 || ship.Reliability < request.MinimumReliability) return "Ship reliability cannot meet the requirement.";
        return null;
    }
}
