namespace Chronos.Web.Services;

/// <summary>Maps explicit route filter choices to graph display behavior.</summary>
public static class RouteVisibilitySelection
{
    public const string AllValue = "all";
    public const string ActiveOnlyValue = "active";

    public static string ToValue(bool showBlocked) => showBlocked ? AllValue : ActiveOnlyValue;

    public static bool ShowsBlocked(string value) => value switch
    {
        AllValue => true,
        ActiveOnlyValue => false,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown route visibility option.")
    };
}
