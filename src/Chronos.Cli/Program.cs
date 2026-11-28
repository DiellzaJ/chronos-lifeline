using System.Globalization;
using Chronos.Algorithms.Routing;
using Chronos.Core.Examples;
using Chronos.Core.Domain;

if (args.Length > 0 && args[0] is "route" or "route-astar")
    return RunRoute(args);
if (args.Length > 0 && args[0] == "route-options")
    return args.Length == 1 ? RoutingDemonstration.ShowOptions("cargo")
        : args.Length == 2 && args[1] is "cargo" or "emergency" ? RoutingDemonstration.ShowOptions(args[1]) : Usage();
if (args.Length > 0 && args[0] == "routing-compare")
    return args.Length == 1 ? RoutingDemonstration.Compare() : Usage();
if (args.Length > 0 && args[0] == "forecast")
    return RunForecast(args);
if (args.Length > 0 && args[0] == "forecast-compare")
    return args.Length == 1 ? ForecastDemonstration.Compare() : Usage();
if (args.Length > 0 && args[0] == "allocate")
    return RunAllocation(args);
if (args.Length > 0 && args[0] == "schedule")
    return RunSchedule(args);
if (args.Length > 0 && args[0] == "infrastructure")
    return RunInfrastructure(args);
if (args.Length > 0 && args[0] == "simulate")
    return args.Length == 1 ? SimulationDemonstration.Show(48)
        : args.Length == 2 && SimulationDemonstration.TryHorizon(args[1], out var horizon)
            ? SimulationDemonstration.Show(horizon) : Usage();
if (args.Length > 0 && args[0] == "pulse-compare")
    return args.Length == 1 ? PulseDemonstration.Compare() : Usage();
if (args.Length > 0 && args[0] == "benchmark")
    return EvaluationCommands.Benchmark(args);
if (args.Length > 0 && args[0] == "generate")
    return await EvaluationCommands.Generate(args);
if (args.Length > 0 && args[0] == "route-json")
    return EvaluationCommands.RouteJson(args);
if (args.Length > 0 && args[0] == "select")
    return EvaluationCommands.Select(args);
if (args.Length > 0 && args[0] == "pulse-benchmark")
    return EvaluationCommands.PulseBenchmark(args);
if (args.Length > 0 && args[0] == "schedule-benchmark")
    return EvaluationCommands.ScheduleBenchmark(args);

if (args.Length > 1 || (args.Length == 1 && args[0] != "example"))
    return Usage();

var example = ExampleGalaxy.Create();
Console.WriteLine("Chronos LIFELINE — deterministic example summary (simulation time: 0 hours)");
Console.WriteLine($"Locations: {example.Graph.LocationCount}; routes: {example.Graph.RouteCount}; " +
    $"available routes: {example.Graph.Routes.Count(route => route.Metrics.IsAvailable)}");
foreach (var location in example.Graph.Locations.OrderBy(location => location.Id))
    Console.WriteLine($"  {location.Id}: {location.Name} ({location.Kind}), population {location.Population}, " +
        $"outgoing routes {example.Graph.GetOutgoingRoutes(location.Id).Count()}");
Console.WriteLine($"Spacecraft: {example.Spacecraft.Count}; missions: {example.Missions.Count}; " +
    $"infrastructure options: {example.Infrastructure.Count}; unapplied events: {example.Events.Count}");
Console.WriteLine("Example summary only: no route search, forecasting, scheduling or mutation is performed.");
return 0;

static int RunRoute(string[] arguments)
{
    if (arguments.Length != 4 ||
        !int.TryParse(arguments[1], NumberStyles.None, CultureInfo.InvariantCulture, out var origin) ||
        !int.TryParse(arguments[2], NumberStyles.None, CultureInfo.InvariantCulture, out var destination))
        return Usage();

    RouteMetric? metric = arguments[3] switch
    {
        "distance" => RouteMetric.Distance,
        "time" => RouteMetric.TravelTime,
        "fuel" => RouteMetric.FuelConsumption,
        _ => null
    };
    if (!metric.HasValue) return Usage();

    var galaxy = ExampleGalaxy.Create();
    RouteSearchResult result;
    try
    {
        result = arguments[0] == "route-astar"
            ? AStarRouter.FindShortestPath(galaxy.Graph, origin, destination, metric.Value)
            : DijkstraRouter.FindShortestPath(galaxy.Graph, origin, destination, metric.Value);
    }
    catch (KeyNotFoundException exception)
    {
        Console.Error.WriteLine(exception.Message);
        return 1;
    }
    catch (OverflowException exception)
    {
        Console.Error.WriteLine(exception.Message);
        return 3;
    }

    Console.WriteLine($"Chronos LIFELINE — {(arguments[0] == "route-astar" ? "A*" : "Dijkstra")} example, graph revision {result.GraphRevision}");
    if (arguments[0] == "route-astar")
        Console.WriteLine($"Heuristic: {result.Heuristic}; validation checks V/E: {result.HeuristicVerticesChecked}/{result.HeuristicEdgesChecked}");
    Console.WriteLine("Single-objective baseline. Mission feasibility is evaluated in later phases.");
    if (result.IsReachable)
    {
        var unit = metric.Value switch
        {
            RouteMetric.Distance => "distance units",
            RouteMetric.TravelTime => "hours",
            _ => "fuel units"
        };
        Console.WriteLine(FormattableString.Invariant($"Cost: {result.TotalCost:G17} {unit}"));
        Console.WriteLine($"Locations: {string.Join(" -> ", result.LocationIds)}");
        Console.WriteLine($"Route IDs: {(result.RouteIds.Count == 0 ? "(empty)" : string.Join(", ", result.RouteIds))}");
    }
    else
    {
        Console.WriteLine($"No available directed path from {origin} to {destination}.");
    }

    var stats = result.Statistics;
    Console.WriteLine($"Nodes settled: {stats.NodesSettled}; edges examined: {stats.EdgesExamined}; " +
        $"relaxation attempts: {stats.RelaxationAttempts}; improvements: {stats.SuccessfulRelaxations}; " +
        $"stale entries: {stats.StaleQueueEntries}");
    Console.WriteLine(FormattableString.Invariant($"Search elapsed: {stats.Elapsed.TotalMilliseconds:F3} ms"));
    return result.IsReachable ? 0 : 2;
}

