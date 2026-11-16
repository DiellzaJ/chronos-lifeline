namespace Chronos.Core.Domain;

public enum MissionState { Pending, Assigned, InTransit, Completed, Failed, Cancelled }

public sealed class Mission
{
    public int Id { get; }
    public int OriginId { get; }
    public int DestinationId { get; }
    public ResourceType CargoType { get; }
    public double CargoAmount { get; }
    public double DeadlineHours { get; }
    public int Priority { get; }
    public double Importance { get; }
    public ShipCapabilities RequiredCapabilities { get; }
    public MissionState State { get; }

    public Mission(int id, int originId, int destinationId, ResourceType cargoType, double cargoAmount,
        double deadlineHours, int priority, double importance,
        ShipCapabilities requiredCapabilities = ShipCapabilities.None, MissionState state = MissionState.Pending)
    {
        Id = Guard.Id(id, nameof(id));
        OriginId = Guard.Id(originId, nameof(originId));
        DestinationId = Guard.Id(destinationId, nameof(destinationId));
        CargoType = Guard.Defined(cargoType, nameof(cargoType));
        CargoAmount = Guard.Positive(cargoAmount, nameof(cargoAmount));
        DeadlineHours = Guard.Nonnegative(deadlineHours, nameof(deadlineHours));
        Priority = Guard.Id(priority, nameof(priority));
        Importance = Guard.Nonnegative(importance, nameof(importance));
        RequiredCapabilities = Spacecraft.ValidateCapabilities(requiredCapabilities);
        State = Guard.Defined(state, nameof(state));
    }
}
