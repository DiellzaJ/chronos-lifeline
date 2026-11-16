using Chronos.Core.Domain;

namespace Chronos.Tests;

public sealed class ModelTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ResourceRejectsInvalidQuantities(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceInventory(ResourceType.Food, value, 10, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceInventory(ResourceType.Food, 0, value, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceInventory(ResourceType.Food, 0, 10, value, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceInventory(ResourceType.Food, 0, 10, 0, value));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceInventory(ResourceType.Food, 0, 10, 0, 0, value));
    }

    [Fact]
    public void StockCannotExceedDedicatedStorage()
    {
        Assert.Throws<ArgumentException>(() => new ResourceInventory(ResourceType.Food, 11, 10, 0, 0));
        var full = new ResourceInventory(ResourceType.Food, 10, 10, 1, 2, 3, isAvailable: false);
        Assert.Equal(10, full.Stock);
        Assert.Equal(10, full.StorageCapacity);
        Assert.Equal(1, full.ProductionPerHour);
        Assert.Equal(2, full.ConsumptionPerHour);
        Assert.Equal(3, full.Importance);
        Assert.False(full.IsAvailable);
        Assert.Equal(0, new ResourceInventory(ResourceType.Water, 0, 0, 0, 0).Stock);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RouteRejectsInvalidWeights(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteMetrics(value, 0, 0, 0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteMetrics(0, value, 0, 0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteMetrics(0, 0, value, 0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteMetrics(0, 0, 0, value, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteMetrics(0, 0, 0, 0, value, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteMetrics(0, 0, 0, 0, 0, value));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(0.97)]
    public void ReliabilityHasOneSourceOfTruth(double reliability)
    {
        var metrics = new RouteMetrics(0, 0, 0, 0, 0, reliability);
        Assert.Equal(1 - reliability, metrics.FailureProbability);
        Assert.True(metrics.IsAvailable);
        Assert.False(metrics.WithAvailability(false).IsAvailable);
        Assert.True(metrics.IsAvailable);
    }

    [Fact]
    public void ProbabilityAboveOneIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteMetrics(0, 0, 0, 1.01, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RouteMetrics(0, 0, 0, 0, 0, 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(reliability: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PopulationChangedEvent(0, 0, 1.01, 0, 0));
    }

    [Theory]
    [InlineData(LocationKind.Planet)]
    [InlineData(LocationKind.Colony)]
    [InlineData(LocationKind.Station)]
    public void LocationKindsShareValidatedAttributes(LocationKind kind)
    {
        var resource = new ResourceInventory(ResourceType.Food, 10, 20, 1, 2);
        var input = new List<ResourceInventory> { resource };
        var location = new Location(0, "Home", kind, new(-1, 2, 3), long.MaxValue, 2, 3, 4, input);
        input.Clear();
        Assert.Equal(kind, location.Kind);
        Assert.Equal(long.MaxValue, location.Population);
        Assert.Equal(new Coordinates(-1, 2, 3), location.Position);
        Assert.Same(resource, Assert.Single(location.Resources).Value);
        var dictionary = Assert.IsAssignableFrom<IDictionary<ResourceType, ResourceInventory>>(location.Resources);
        Assert.Throws<NotSupportedException>(() => dictionary.Clear());
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void CoordinatesAndSignedEffectsMustBeFinite(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Coordinates(value, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Coordinates(0, value, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Coordinates(0, 0, value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(populationImpact: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(technologyImpact: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(effects: new Dictionary<ResourceType, double> { [ResourceType.Food] = value }));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void LocationLevelsMustBeFiniteAndNonnegative(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Location(0, "A", LocationKind.Planet, default, 0, 0, value, 0, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Location(0, "A", LocationKind.Planet, default, 0, 0, 0, value, []));
    }

    [Fact]
    public void LocationRejectsNegativePopulationLevelAndDuplicateResources()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Location(0, "A", LocationKind.Planet, default, -1, 0, 0, 0, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Location(0, "A", LocationKind.Planet, default, 0, -1, 0, 0, []));
        var resource = new ResourceInventory(ResourceType.Food, 0, 0, 0, 0);
        Assert.Throws<ArgumentException>(() => new Location(0, "A", LocationKind.Planet, default, 0, 0, 0, 0, [resource, resource]));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ShipRejectsInvalidPhysicalValues(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(cargo: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(fuelCapacity: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(fuel: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(speed: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(available: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(reliability: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(cost: value));
    }

    [Fact]
    public void ShipHonorsFuelBoundariesAndCapabilities()
    {
        Assert.Throws<ArgumentException>(() => Ship(fuel: 11));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(speed: 0));
        var ship = Ship(fuel: 10, capabilities: ShipCapabilities.Medical | ShipCapabilities.Refrigerated);
        Assert.Equal(ship.FuelCapacity, ship.CurrentFuel);
        Assert.True(ship.Capabilities.HasFlag(ShipCapabilities.Medical));
        Assert.Equal(0, Ship(cargo: 0, fuelCapacity: 0).FuelCapacity);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void MissionRejectsInvalidCargoDeadlineAndImportance(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(cargo: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(deadline: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(importance: value));
    }

    [Fact]
    public void MissionSupportsImmediateDeadlineAndRequiresPositiveCargo()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(cargo: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(priority: -1));
        var mission = Mission(deadline: 0);
        Assert.Equal(MissionState.Pending, mission.State);
        Assert.Equal(0, mission.DeadlineHours);
        Assert.Equal(0, mission.OriginId);
        Assert.Equal(0, mission.DestinationId);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void InfrastructureRejectsInvalidCostDurationAndValue(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(cost: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(duration: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(strategicValue: value));
    }

    [Fact]
    public void InfrastructureCopiesSignedEffects()
    {
        var effects = new Dictionary<ResourceType, double> { [ResourceType.Food] = 5, [ResourceType.Energy] = -1 };
        var facility = Facility(populationImpact: -2, technologyImpact: 3, effects: effects);
        effects[ResourceType.Food] = 100;
        Assert.Equal(5, facility.ProductionChangePerHour[ResourceType.Food]);
        Assert.Equal(-1, facility.ProductionChangePerHour[ResourceType.Energy]);
        Assert.Equal(-2, facility.PopulationImpact);
        Assert.Equal(3, facility.TechnologyImpact);
        var dictionary = Assert.IsAssignableFrom<IDictionary<ResourceType, double>>(facility.ProductionChangePerHour);
        Assert.Throws<NotSupportedException>(() => dictionary.Clear());
    }

    [Fact]
    public void UnknownEnumsAndCapabilityBitsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceInventory((ResourceType)99, 0, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Location(0, "A", (LocationKind)99, default, 0, 0, 0, 0, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Mission(0, 0, 0, (ResourceType)99, 1, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(state: (MissionState)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(capabilities: (ShipCapabilities)8));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(capabilities: (ShipCapabilities)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(kind: (InfrastructureKind)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(effects: new Dictionary<ResourceType, double> { [(ResourceType)99] = 0 }));
    }

    [Fact]
    public void NegativeIdsAreRejectedForEntitiesAndReferences()
    {
        var weights = new RouteMetrics(0, 0, 0, 0, 0, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Location(-1, "A", LocationKind.Planet, default, 0, 0, 0, 0, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Route(-1, 0, 0, weights));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Route(0, -1, 0, weights));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Route(0, 0, -1, weights));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(id: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ship(locationId: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(id: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(origin: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mission(destination: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(id: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Facility(locationId: -1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void NamesMustBeNonblank(string? name)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Location(0, name!, LocationKind.Planet, default, 0, 0, 0, 0, []));
        Assert.ThrowsAny<ArgumentException>(() => Ship(name: name!));
        Assert.ThrowsAny<ArgumentException>(() => Facility(name: name!));
    }

    [Fact]
    public void RequiredReferencesCannotBeNull()
    {
        Assert.Throws<ArgumentNullException>(() => new Location(0, "A", LocationKind.Planet, default, 0, 0, 0, 0, null!));
        Assert.Throws<ArgumentNullException>(() => new Location(0, "A", LocationKind.Planet, default, 0, 0, 0, 0, [null!]));
        Assert.Throws<ArgumentNullException>(() => new Route(0, 0, 0, null!));
        Assert.Throws<ArgumentNullException>(() => new Infrastructure(0, "A", 0, InfrastructureKind.Farm, 0, 0, 0, 0, 0, null!));
    }

    private static Spacecraft Ship(int id = 0, string name = "Ship", int locationId = 0,
        double cargo = 10, double fuelCapacity = 10, double fuel = 0, double speed = 1,
        double available = 0, double reliability = 1, double cost = 0,
        ShipCapabilities capabilities = ShipCapabilities.None) =>
        new(id, name, locationId, cargo, fuelCapacity, fuel, speed, available, reliability, cost, capabilities);

    private static Mission Mission(int id = 0, int origin = 0, int destination = 0, double cargo = 1,
        double deadline = 1, int priority = 0, double importance = 1,
        ShipCapabilities capabilities = ShipCapabilities.None, MissionState state = MissionState.Pending) =>
        new(id, origin, destination, ResourceType.Food, cargo, deadline, priority, importance, capabilities, state);

    private static Infrastructure Facility(int id = 0, string name = "Farm", int locationId = 0,
        InfrastructureKind kind = InfrastructureKind.Farm, double cost = 0, double duration = 0,
        double populationImpact = 0, double technologyImpact = 0, double strategicValue = 0,
        IReadOnlyDictionary<ResourceType, double>? effects = null) =>
        new(id, name, locationId, kind, cost, duration, populationImpact, technologyImpact, strategicValue,
            effects ?? new Dictionary<ResourceType, double>());
}
