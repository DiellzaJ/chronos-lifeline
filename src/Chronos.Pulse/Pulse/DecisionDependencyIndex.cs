using Chronos.Algorithms.Scheduling;
using Chronos.Core.Domain;

namespace Chronos.Pulse;

/// <summary>Reverse indexes from route, ship, location and inventory dependencies to scheduled mission IDs.</summary>
internal sealed class DecisionDependencyIndex
{
    internal readonly record struct InventoryKey(int LocationId, ResourceType ResourceType);

    private readonly Dictionary<int, HashSet<int>> routeToMissions = [];
    private readonly Dictionary<int, HashSet<int>> shipToMissions = [];
    private readonly Dictionary<int, HashSet<int>> locationToMissions = [];
    private readonly Dictionary<InventoryKey, HashSet<int>> inventoryToMissions = [];
    private readonly Dictionary<int, MissionAssignment> assignments = [];

    public DecisionDependencyIndex(IEnumerable<MissionAssignment> source)
    {
        foreach (var assignment in source.OrderBy(item => item.Mission.Id))
        {
            var missionId = assignment.Mission.Id;
            assignments.Add(missionId, assignment);
            Add(shipToMissions, assignment.SpacecraftId, missionId);
            Add(locationToMissions, assignment.Mission.OriginId, missionId);
            Add(locationToMissions, assignment.Mission.DestinationId, missionId);
            Add(inventoryToMissions, new(assignment.Mission.OriginId, assignment.Mission.CargoType), missionId);
            Add(inventoryToMissions, new(assignment.Mission.DestinationId, assignment.Mission.CargoType), missionId);
            if (assignment.PositioningLeg is not null)
                foreach (var routeId in assignment.PositioningLeg.RouteIds) Add(routeToMissions, routeId, missionId);
            foreach (var routeId in assignment.DeliveryLeg.RouteIds) Add(routeToMissions, routeId, missionId);
        }
    }

    public IEnumerable<int> ForRoute(int routeId) => Get(routeToMissions, routeId);
    public IEnumerable<int> ForShip(int shipId) => Get(shipToMissions, shipId);
    public IEnumerable<int> ForLocation(int locationId) => Get(locationToMissions, locationId);
    public IEnumerable<int> ForInventory(int locationId, ResourceType resourceType) =>
        Get(inventoryToMissions, new(locationId, resourceType));
    public bool TryGetAssignment(int missionId, out MissionAssignment assignment) =>
        assignments.TryGetValue(missionId, out assignment!);
    public IEnumerable<MissionAssignment> Assignments => assignments.Values;

    private static void Add<TKey>(Dictionary<TKey, HashSet<int>> index, TKey key, int missionId) where TKey : notnull
    {
        if (!index.TryGetValue(key, out var ids)) index.Add(key, ids = []);
        ids.Add(missionId);
    }

    private static IEnumerable<int> Get<TKey>(Dictionary<TKey, HashSet<int>> index, TKey key) where TKey : notnull =>
        index.TryGetValue(key, out var ids) ? ids : [];
}
