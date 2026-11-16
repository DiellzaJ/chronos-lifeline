namespace Chronos.Core.Domain;

/// <summary>Validated event data only. Phase 1 does not apply or schedule events.</summary>
public abstract class DynamicEvent
{
    public int Id { get; }
    public double OccursAtHours { get; }
    public double Severity { get; }

    private protected DynamicEvent(int id, double occursAtHours, double severity)
    {
        Id = Guard.Id(id, nameof(id));
        OccursAtHours = Guard.Nonnegative(occursAtHours, nameof(occursAtHours));
        Severity = Guard.Probability(severity, nameof(severity));
    }
}

public enum RouteChangeReason { Blocked, WormholeCollapsed, HazardChanged, Restored, MetricsChanged }

public sealed class RouteChangedEvent : DynamicEvent
{
    public int RouteId { get; }
    public RouteChangeReason Reason { get; }
    public RouteMetrics NewMetrics { get; }

    public RouteChangedEvent(int id, double occursAtHours, double severity, int routeId,
        RouteChangeReason reason, RouteMetrics newMetrics) : base(id, occursAtHours, severity)
    {
        RouteId = Guard.Id(routeId, nameof(routeId));
        Reason = Guard.Defined(reason, nameof(reason));
        ArgumentNullException.ThrowIfNull(newMetrics);
        if (reason is RouteChangeReason.Blocked or RouteChangeReason.WormholeCollapsed && newMetrics.IsAvailable)
            throw new ArgumentException("Blocked or collapsed routes must be unavailable.", nameof(newMetrics));
        if (reason == RouteChangeReason.Restored && !newMetrics.IsAvailable)
            throw new ArgumentException("Restored routes must be available.", nameof(newMetrics));
        NewMetrics = newMetrics;
    }
}

public enum ShipIncident { Destroyed, MechanicalFailure }

public sealed class ShipIncidentEvent : DynamicEvent
{
    public int SpacecraftId { get; }
    public ShipIncident Incident { get; }

    public ShipIncidentEvent(int id, double occursAtHours, double severity, int spacecraftId,
        ShipIncident incident) : base(id, occursAtHours, severity)
    {
        SpacecraftId = Guard.Id(spacecraftId, nameof(spacecraftId));
        Incident = Guard.Defined(incident, nameof(incident));
    }
}

/// <summary>Replacement inventory covers production decreases, demand surges and stock changes.</summary>
public sealed class ResourceChangedEvent : DynamicEvent
{
    public int LocationId { get; }
    public ResourceInventory NewInventory { get; }

    public ResourceChangedEvent(int id, double occursAtHours, double severity, int locationId,
        ResourceInventory newInventory) : base(id, occursAtHours, severity)
    {
        LocationId = Guard.Id(locationId, nameof(locationId));
        ArgumentNullException.ThrowIfNull(newInventory);
        NewInventory = newInventory;
    }
}

public sealed class PopulationChangedEvent : DynamicEvent
{
    public int LocationId { get; }
    public long NewPopulation { get; }

    public PopulationChangedEvent(int id, double occursAtHours, double severity, int locationId,
        long newPopulation) : base(id, occursAtHours, severity)
    {
        LocationId = Guard.Id(locationId, nameof(locationId));
        ArgumentOutOfRangeException.ThrowIfNegative(newPopulation);
        NewPopulation = newPopulation;
    }
}

public sealed class ColonyDiscoveredEvent : DynamicEvent
{
    public Location Colony { get; }

    public ColonyDiscoveredEvent(int id, double occursAtHours, double severity, Location colony)
        : base(id, occursAtHours, severity)
    {
        ArgumentNullException.ThrowIfNull(colony);
        if (colony.Kind != LocationKind.Colony) throw new ArgumentException("Must be a colony.", nameof(colony));
        Colony = colony;
    }
}

public sealed class MissionGeneratedEvent : DynamicEvent
{
    public Mission Mission { get; }

    public MissionGeneratedEvent(int id, double occursAtHours, double severity, Mission mission)
        : base(id, occursAtHours, severity)
    {
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.State != MissionState.Pending || mission.DeadlineHours < occursAtHours)
            throw new ArgumentException("New missions must be pending and not already past deadline.", nameof(mission));
        Mission = mission;
    }
}
