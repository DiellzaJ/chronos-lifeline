using Chronos.Core.Examples;

if (args.Length > 1 || (args.Length == 1 && args[0] != "example"))
{
    Console.Error.WriteLine("Usage: Chronos.Cli [example]");
    return 1;
}

var example = ExampleGalaxy.Create();
Console.WriteLine("Chronos LIFELINE — Phase 1 example (simulation time: 0 hours)");
Console.WriteLine($"Locations: {example.Graph.LocationCount}; routes: {example.Graph.RouteCount}; " +
    $"available routes: {example.Graph.Routes.Count(route => route.Metrics.IsAvailable)}");
foreach (var location in example.Graph.Locations.OrderBy(location => location.Id))
    Console.WriteLine($"  {location.Id}: {location.Name} ({location.Kind}), population {location.Population}, " +
        $"outgoing routes {example.Graph.GetOutgoingRoutes(location.Id).Count()}");
Console.WriteLine($"Spacecraft: {example.Spacecraft.Count}; missions: {example.Missions.Count}; " +
    $"infrastructure options: {example.Infrastructure.Count}; unapplied events: {example.Events.Count}");
Console.WriteLine("Foundation only: no routing, prediction, scheduling or optimization is performed.");
return 0;
