using Chronos.Core.Domain;

namespace Chronos.Tests;

public sealed class EventTests
{
    private static RouteMetrics Metrics(bool available = true) => new(1, 2, 3, 0.1, 4, 0.9, available);
    private static Mission Mission(double deadline = 10, MissionState state = MissionState.Pending) =>
        new(1, 1, 2, ResourceType.Medicine, 5, deadline, 10, 2, state: state);

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void EventTimeAndSeverityAreValidated(double invalid)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PopulationChangedEvent(0, invalid, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PopulationChangedEvent(0, 0, invalid, 0, 0));
    }

    [Fact]
    public void EventsRejectInvalidIdsPayloadsAndKinds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PopulationChangedEvent(-1, 0, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PopulationChangedEvent(0, 0, 0, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PopulationChangedEvent(0, 0, 0, 0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteChangedEvent(0, 0, 0, -1, RouteChangeReason.MetricsChanged, Metrics()));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteChangedEvent(0, 0, 0, 0, (RouteChangeReason)99, Metrics()));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ShipIncidentEvent(0, 0, 0, -1, ShipIncident.Destroyed));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ShipIncidentEvent(0, 0, 0, 0, (ShipIncident)99));
        var stock = new ResourceInventory(ResourceType.Food, 0, 0, 0, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceChangedEvent(0, 0, 0, -1, stock));
        Assert.Throws<ArgumentNullException>(() => new RouteChangedEvent(0, 0, 0, 0, RouteChangeReason.MetricsChanged, null!));
        Assert.Throws<ArgumentNullException>(() => new ResourceChangedEvent(0, 0, 0, 0, null!));
        Assert.Throws<ArgumentNullException>(() => new ColonyDiscoveredEvent(0, 0, 0, null!));
        Assert.Throws<ArgumentNullException>(() => new MissionGeneratedEvent(0, 0, 0, null!));
        var planet = new Location(0, "Planet", LocationKind.Planet, default, 0, 0, 0, 0, []);
        Assert.Throws<ArgumentException>(() => new ColonyDiscoveredEvent(0, 0, 0, planet));
    }

    [Theory]
    [InlineData(RouteChangeReason.Blocked)]
    [InlineData(RouteChangeReason.WormholeCollapsed)]
    public void BlockAndCollapseRequireUnavailableMetrics(RouteChangeReason reason)
    {
        Assert.Throws<ArgumentException>(() => new RouteChangedEvent(1, 2, 1, 3, reason, Metrics()));
        Assert.False(new RouteChangedEvent(1, 2, 1, 3, reason, Metrics(false)).NewMetrics.IsAvailable);
    }

    [Fact]
    public void RestoredRouteMustBeAvailable()
    {
        Assert.Throws<ArgumentException>(() => new RouteChangedEvent(0, 0, 0, 0, RouteChangeReason.Restored, Metrics(false)));
        Assert.True(new RouteChangedEvent(0, 0, 0, 0, RouteChangeReason.Restored, Metrics()).NewMetrics.IsAvailable);
    }

    [Fact]
    public void NewMissionMustBePendingAndNotPastItsDeadline()
    {
        Assert.Throws<ArgumentException>(() => new MissionGeneratedEvent(0, 2, 1, Mission(deadline: 1)));
        Assert.Throws<ArgumentException>(() => new MissionGeneratedEvent(0, 0, 1, Mission(state: MissionState.Completed)));
        Assert.Equal(10, new MissionGeneratedEvent(0, 10, 1, Mission()).OccursAtHours);
    }

    [Fact]
    public void TypedPayloadsRetainValuesWithoutApplyingChanges()
    {
        var colony = new Location(9, "New colony", LocationKind.Colony, default, 2, 0, 0, 0, []);
        Assert.Same(colony, new ColonyDiscoveredEvent(1, 2, 0.5, colony).Colony);
        var inventory = new ResourceInventory(ResourceType.Food, 1, 10, 0.4, 2, isAvailable: false);
        Assert.Same(inventory, new ResourceChangedEvent(2, 3, 0.6, 9, inventory).NewInventory);
        var incident = new ShipIncidentEvent(3, 4, 1, 5, ShipIncident.MechanicalFailure);
        Assert.Equal(5, incident.SpacecraftId);
        Assert.Equal(ShipIncident.MechanicalFailure, incident.Incident);
        Assert.Equal(3, incident.Id);
        Assert.Equal(1, incident.Severity);
        Assert.Equal(100, new PopulationChangedEvent(4, 5, 0, 9, 100).NewPopulation);
        Assert.Equal(2, colony.Population);
    }
}
