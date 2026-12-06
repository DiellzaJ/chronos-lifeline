using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Algorithms.Simulation;

/// <summary>Immutable inputs for one deterministic, finite-horizon simulation.</summary>
public sealed class SimulationScenario
{
    public GalaxyGraph Galaxy { get; }
    public IReadOnlyList<Spacecraft> Spacecraft { get; }
    public IReadOnlyList<Mission> Missions { get; }
    public IReadOnlyList<DynamicEvent> Events { get; }
    public double EndTimeHours { get; }
    public MissionSchedulingOptions Scheduling { get; }
    public SimulationScoringPolicy Scoring { get; }

    public SimulationScenario(GalaxyGraph galaxy, IEnumerable<Spacecraft> spacecraft,
        IEnumerable<Mission> missions, IEnumerable<DynamicEvent> events, double endTimeHours,
        MissionSchedulingOptions? scheduling = null, SimulationScoringPolicy? scoring = null)
    {
        ArgumentNullException.ThrowIfNull(galaxy);
        ArgumentNullException.ThrowIfNull(spacecraft);
        ArgumentNullException.ThrowIfNull(missions);
        ArgumentNullException.ThrowIfNull(events);
        if (!double.IsFinite(endTimeHours) || endTimeHours < 0)
            throw new ArgumentOutOfRangeException(nameof(endTimeHours));
        Galaxy = Clone(galaxy);
        Spacecraft = Array.AsReadOnly(spacecraft.ToArray());
        Missions = Array.AsReadOnly(missions.ToArray());
        Events = Array.AsReadOnly(events.ToArray());
        EndTimeHours = endTimeHours;
        Scheduling = scheduling ?? new MissionSchedulingOptions();
        Scoring = scoring ?? new SimulationScoringPolicy();
        ValidateInputs();
    }

    private void ValidateInputs()
    {
        EnsureUnique(Spacecraft.Select(ship => ship.Id), "spacecraft");
        EnsureUnique(Missions.Select(mission => mission.Id), "mission");
        EnsureUnique(Events.Select(item => item.Id), "event");
        var locationIds = Galaxy.Locations.Select(location => location.Id).ToHashSet();
        var missionIds = Missions.Select(mission => mission.Id).ToHashSet();
        foreach (var item in Events.OrderBy(item => item.OccursAtHours).ThenBy(item => item.Id))
        {
            if (item is ColonyDiscoveredEvent discovered && !locationIds.Add(discovered.Colony.Id))
                throw new ArgumentException($"Duplicate discovered location {discovered.Colony.Id}.", nameof(Events));
            if (item is MissionGeneratedEvent generated && !missionIds.Add(generated.Mission.Id))
                throw new ArgumentException($"Duplicate generated mission {generated.Mission.Id}.", nameof(Events));
        }
        foreach (var ship in Spacecraft) _ = Galaxy.GetLocation(ship.LocationId);
        foreach (var mission in Missions)
        {
            _ = Galaxy.GetLocation(mission.OriginId);
            _ = Galaxy.GetLocation(mission.DestinationId);
            if (mission.State == MissionState.InTransit)
                throw new ArgumentException("Initial in-transit missions are not supported by this Phase 8 baseline.", nameof(Missions));
        }
        foreach (var item in Events)
        {
            if (item.OccursAtHours > EndTimeHours)
                throw new ArgumentException("Events must occur within the simulation horizon.", nameof(Events));
            switch (item)
            {
                case RouteChangedEvent route:
                    _ = Galaxy.GetRoute(route.RouteId);
                    break;
                case ResourceChangedEvent resource:
                    _ = Galaxy.GetLocation(resource.LocationId);
                    break;
                case PopulationChangedEvent population:
                    _ = Galaxy.GetLocation(population.LocationId);
                    break;
                case ShipIncidentEvent incident when !Spacecraft.Any(ship => ship.Id == incident.SpacecraftId):
                    throw new ArgumentException($"Unknown spacecraft {incident.SpacecraftId} in event.", nameof(Events));
                case ColonyDiscoveredEvent colony when Galaxy.Locations.Any(location => location.Id == colony.Colony.Id):
                    throw new ArgumentException($"Duplicate discovered location {colony.Colony.Id}.", nameof(Events));
                case MissionGeneratedEvent generated when Missions.Any(mission => mission.Id == generated.Mission.Id):
                    throw new ArgumentException($"Duplicate generated mission {generated.Mission.Id}.", nameof(Events));
            }
        }
    }

    internal static GalaxyGraph Clone(GalaxyGraph source)
    {
        var copy = new GalaxyGraph();
        foreach (var location in source.Locations.OrderBy(item => item.Id)) copy.AddLocation(location);
        foreach (var route in source.Routes.OrderBy(item => item.Id)) copy.AddRoute(route);
        return copy;
    }

    private static void EnsureUnique(IEnumerable<int> ids, string kind)
    {
        var seen = new HashSet<int>();
        foreach (var id in ids)
            if (!seen.Add(id)) throw new ArgumentException($"Duplicate {kind} ID {id}.", kind);
    }
}

/// <summary>Nonnegative weights are normalized to sum to one. Each score component is in [0,1].</summary>
public sealed class SimulationScoringPolicy
{
    public double PopulationWeight { get; }
    public double ResourceSecurityWeight { get; }
    public double MissionCompletionWeight { get; }
    public double ReliabilityWeight { get; }

    public SimulationScoringPolicy(double populationWeight = 0.3, double resourceSecurityWeight = 0.3,
        double missionCompletionWeight = 0.3, double reliabilityWeight = 0.1)
    {
        var weights = new[] { populationWeight, resourceSecurityWeight, missionCompletionWeight, reliabilityWeight };
        if (weights.Any(value => !double.IsFinite(value) || value < 0) || weights.All(value => value == 0))
            throw new ArgumentOutOfRangeException(nameof(populationWeight), "Scoring weights must be finite, nonnegative and not all zero.");
        var sum = weights.Sum();
        if (!double.IsFinite(sum)) throw new ArgumentOutOfRangeException(nameof(populationWeight), "Scoring weights overflow.");
        // Preserve already-normalized serialized weights. Renormalizing a second time can
        // introduce one-ULP drift on every JSON save/load cycle.
        var scale = Math.Abs(sum - 1) <= 1e-15 ? 1 : sum;
        PopulationWeight = populationWeight / scale;
        ResourceSecurityWeight = resourceSecurityWeight / scale;
        MissionCompletionWeight = missionCompletionWeight / scale;
        ReliabilityWeight = reliabilityWeight / scale;
    }
}
