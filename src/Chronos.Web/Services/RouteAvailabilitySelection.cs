namespace Chronos.Web.Services;

/// <summary>Uses explicit string option values so HTML selection never depends on bool formatting.</summary>
public static class RouteAvailabilitySelection
{
    public const string AvailableValue = "available";
    public const string BlockedValue = "blocked";

    public static string ToValue(bool isAvailable) => isAvailable ? AvailableValue : BlockedValue;

    public static bool IsAvailable(string value) => value switch
    {
        AvailableValue => true,
        BlockedValue => false,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown route availability option.")
    };
}
