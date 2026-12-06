using System.Globalization;
using Chronos.Algorithms.Routing;
using Chronos.Core.Examples;
using Chronos.Core.Domain;
using Chronos.Evaluation.Scenarios;

if (args.Length > 0 && (args[0] is "--help" or "-h" or "help"))
{
    Usage();
    return 0;
}
if (args.Length > 0 && args[0] == "interactive")
    return args.Length == 1 ? InteractiveScenarioConsole.Run(Console.In, Console.Out) : Usage();
if (args.Length > 0 && args[0] == "scenario-validate")
    return args.Length == 2 ? ValidateScenario(args[1]) : Usage();
if (args.Length > 0 && args[0] == "scenario-run")
    return RunScenarioFile(args);
if (args.Length > 0 && args[0] == "pulse-preview")
    return PulsePreviewFile(args);
if (args.Length > 0 && args[0] == "import-route-dataset")
    return ImportRouteDataset(args);
if (args.Length > 0 && args[0] == "scenario-export-examples")
    return ExportScenarioExamples(args);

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
if (args.Length > 0 && args[0] == "integrated-benchmark")
    return EvaluationCommands.IntegratedBenchmark(args);
if (args.Length > 0 && args[0] == "pruning-benchmark")
    return EvaluationCommands.PruningBenchmark(args);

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
    Console.Error.WriteLine("       Chronos.Cli interactive");
    Console.Error.WriteLine("       Chronos.Cli scenario-validate <scenario.json>");
    Console.Error.WriteLine("       Chronos.Cli scenario-run <scenario.json> --mode <route|forecast|allocate|schedule|infrastructure|simulate> [arguments]");
    Console.Error.WriteLine("       Chronos.Cli pulse-preview <scenario.json> <event-id> (separate from simulation)");
    Console.Error.WriteLine("       Chronos.Cli import-route-dataset <route-query.json> <scenario.json>");
    Console.Error.WriteLine("       Chronos.Cli scenario-export-examples <directory>");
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
    Console.Error.WriteLine("Legacy demonstration commands use the deterministic example; scenario commands load explicit JSON input.");
    return 1;
}

static int ValidateScenario(string path)
{
    try
    {
        var scenario = ScenarioJson.Load(path);
        Console.WriteLine($"Valid scenario v1 '{scenario.Name}': {scenario.LocationCount} locations, {scenario.RouteCount} routes, " +
            $"{scenario.Spacecraft.Count} ships, {scenario.Missions.Count} missions, {scenario.Infrastructure.Count} infrastructure options, {scenario.Events.Count} events; horizon {scenario.HorizonHours:G17} hours.");
        return 0;
    }
    catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or
        System.Text.Json.JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
    { Console.Error.WriteLine(exception.Message); return 1; }
}

static int RunScenarioFile(string[] arguments)
{
    if (arguments.Length < 4 || arguments[2] != "--mode") return Usage();
    return InteractiveScenarioConsole.RunFile(arguments[1], arguments[3], arguments.Skip(4).ToArray(), Console.Out);
}

static int PulsePreviewFile(string[] arguments)
{
    if (arguments.Length != 3 || !int.TryParse(arguments[2], NumberStyles.None, CultureInfo.InvariantCulture, out var eventId)) return Usage();
    try
    {
        var scenario = ScenarioJson.Load(arguments[1]);
        var result = ScenarioExecutionService.PulsePreview(scenario, eventId);
        var d = result.Diagnostics;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Independent PULSE preview (not SimulationEngine): localized={d.UsedLocalizedRepair}; fallback={d.FallbackReason}; seeded={d.SeededMissions}; affected={d.AffectedMissions}; preserved={d.PreservedMissions}; assigned={result.Plan.Assignments.Count}; utility={result.Plan.TotalMissionUtility:G17}; route score={result.Plan.TotalRouteScore:G17}; elapsed={d.Elapsed.TotalMilliseconds:F3}ms; managed allocated={d.ManagedAllocatedBytes} bytes (not peak memory)."));
        return 0;
    }
    catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or
        System.Text.Json.JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
    { Console.Error.WriteLine(exception.Message); return 1; }
}

static int ImportRouteDataset(string[] arguments)
{
    if (arguments.Length != 3) return Usage();
    try
    {
        var loaded = Chronos.Evaluation.Json.RouteDatasetJson.Load(arguments[1]);
        var scenario = ScenarioJson.ImportRouteDataset(loaded);
        ScenarioJson.SaveAsync(scenario, arguments[2]).GetAwaiter().GetResult();
        Console.WriteLine($"Imported {scenario.LocationCount} locations, {scenario.RouteCount} routes, " +
            $"{scenario.Spacecraft.Count} ships and {scenario.Missions.Count} missions. Legacy input has no events or infrastructure; defaults are empty and horizon is 168 hours.");
        return 0;
    }
    catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or
        System.Text.Json.JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException)
    { Console.Error.WriteLine(exception.Message); return 1; }
}

static int ExportScenarioExamples(string[] arguments)
{
    if (arguments.Length != 2) return Usage();
    try
    {
        Directory.CreateDirectory(arguments[1]);
        foreach (var (name, scenario) in ScenarioExamples.CreateAll())
            ScenarioJson.SaveAsync(scenario, Path.Combine(arguments[1], $"{name}.json")).GetAwaiter().GetResult();
        Console.WriteLine($"Wrote four deterministic Phase 11 examples to {Path.GetFullPath(arguments[1])}");
        return 0;
    }
    catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
    { Console.Error.WriteLine(exception.Message); return 1; }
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
