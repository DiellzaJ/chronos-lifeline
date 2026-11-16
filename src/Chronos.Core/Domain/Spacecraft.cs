namespace Chronos.Core.Domain;

[Flags]
public enum ShipCapabilities { None = 0, Refrigerated = 1, Medical = 2, HazardShielding = 4 }

public sealed class Spacecraft
{
    public int Id { get; }
    public string Name { get; }
    public int LocationId { get; }
    public double CargoCapacity { get; }
    public double FuelCapacity { get; }
    public double CurrentFuel { get; }
    public double Speed { get; }
    public double AvailableAtHours { get; }
    public double Reliability { get; }
    public double OperatingCostPerHour { get; }
    public ShipCapabilities Capabilities { get; }

    public Spacecraft(int id, string name, int locationId, double cargoCapacity, double fuelCapacity,
        double currentFuel, double speed, double availableAtHours, double reliability,
        double operatingCostPerHour, ShipCapabilities capabilities = ShipCapabilities.None)
    {
        Id = Guard.Id(id, nameof(id));
        Name = Guard.Name(name, nameof(name));
        LocationId = Guard.Id(locationId, nameof(locationId));
        CargoCapacity = Guard.Nonnegative(cargoCapacity, nameof(cargoCapacity));
        FuelCapacity = Guard.Nonnegative(fuelCapacity, nameof(fuelCapacity));
        CurrentFuel = Guard.Nonnegative(currentFuel, nameof(currentFuel));
        if (currentFuel > fuelCapacity) throw new ArgumentException("Fuel exceeds capacity.", nameof(currentFuel));
        Speed = Guard.Positive(speed, nameof(speed));
        AvailableAtHours = Guard.Nonnegative(availableAtHours, nameof(availableAtHours));
        Reliability = Guard.Probability(reliability, nameof(reliability));
        OperatingCostPerHour = Guard.Nonnegative(operatingCostPerHour, nameof(operatingCostPerHour));
        Capabilities = ValidateCapabilities(capabilities);
    }

    internal static ShipCapabilities ValidateCapabilities(ShipCapabilities value)
    {
        const ShipCapabilities all = ShipCapabilities.Refrigerated | ShipCapabilities.Medical | ShipCapabilities.HazardShielding;
        if ((value & ~all) != 0) throw new ArgumentOutOfRangeException(nameof(value));
        return value;
    }
}