static int RunForecast(string[] arguments)
{
    var horizon = 48.0;
    if (arguments.Length > 2 || (arguments.Length == 2 &&
        (!double.TryParse(arguments[1], NumberStyles.Float, CultureInfo.InvariantCulture, out horizon) ||
            !double.IsFinite(horizon) || horizon < 0)))
        return Usage();
    return ForecastDemonstration.Show(horizon);
}

static int Usage()
{
    Console.Error.WriteLine("Usage: Chronos.Cli [example]");
    Console.Error.WriteLine("       Chronos.Cli route <origin-id> <destination-id> <distance|time|fuel>");
    Console.Error.WriteLine("       Chronos.Cli route-astar <origin-id> <destination-id> <distance|time|fuel>");
    Console.Error.WriteLine("       Chronos.Cli route-options [cargo|emergency]");
    Console.Error.WriteLine("       Chronos.Cli routing-compare");
    Console.Error.WriteLine("       Chronos.Cli forecast [horizon-hours]");
    Console.Error.WriteLine("       Chronos.Cli forecast-compare");
    Console.Error.WriteLine("       Chronos.Cli allocate [resource] [horizon-hours] [quantity-quantum]");
    Console.Error.WriteLine("       Chronos.Cli schedule [local-search-budget]");
    Console.Error.WriteLine("       Chronos.Cli infrastructure [budget-credits] [cost-quantum] [horizon-hours]");
    Console.Error.WriteLine("       Chronos.Cli simulate [horizon-hours]");
    Console.Error.WriteLine("       Chronos.Cli pulse-compare");
    Console.Error.WriteLine("       Chronos.Cli benchmark <tier> [repetitions] [seed] [--json]");
    Console.Error.WriteLine("       Chronos.Cli generate <tier> <output.json> [seed]");
    Console.Error.WriteLine("       Chronos.Cli route-json <input.json> [dijkstra|astar]");
    Console.Error.WriteLine("       Chronos.Cli select <tier> [urgency-hours] [uncertainty-0..1] [work-budget]");
    Console.Error.WriteLine("       Chronos.Cli pulse-benchmark [repetitions]");
    Console.Error.WriteLine("       Chronos.Cli schedule-benchmark [tier] [repetitions] [seed] [improvement-attempts]");
    Console.Error.WriteLine("       Resources: food, water, energy, fuel, medicine, rare-minerals, construction-materials");
    Console.Error.WriteLine("Commands use built-in example galaxies.");
    return 1;
}

static int RunAllocation(string[] arguments)
{
    var resource = ResourceType.Food;
    var horizon = 24.0;
    var quantum = 1.0;
    if (arguments.Length > 4 ||
        (arguments.Length >= 2 && !AllocationDemonstration.TryResource(arguments[1], out resource)) ||
        (arguments.Length >= 3 && !AllocationDemonstration.TryQuantity(arguments[2], out horizon)) ||
        (arguments.Length >= 4 && (!AllocationDemonstration.TryQuantity(arguments[3], out quantum) || quantum == 0)))
        return Usage();
    return AllocationDemonstration.Show(resource, horizon, quantum);
}

static int RunSchedule(string[] arguments)
{
    var budget = 64;
    if (arguments.Length > 2 || (arguments.Length == 2 &&
        (!int.TryParse(arguments[1], NumberStyles.None, CultureInfo.InvariantCulture, out budget) || budget < 0)))
        return Usage();
    return SchedulingDemonstration.Show(budget);
}

static int RunInfrastructure(string[] arguments)
{
    var budget = 200.0;
    var quantum = 10.0;
    var horizon = 120.0;
    if (arguments.Length > 4 ||
        (arguments.Length >= 2 && !AllocationDemonstration.TryQuantity(arguments[1], out budget)) ||
        (arguments.Length >= 3 && (!AllocationDemonstration.TryQuantity(arguments[2], out quantum) || quantum == 0)) ||
        (arguments.Length >= 4 && !AllocationDemonstration.TryQuantity(arguments[3], out horizon)))
        return Usage();
    return InfrastructureDemonstration.Show(budget, quantum, horizon);
}
