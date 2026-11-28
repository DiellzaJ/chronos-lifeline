using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Evaluation.Datasets;

/// <summary>Fixed-seed forward graph generator with stable IDs and a guaranteed directed chain.</summary>
public static class GalaxyDatasetGenerator
{
    public static GeneratedGalaxyDataset Generate(DatasetTier tier, int seed,
        DatasetShape shape = DatasetShape.Typical)
    {
        if (tier.LocationCount < 2 || tier.RouteCount < tier.LocationCount - 1 || tier.MissionCount < 0)
            throw new ArgumentOutOfRangeException(nameof(tier), "A tier needs at least two locations, a connected chain, and nonnegative mission count.");

        var graph = new GalaxyGraph();
        var baselineFood = new ResourceInventory(ResourceType.Food, 1_000_000, 2_000_000,
            productionPerHour: 100, consumptionPerHour: 100, importance: 1);
        for (var id = 1; id <= tier.LocationCount; id++)
            graph.AddLocation(new Location(id, $"Planet {id}", LocationKind.Planet,
                new Coordinates(id - 1, 0, 0), population: 1_000 + id % 100_000,
                technologyLevel: 1, defenseLevel: 1, strategicImportance: 1, resources: [baselineFood]));

        if (!Enum.IsDefined(shape)) throw new ArgumentOutOfRangeException(nameof(shape));
        var random = new FixedRandom(unchecked((uint)seed));
        var routeId = 1;
        for (var origin = 1; origin < tier.LocationCount; origin++)
        {
            var delta = 1d;
            graph.AddRoute(CreateRoute(routeId++, origin, origin + 1, delta,
                shape == DatasetShape.EqualBound ? 0 : random.NextUnit(), shape));
        }
        while (routeId <= tier.RouteCount)
        {
            var origin = 1 + random.NextInt(tier.LocationCount - 1);
            var destination = origin + 1 + random.NextInt(tier.LocationCount - origin);
            var distance = destination - origin + (shape == DatasetShape.EqualBound ? 0 : 0.01 + 4 * random.NextUnit());
            graph.AddRoute(CreateRoute(routeId++, origin, destination, distance,
                shape == DatasetShape.EqualBound ? 0 : random.NextUnit(), shape));
        }

        var spacecraftCount = tier.MissionCount == 0 ? 0 : Math.Max(1, tier.MissionCount / 5);
        var ships = new Spacecraft[spacecraftCount];
        for (var i = 0; i < ships.Length; i++)
        {
            var locationId = 1 + random.NextInt(tier.LocationCount);
            ships[i] = new Spacecraft(i + 1, $"Ship {i + 1}", locationId, 100, 1_000, 1_000,
                speed: 1, availableAtHours: 0, reliability: 0.98, operatingCostPerHour: 1);
        }

        var missions = new Mission[tier.MissionCount];
        for (var i = 0; i < missions.Length; i++)
        {
            var origin = 1 + random.NextInt(tier.LocationCount - 1);
            var destination = origin + 1 + random.NextInt(tier.LocationCount - origin);
            var deadline = (destination - origin) * 2d + 24;
            missions[i] = new Mission(i + 1, origin, destination, ResourceType.Food,
                cargoAmount: 1 + random.NextInt(10), deadlineHours: deadline,
                priority: random.NextInt(10), importance: 1 + random.NextInt(100));
        }

        return new(tier, seed, graph, Array.AsReadOnly(ships), Array.AsReadOnly(missions), shape);
    }

    private static Route CreateRoute(int id, int origin, int destination, double distance,
        double variation, DatasetShape shape)
    {
        var excess = shape == DatasetShape.EqualBound ? 0 : variation * 4;
        return new Route(id, origin, destination, new RouteMetrics(distance + excess,
            (distance + excess) * 1.1, (distance + excess) * 0.8,
            risk: variation * 0.2, maximumCapacity: 1_000, reliability: 0.9 + variation * 0.1));
    }

    private struct FixedRandom(uint seed)
    {
        private uint state = seed == 0 ? 0x9E3779B9u : seed;

        public uint NextUInt()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        public int NextInt(int exclusiveMaximum) => (int)(NextUInt() % (uint)exclusiveMaximum);
        public double NextUnit() => NextUInt() / ((double)uint.MaxValue + 1);
    }
}
