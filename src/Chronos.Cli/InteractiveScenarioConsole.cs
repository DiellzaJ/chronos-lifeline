using System.Globalization;
using Chronos.Algorithms.Allocation;
using Chronos.Algorithms.Forecasting;
using Chronos.Algorithms.Infrastructure;
using Chronos.Algorithms.Routing;
using Chronos.Algorithms.Scheduling;
using Chronos.Algorithms.Simulation;
using Chronos.Core.Domain;
using Chronos.Core.Examples;
using Chronos.Evaluation.Scenarios;

public static class InteractiveScenarioConsole
{
    public static int Run(TextReader input, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        var example = ExampleGalaxy.Create();
        var workspace = new ScenarioWorkspace(new ScenarioSnapshot("Example galaxy", 42, example.Graph,
            example.Spacecraft, example.Missions, example.Infrastructure, example.Events, 48));
        output.WriteLine("CHRONOS LIFELINE — Scenario Workspace (simulation hours; resources in abstract units)");
        output.WriteLine("Type 'help' for commands. Loading/editing never runs an optimizer automatically.");
        while (true)
        {
            output.Write("chronos> ");
            var line = input.ReadLine();
            if (line is null) return 0;
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) continue;
            try
            {
                switch (parts[0].ToLowerInvariant())
                {
                    case "0": case "exit": case "quit": case "back": return 0;
                    case "help": Help(output); break;
                    case "summary": Summary(workspace, output); break;
                    case "list": List(workspace.Working, parts, output); break;
                    case "show": Show(workspace.Working, parts, output); break;
                    case "route-availability": EditRoute(workspace, parts, output); break;
                    case "mission-cargo": EditMission(workspace, parts, output); break;
                    case "location-population": EditPopulation(workspace, parts, output); break;
                    case "location-strategic": EditStrategic(workspace, parts, output); break;
                    case "route-set": EditRouteMetrics(workspace, parts, output); break;
                    case "resource-set": EditResource(workspace, parts, output); break;
                    case "ship-set": EditShip(workspace, parts, output); break;
                    case "mission-set": EditMissionFields(workspace, parts, output); break;
                    case "infrastructure-set": EditInfrastructure(workspace, parts, output); break;
                    case "infrastructure-effect": EditInfrastructureEffect(workspace, parts, output); break;
                    case "horizon": EditHorizon(workspace, parts, output); break;
                    case "event-remove": RemoveEvent(workspace, parts, output); break;
                    case "event-population": AddPopulationEvent(workspace, parts, output); break;
                    case "event-route": AddRouteEvent(workspace, parts, output); break;
                    case "event-resource": AddResourceEvent(workspace, parts, output); break;
                    case "event-ship": AddShipEvent(workspace, parts, output); break;
                    case "event-mission": AddMissionEvent(workspace, parts, output); break;
                    case "event-colony": AddColonyEvent(workspace, parts, output); break;
                    case "run": RunScenario(workspace, parts, output); break;
                    case "compare": Compare(workspace, parts, output); break;
                    case "pulse-preview": PulsePreview(workspace, parts, output); break;
                    case "save": Save(workspace, parts, output); break;
                    case "load": Load(ref workspace, parts, output); break;
                    case "validate": Validate(parts, output); break;
                    case "import-route-dataset": ImportRouteDataset(ref workspace, parts, output); break;
                    case "reset": Report(workspace.Reset(), output); break;
                    case "clone-baseline": Report(workspace.CloneWorkingAsBaseline(), output); break;
                    default: output.WriteLine("Unknown command. Type 'help'."); break;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidDataException or IOException or
                UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException or OverflowException or
                System.Text.Json.JsonException or FormatException)
            { output.WriteLine($"Error: {ex.Message}"); }
        }
    }

    public static int RunFile(string path, string mode, string[] options, TextWriter output)
    {
        if (mode is not ("route" or "forecast" or "allocate" or "schedule" or "infrastructure" or "simulate"))
        { output.WriteLine("Invalid mode; expected route, forecast, allocate, schedule, infrastructure or simulate."); return 1; }
        try
        {
            var scenario = ScenarioJson.Load(path);
            var fakeInput = new StringReader($"run {mode} {string.Join(' ', options)}\nexit\n");
            return RunLoaded(scenario, fakeInput, output);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or IOException or
            UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException or OverflowException or
            System.Text.Json.JsonException or FormatException)
        { output.WriteLine($"Error: {ex.Message}"); return 1; }
    }

    private static int RunLoaded(ScenarioSnapshot scenario, TextReader input, TextWriter output)
    {
        var workspace = new ScenarioWorkspace(scenario);
        while (input.ReadLine() is { } line)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length > 0 && parts[0] == "run") RunScenario(workspace, parts, output);
        }
        return 0;
    }

    private static void RunScenario(ScenarioWorkspace workspace, string[] p, TextWriter o)
    {
        if (p.Length < 2) { o.WriteLine("Usage: run route|forecast|allocate|schedule|infrastructure|simulate [arguments]"); return; }
        var s = workspace.Working;
        switch (p[1].ToLowerInvariant())
        {
            case "route" when p.Length is 5 or 6:
            {
                if (p.Length == 6 && p[5] != "astar" && p[5] != "dijkstra")
                    throw new ArgumentException("Route solver must be astar or dijkstra.");
                var origin = Int(p[2]); var dest = Int(p[3]);
                var metric = p[4] switch { "distance" => RouteMetric.Distance, "time" => RouteMetric.TravelTime,
                    "fuel" => RouteMetric.FuelConsumption, _ => throw new ArgumentException("Metric must be distance, time or fuel.") };
                var result = ScenarioExecutionService.Route(s, origin, dest, metric, p.Length == 6 && p[5] == "astar");
                workspace.RecordRun(result);
                o.WriteLine($"{(result.IsReachable ? "Reachable" : "Unreachable")}; {metric}; revision {result.GraphRevision}; cost {Fmt(result.TotalCost)}; locations [{string.Join(" -> ", result.LocationIds)}]; routes [{string.Join(",", result.RouteIds)}]; settled {result.Statistics.NodesSettled}; edges {result.Statistics.EdgesExamined}; solver {(p.Length == 6 && p[5] == "astar" ? "A*" : "Dijkstra")}");
                break;
            }
            case "forecast" when p.Length is 4 or 5:
            {
                var result = ScenarioExecutionService.Forecast(s, Int(p[2]), Resource(p[3]), p.Length == 5 ? Number(p[4]) : s.HorizonHours);
                workspace.RecordRun(result);
                o.WriteLine($"Advisory forecast: stockout={Fmt(result.StockoutAtHours)}h; dispatch-by={Fmt(result.LatestDispatchHours)}h; projected stock={Fmt(result.Projection.Stock)}; unmet={Fmt(result.Projection.UnmetDemand)}. No delivery executed.");
                break;
            }
            case "allocate" when p.Length is 3 or 4:
            {
                var result = ScenarioExecutionService.Allocate(s, Resource(p[2]), s.HorizonHours, p.Length == 4 ? Number(p[3]) : 1);
                workspace.RecordRun(result);
                o.WriteLine($"Allocation proposal: complete={result.OptimizationCompleted}; satisfied={result.AllDemandSatisfied}; total cost ticks={result.TotalCostTicks}; route flows={result.RouteFlows.Count}; shortage={Fmt(result.Receipts.Sum(x => x.UnmetQuantity))}. Fleet feasibility is separate; inventories unchanged.");
                foreach (var f in result.RouteFlows) o.WriteLine($"  route {f.RouteId} {f.OriginId}->{f.DestinationId}: {Fmt(f.Quantity)} units");
                break;
            }
            case "schedule" when p.Length == 2:
            {
                var result = ScenarioExecutionService.Schedule(s);
                workspace.RecordRun(result);
                o.WriteLine($"Schedule proposal, greedy baseline: {result.FirstFeasibleBaseline.Assignments.Count} assigned / {result.FirstFeasibleBaseline.Unscheduled.Count} unscheduled. Improved bounded search: {result.Improved.Assignments.Count} / {result.Improved.Unscheduled.Count}; utility={Fmt(result.Improved.TotalMissionUtility)}; route score={Fmt(result.Improved.TotalRouteScore)}; attempts={result.Improved.Statistics.ImprovementAttempts}/{s.Scheduling.MaxImprovementAttempts}.");
                foreach (var assignment in result.Improved.Assignments.OrderBy(x => x.Mission.Id))
                    o.WriteLine($"  mission {assignment.Mission.Id} -> ship {assignment.SpacecraftId}; depart {Fmt(assignment.DepartureHours)}h; arrive {Fmt(assignment.ArrivalHours)}h; routes [{string.Join(",", assignment.DeliveryLeg.RouteIds)}]; reliability {Fmt(assignment.Reliability)}; route search incomplete={assignment.RouteSearchIncomplete}");
                foreach (var u in result.Improved.Unscheduled) o.WriteLine($"  mission {u.Mission.Id}: {u.Reason}");
                break;
            }
            case "infrastructure" when p.Length is 2 or 3:
            {
                var result = ScenarioExecutionService.Infrastructure(s, p.Length == 3 ? Number(p[2]) : 200);
                workspace.RecordRun(result);
                o.WriteLine($"Construction proposal: DP selected {result.DynamicProgramming.Selections.Count}; cost={Fmt(result.DynamicProgramming.ActualConstructionCostCredits)}; benefit={Fmt(result.DynamicProgramming.TotalBenefitPoints)}. Nothing constructed.");
                foreach (var x in result.DynamicProgramming.Selections) o.WriteLine($"  {x.Option.Id}: {x.Option.Name} at {x.Option.LocationId}");
                break;
            }
            case "simulate" when p.Length == 2:
            {
                var result = ScenarioExecutionService.Simulate(s);
                workspace.RecordRun(result);
                o.WriteLine($"Simulation horizon={Fmt(s.HorizonHours)}h: events={result.Statistics.DynamicEventsHandled}; global replans={result.Statistics.GlobalReplans}; completed={result.Statistics.MissionsCompleted}; failed={result.Statistics.MissionsFailed}; shortage={Fmt(result.Statistics.ResourceShortageUnits)}; waste={Fmt(result.Statistics.ResourceWasteUnits)}; illustrative score={Fmt(result.Score.Total)}/100; direct delivery legs only; unsupported positioning assignments={result.Statistics.UnsupportedPositioningAssignments}.");
                foreach (var checkpoint in result.Checkpoints)
                    o.WriteLine($"  event {checkpoint.EventId} ({checkpoint.EventType}) at {Fmt(checkpoint.AtHours)}h: planned {checkpoint.AssignedMissions}, unscheduled {checkpoint.UnscheduledMissions}, graph revision {checkpoint.GraphRevision}");
                if (result.FinalPlan is not null)
                {
                    var currentStates = result.Missions.ToDictionary(x => x.Id, x => x.State);
                    foreach (var item in result.FinalPlan.Unscheduled.Where(x => currentStates.GetValueOrDefault(x.Mission.Id) is MissionState.Pending or MissionState.Assigned))
                        o.WriteLine($"  final mission {item.Mission.Id} remains unscheduled: {item.Reason}");
                }
                o.WriteLine("Simulation uses global scheduler reruns; PULSE remains an independent preview.");
                break;
            }
            default: o.WriteLine("Invalid run command. Type 'help'."); break;
        }
    }

    private static void Compare(ScenarioWorkspace workspace, string[] p, TextWriter o)
    {
        if (p.Length is 4 or 5 && p[1] == "forecast")
        {
            PrintDifferences(workspace, o);
            var horizon = p.Length == 5 ? Number(p[4]) : workspace.Working.HorizonHours;
            var before = ScenarioExecutionService.Forecast(workspace.Baseline, Int(p[2]), Resource(p[3]), horizon);
            var after = ScenarioExecutionService.Forecast(workspace.Working, Int(p[2]), Resource(p[3]), horizon);
            o.WriteLine($"baseline forecast: stockout={Fmt(before.StockoutAtHours)}h; projected={Fmt(before.Projection.Stock)}; unmet={Fmt(before.Projection.UnmetDemand)}");
            o.WriteLine($"working forecast: stockout={Fmt(after.StockoutAtHours)}h; projected={Fmt(after.Projection.Stock)}; unmet={Fmt(after.Projection.UnmetDemand)}");
            return;
        }
        if (p.Length is 3 or 4 && p[1] == "allocate")
        {
            PrintDifferences(workspace, o);
            var quantum = p.Length == 4 ? Number(p[3]) : 1;
            var before = ScenarioExecutionService.Allocate(workspace.Baseline, Resource(p[2]), workspace.Baseline.HorizonHours, quantum);
            var after = ScenarioExecutionService.Allocate(workspace.Working, Resource(p[2]), workspace.Working.HorizonHours, quantum);
            o.WriteLine($"baseline allocation: route flows={before.RouteFlows.Count}; unmet={Fmt(before.Receipts.Sum(x => x.UnmetQuantity))}; cost={before.TotalCostTicks} ticks");
            o.WriteLine($"working allocation: route flows={after.RouteFlows.Count}; unmet={Fmt(after.Receipts.Sum(x => x.UnmetQuantity))}; cost={after.TotalCostTicks} ticks");
            return;
        }
        if (p.Length is 2 or 3 && p[1] == "infrastructure")
        {
            PrintDifferences(workspace, o);
            var budget = p.Length == 3 ? Number(p[2]) : 200;
            var before = ScenarioExecutionService.Infrastructure(workspace.Baseline, budget);
            var after = ScenarioExecutionService.Infrastructure(workspace.Working, budget);
            o.WriteLine($"baseline construction proposal: selected={before.DynamicProgramming.Selections.Count}; cost={Fmt(before.DynamicProgramming.ActualConstructionCostCredits)}; benefit={Fmt(before.DynamicProgramming.TotalBenefitPoints)}");
            o.WriteLine($"working construction proposal: selected={after.DynamicProgramming.Selections.Count}; cost={Fmt(after.DynamicProgramming.ActualConstructionCostCredits)}; benefit={Fmt(after.DynamicProgramming.TotalBenefitPoints)}");
            return;
        }
        if (p.Length == 2 && p[1] is "schedule" or "simulate")
        {
            PrintDifferences(workspace, o);
            if (!Comparable(workspace.Baseline, workspace.Working))
                o.WriteLine("Outcome comparability warning: horizon, scoring weights, or scheduling settings differ.");
            if (p[1] == "schedule")
            {
                var before = ScenarioExecutionService.Schedule(workspace.Baseline).Improved;
                var after = ScenarioExecutionService.Schedule(workspace.Working).Improved;
                o.WriteLine($"baseline schedule: assigned {before.Assignments.Count}; unscheduled {before.Unscheduled.Count}; utility {Fmt(before.TotalMissionUtility)}; route score {Fmt(before.TotalRouteScore)}");
                o.WriteLine($"working schedule: assigned {after.Assignments.Count}; unscheduled {after.Unscheduled.Count}; utility {Fmt(after.TotalMissionUtility)}; route score {Fmt(after.TotalRouteScore)}");
                foreach (var item in after.Unscheduled) o.WriteLine($"  working mission {item.Mission.Id}: {item.Reason}");
            }
            else
            {
                var before = ScenarioExecutionService.Simulate(workspace.Baseline);
                var after = ScenarioExecutionService.Simulate(workspace.Working);
                o.WriteLine($"baseline simulation: completed {before.Statistics.MissionsCompleted}; failed {before.Statistics.MissionsFailed}; shortage {Fmt(before.Statistics.ResourceShortageUnits)}; waste {Fmt(before.Statistics.ResourceWasteUnits)}; illustrative score {Fmt(before.Score.Total)}");
                o.WriteLine($"working simulation: completed {after.Statistics.MissionsCompleted}; failed {after.Statistics.MissionsFailed}; shortage {Fmt(after.Statistics.ResourceShortageUnits)}; waste {Fmt(after.Statistics.ResourceWasteUnits)}; illustrative score {Fmt(after.Score.Total)}; global replans {after.Statistics.GlobalReplans}");
                o.WriteLine("Simulation uses the existing global scheduler rerun and direct-delivery baseline; PULSE is separate.");
            }
            return;
        }
        if (p.Length != 5 || p[1] != "route") { o.WriteLine("Usage: compare route <origin-id> <destination-id> <distance|time|fuel> | compare schedule | compare simulate"); return; }
        PrintDifferences(workspace, o);
        if (!Comparable(workspace.Baseline, workspace.Working))
            o.WriteLine("Outcome comparability warning: horizon, scoring weights, or scheduling settings differ.");
        var metric = p[4] switch { "distance" => RouteMetric.Distance, "time" => RouteMetric.TravelTime,
            "fuel" => RouteMetric.FuelConsumption, _ => throw new ArgumentException("Metric must be distance, time or fuel.") };
        var origin = Int(p[2]); var destination = Int(p[3]);
        PrintRoute("baseline", ScenarioExecutionService.Route(workspace.Baseline, origin, destination, metric), o);
        PrintRoute("working", ScenarioExecutionService.Route(workspace.Working, origin, destination, metric), o);
    }

    private static IReadOnlyList<string> Differences(ScenarioSnapshot a, ScenarioSnapshot b)
    {
        var differences = new List<string>();
        foreach (var n in a.Locations.Join(b.Locations, x => x.Id, x => x.Id, (x, y) => (x, y)))
        {
            if (n.x.Population != n.y.Population) differences.Add($"location {n.x.Id}.population: {n.x.Population} -> {n.y.Population}");
            if (n.x.Name != n.y.Name) differences.Add($"location {n.x.Id}.name: {n.x.Name} -> {n.y.Name}");
            if (n.x.TechnologyLevel != n.y.TechnologyLevel) differences.Add($"location {n.x.Id}.technologyLevel: {n.x.TechnologyLevel} -> {n.y.TechnologyLevel}");
            if (n.x.DefenseLevel != n.y.DefenseLevel) differences.Add($"location {n.x.Id}.defenseLevel: {Fmt(n.x.DefenseLevel)} -> {Fmt(n.y.DefenseLevel)}");
            if (n.x.StrategicImportance != n.y.StrategicImportance) differences.Add($"location {n.x.Id}.strategicImportance: {Fmt(n.x.StrategicImportance)} -> {Fmt(n.y.StrategicImportance)}");
            foreach (var resource in n.x.Resources.Keys.Union(n.y.Resources.Keys).Order())
            {
                var hasA = n.x.Resources.TryGetValue(resource, out var old); var hasB = n.y.Resources.TryGetValue(resource, out var value);
                if (!hasA || !hasB) { differences.Add($"location {n.x.Id}.resource[{resource}]: {(hasA ? "present" : "missing")} -> {(hasB ? "present" : "missing")}"); continue; }
                if (old!.Stock != value!.Stock) differences.Add($"location {n.x.Id}.resource[{resource}].stock: {Fmt(old.Stock)} -> {Fmt(value.Stock)}");
                if (old.StorageCapacity != value.StorageCapacity) differences.Add($"location {n.x.Id}.resource[{resource}].capacity: {Fmt(old.StorageCapacity)} -> {Fmt(value.StorageCapacity)}");
                if (old.ProductionPerHour != value.ProductionPerHour) differences.Add($"location {n.x.Id}.resource[{resource}].productionPerHour: {Fmt(old.ProductionPerHour)} -> {Fmt(value.ProductionPerHour)}");
                if (old.ConsumptionPerHour != value.ConsumptionPerHour) differences.Add($"location {n.x.Id}.resource[{resource}].consumptionPerHour: {Fmt(old.ConsumptionPerHour)} -> {Fmt(value.ConsumptionPerHour)}");
                if (old.IsAvailable != value.IsAvailable) differences.Add($"location {n.x.Id}.resource[{resource}].available: {old.IsAvailable} -> {value.IsAvailable}");
            }
        }
        foreach (var r in a.Routes.Join(b.Routes, x => x.Id, x => x.Id, (x, y) => (x, y)))
        {
            if (r.x.Metrics.IsAvailable != r.y.Metrics.IsAvailable) differences.Add($"route {r.x.Id}.available: {r.x.Metrics.IsAvailable} -> {r.y.Metrics.IsAvailable}");
            if (r.x.Metrics.Distance != r.y.Metrics.Distance) differences.Add($"route {r.x.Id}.distance: {Fmt(r.x.Metrics.Distance)} -> {Fmt(r.y.Metrics.Distance)}");
            if (r.x.Metrics.TravelTimeHours != r.y.Metrics.TravelTimeHours) differences.Add($"route {r.x.Id}.travelTimeHours: {Fmt(r.x.Metrics.TravelTimeHours)} -> {Fmt(r.y.Metrics.TravelTimeHours)}");
            if (r.x.Metrics.Risk != r.y.Metrics.Risk) differences.Add($"route {r.x.Id}.risk: {Fmt(r.x.Metrics.Risk)} -> {Fmt(r.y.Metrics.Risk)}");
            if (r.x.Metrics.FuelConsumption != r.y.Metrics.FuelConsumption) differences.Add($"route {r.x.Id}.fuel: {Fmt(r.x.Metrics.FuelConsumption)} -> {Fmt(r.y.Metrics.FuelConsumption)}");
            if (r.x.Metrics.MaximumCapacity != r.y.Metrics.MaximumCapacity) differences.Add($"route {r.x.Id}.capacity: {Fmt(r.x.Metrics.MaximumCapacity)} -> {Fmt(r.y.Metrics.MaximumCapacity)}");
            if (r.x.Metrics.Reliability != r.y.Metrics.Reliability) differences.Add($"route {r.x.Id}.reliability: {Fmt(r.x.Metrics.Reliability)} -> {Fmt(r.y.Metrics.Reliability)}");
        }
        foreach (var ship in a.Spacecraft.Join(b.Spacecraft, x => x.Id, x => x.Id, (x, y) => (x, y)))
        {
            if (ship.x.CargoCapacity != ship.y.CargoCapacity) differences.Add($"ship {ship.x.Id}.cargoCapacity: {Fmt(ship.x.CargoCapacity)} -> {Fmt(ship.y.CargoCapacity)}");
            if (ship.x.CurrentFuel != ship.y.CurrentFuel) differences.Add($"ship {ship.x.Id}.currentFuel: {Fmt(ship.x.CurrentFuel)} -> {Fmt(ship.y.CurrentFuel)}");
            if (ship.x.AvailableAtHours != ship.y.AvailableAtHours) differences.Add($"ship {ship.x.Id}.availableAtHours: {Fmt(ship.x.AvailableAtHours)} -> {Fmt(ship.y.AvailableAtHours)}");
            if (ship.x.Capabilities != ship.y.Capabilities) differences.Add($"ship {ship.x.Id}.capabilities: {ship.x.Capabilities} -> {ship.y.Capabilities}");
            if (ship.x.FuelCapacity != ship.y.FuelCapacity) differences.Add($"ship {ship.x.Id}.fuelCapacity: {Fmt(ship.x.FuelCapacity)} -> {Fmt(ship.y.FuelCapacity)}");
            if (ship.x.Reliability != ship.y.Reliability) differences.Add($"ship {ship.x.Id}.reliability: {Fmt(ship.x.Reliability)} -> {Fmt(ship.y.Reliability)}");
            if (ship.x.LocationId != ship.y.LocationId) differences.Add($"ship {ship.x.Id}.locationId: {ship.x.LocationId} -> {ship.y.LocationId}");
        }
        foreach (var m in a.Missions.Join(b.Missions, x => x.Id, x => x.Id, (x, y) => (x, y)))
        {
            if (m.x.CargoAmount != m.y.CargoAmount) differences.Add($"mission {m.x.Id}.cargoAmount: {Fmt(m.x.CargoAmount)} -> {Fmt(m.y.CargoAmount)}");
            if (m.x.DeadlineHours != m.y.DeadlineHours) differences.Add($"mission {m.x.Id}.deadlineHours: {Fmt(m.x.DeadlineHours)} -> {Fmt(m.y.DeadlineHours)}");
            if (m.x.Priority != m.y.Priority) differences.Add($"mission {m.x.Id}.priority: {m.x.Priority} -> {m.y.Priority}");
            if (m.x.OriginId != m.y.OriginId) differences.Add($"mission {m.x.Id}.originId: {m.x.OriginId} -> {m.y.OriginId}");
            if (m.x.DestinationId != m.y.DestinationId) differences.Add($"mission {m.x.Id}.destinationId: {m.x.DestinationId} -> {m.y.DestinationId}");
            if (m.x.CargoType != m.y.CargoType) differences.Add($"mission {m.x.Id}.cargoType: {m.x.CargoType} -> {m.y.CargoType}");
            if (m.x.Importance != m.y.Importance) differences.Add($"mission {m.x.Id}.importance: {Fmt(m.x.Importance)} -> {Fmt(m.y.Importance)}");
            if (m.x.RequiredCapabilities != m.y.RequiredCapabilities) differences.Add($"mission {m.x.Id}.requiredCapabilities: {m.x.RequiredCapabilities} -> {m.y.RequiredCapabilities}");
        }
        foreach (var item in a.Infrastructure.Join(b.Infrastructure, x => x.Id, x => x.Id, (x, y) => (x, y)))
        {
            if (item.x.ConstructionCost != item.y.ConstructionCost) differences.Add($"infrastructure {item.x.Id}.cost: {Fmt(item.x.ConstructionCost)} -> {Fmt(item.y.ConstructionCost)}");
            if (item.x.ConstructionTimeHours != item.y.ConstructionTimeHours) differences.Add($"infrastructure {item.x.Id}.constructionHours: {Fmt(item.x.ConstructionTimeHours)} -> {Fmt(item.y.ConstructionTimeHours)}");
            if (item.x.StrategicValue != item.y.StrategicValue) differences.Add($"infrastructure {item.x.Id}.strategicValue: {Fmt(item.x.StrategicValue)} -> {Fmt(item.y.StrategicValue)}");
            foreach (var type in item.x.ProductionChangePerHour.Keys.Union(item.y.ProductionChangePerHour.Keys).Order())
            {
                var oldValue = item.x.ProductionChangePerHour.GetValueOrDefault(type);
                var newValue = item.y.ProductionChangePerHour.GetValueOrDefault(type);
                if (oldValue != newValue) differences.Add($"infrastructure {item.x.Id}.production[{type}]: {Fmt(oldValue)} -> {Fmt(newValue)}");
            }
        }
        if (a.HorizonHours != b.HorizonHours) differences.Add($"horizonHours: {Fmt(a.HorizonHours)} -> {Fmt(b.HorizonHours)}");
        foreach (var item in a.Events.Join(b.Events, x => x.Id, x => x.Id, (x, y) => (x, y)))
            if (!System.Text.Json.JsonSerializer.Serialize(item.x, item.x.GetType()).Equals(
                    System.Text.Json.JsonSerializer.Serialize(item.y, item.y.GetType()), StringComparison.Ordinal))
                differences.Add($"event {item.x.Id}.payload: {System.Text.Json.JsonSerializer.Serialize(item.x, item.x.GetType())} -> {System.Text.Json.JsonSerializer.Serialize(item.y, item.y.GetType())}");
        AddMembershipChanges("location", a.Locations.Select(x => x.Id), b.Locations.Select(x => x.Id), differences);
        AddMembershipChanges("route", a.Routes.Select(x => x.Id), b.Routes.Select(x => x.Id), differences);
        AddMembershipChanges("ship", a.Spacecraft.Select(x => x.Id), b.Spacecraft.Select(x => x.Id), differences);
        AddMembershipChanges("mission", a.Missions.Select(x => x.Id), b.Missions.Select(x => x.Id), differences);
        AddMembershipChanges("infrastructure", a.Infrastructure.Select(x => x.Id), b.Infrastructure.Select(x => x.Id), differences);
        AddMembershipChanges("event", a.Events.Select(x => x.Id), b.Events.Select(x => x.Id), differences);
        if (a.Scheduling.MaxImprovementAttempts != b.Scheduling.MaxImprovementAttempts)
            differences.Add($"scheduling.maxImprovementAttempts: {a.Scheduling.MaxImprovementAttempts} -> {b.Scheduling.MaxImprovementAttempts}");
        if (a.Scheduling.MinimumReliability != b.Scheduling.MinimumReliability)
            differences.Add($"scheduling.minimumReliability: {Fmt(a.Scheduling.MinimumReliability)} -> {Fmt(b.Scheduling.MinimumReliability)}");
        if (a.Scheduling.Objective.DistanceWeight != b.Scheduling.Objective.DistanceWeight || a.Scheduling.Objective.TimeWeight != b.Scheduling.Objective.TimeWeight ||
            a.Scheduling.Objective.FuelWeight != b.Scheduling.Objective.FuelWeight || a.Scheduling.Objective.RiskWeight != b.Scheduling.Objective.RiskWeight)
            differences.Add("scheduling.routeObjective.weights changed");
        if (a.Scheduling.RouteSearch.MaxLabelsPerVertex != b.Scheduling.RouteSearch.MaxLabelsPerVertex ||
            a.Scheduling.RouteSearch.MaxGeneratedLabels != b.Scheduling.RouteSearch.MaxGeneratedLabels ||
            a.Scheduling.RouteSearch.MaxExpandedLabels != b.Scheduling.RouteSearch.MaxExpandedLabels ||
            a.Scheduling.RouteSearch.MaxRoutes != b.Scheduling.RouteSearch.MaxRoutes ||
            a.Scheduling.RouteSearch.UseDominance != b.Scheduling.RouteSearch.UseDominance ||
            a.Scheduling.RouteSearch.UseAStar != b.Scheduling.RouteSearch.UseAStar)
            differences.Add("scheduling.routeSearch settings changed");
        if (a.Scoring.PopulationWeight != b.Scoring.PopulationWeight || a.Scoring.ResourceSecurityWeight != b.Scoring.ResourceSecurityWeight ||
            a.Scoring.MissionCompletionWeight != b.Scoring.MissionCompletionWeight || a.Scoring.ReliabilityWeight != b.Scoring.ReliabilityWeight)
            differences.Add("scoring.weights changed");
        return differences.Order(StringComparer.Ordinal).ToArray();
    }

    private static void AddMembershipChanges(string kind, IEnumerable<int> oldIds, IEnumerable<int> newIds, List<string> changes)
    {
        var oldSet = oldIds.ToHashSet(); var newSet = newIds.ToHashSet();
        foreach (var id in oldSet.Except(newSet).Order()) changes.Add($"{kind} {id}: removed");
        foreach (var id in newSet.Except(oldSet).Order()) changes.Add($"{kind} {id}: added");
    }

    private static void PrintDifferences(ScenarioWorkspace workspace, TextWriter o)
    {
        var changed = Differences(workspace.Baseline, workspace.Working);
        o.WriteLine($"Input differences: {changed.Count}");
        foreach (var item in changed) o.WriteLine($"  {item}");
    }

    private static bool Comparable(ScenarioSnapshot a, ScenarioSnapshot b) => a.HorizonHours == b.HorizonHours &&
        a.Scheduling.MaxImprovementAttempts == b.Scheduling.MaxImprovementAttempts &&
        a.Scheduling.MinimumReliability == b.Scheduling.MinimumReliability &&
        a.Scheduling.Objective.DistanceWeight == b.Scheduling.Objective.DistanceWeight &&
        a.Scheduling.Objective.TimeWeight == b.Scheduling.Objective.TimeWeight &&
        a.Scheduling.Objective.FuelWeight == b.Scheduling.Objective.FuelWeight &&
        a.Scheduling.Objective.RiskWeight == b.Scheduling.Objective.RiskWeight &&
        a.Scheduling.Objective.DistanceScale == b.Scheduling.Objective.DistanceScale &&
        a.Scheduling.Objective.TimeScaleHours == b.Scheduling.Objective.TimeScaleHours &&
        a.Scheduling.Objective.FuelScale == b.Scheduling.Objective.FuelScale &&
        a.Scheduling.Objective.RiskScale == b.Scheduling.Objective.RiskScale &&
        a.Scheduling.RouteSearch.MaxLabelsPerVertex == b.Scheduling.RouteSearch.MaxLabelsPerVertex &&
        a.Scheduling.RouteSearch.MaxGeneratedLabels == b.Scheduling.RouteSearch.MaxGeneratedLabels &&
        a.Scheduling.RouteSearch.MaxExpandedLabels == b.Scheduling.RouteSearch.MaxExpandedLabels &&
        a.Scheduling.RouteSearch.MaxRoutes == b.Scheduling.RouteSearch.MaxRoutes &&
        a.Scheduling.RouteSearch.UseDominance == b.Scheduling.RouteSearch.UseDominance &&
        a.Scheduling.RouteSearch.UseAStar == b.Scheduling.RouteSearch.UseAStar &&
        a.Scoring.PopulationWeight == b.Scoring.PopulationWeight &&
        a.Scoring.ResourceSecurityWeight == b.Scoring.ResourceSecurityWeight &&
        a.Scoring.MissionCompletionWeight == b.Scoring.MissionCompletionWeight &&
        a.Scoring.ReliabilityWeight == b.Scoring.ReliabilityWeight;

    private static void PulsePreview(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 2 || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        { o.WriteLine("Usage: pulse-preview <event-id>"); return; }
        var result = ScenarioExecutionService.PulsePreview(w.Working, id);
        var d = result.Diagnostics;
        o.WriteLine($"Independent PULSE preview (not SimulationEngine): {(d.UsedLocalizedRepair ? "localized" : "fallback")}; reason={d.FallbackReason}; seeded={d.SeededMissions}; affected={d.AffectedMissions}; preserved={d.PreservedMissions}; assigned={result.Plan.Assignments.Count}; utility={Fmt(result.Plan.TotalMissionUtility)}; route score={Fmt(result.Plan.TotalRouteScore)}; elapsed={d.Elapsed.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture)}ms; managed allocation={d.ManagedAllocatedBytes} bytes (not peak memory).");
    }

    private static void EditRoute(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 3 || !bool.TryParse(p[2], out var available)) { o.WriteLine("Usage: route-availability <route-id> <true|false>"); return; }
        var old = w.Working.GetRoute(Int(p[1])); var m = old.Metrics;
        Report(w.UpdateRoute(new Route(old.Id, old.OriginId, old.DestinationId,
            new RouteMetrics(m.Distance, m.TravelTimeHours, m.FuelConsumption, m.Risk, m.MaximumCapacity,
                m.Reliability, available), old.IsWormhole)), o);
    }

    private static void EditMission(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 3) { o.WriteLine("Usage: mission-cargo <mission-id> <positive-resource-units>"); return; }
        var old = w.Working.Missions.Single(x => x.Id == Int(p[1]));
        Report(w.UpdateMission(new Mission(old.Id, old.OriginId, old.DestinationId, old.CargoType,
            Number(p[2]), old.DeadlineHours, old.Priority, old.Importance, old.RequiredCapabilities, old.State)), o);
    }

    private static void EditPopulation(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 3 || !long.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out var population) || population < 0)
        { o.WriteLine("Usage: location-population <location-id> <nonnegative-population>"); return; }
        var old = w.Working.GetLocation(Int(p[1]));
        Report(w.UpdateLocation(new Location(old.Id, old.Name, old.Kind, old.Position, population,
            old.TechnologyLevel, old.DefenseLevel, old.StrategicImportance, old.Resources.Values)), o);
    }

    private static void EditStrategic(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 3) { o.WriteLine("Usage: location-strategic <location-id> <nonnegative-importance>"); return; }
        var old = w.Working.GetLocation(Int(p[1]));
        Report(w.UpdateLocation(new Location(old.Id, old.Name, old.Kind, old.Position, old.Population,
            old.TechnologyLevel, old.DefenseLevel, Number(p[2]), old.Resources.Values)), o);
    }

    private static void EditRouteMetrics(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 9 || !bool.TryParse(p[8], out var available))
        { o.WriteLine("Usage: route-set <id> <distance> <time-hours> <fuel> <risk-0..1> <capacity> <reliability-0..1> <available>"); return; }
        var old = w.Working.GetRoute(Int(p[1]));
        var metrics = new RouteMetrics(Number(p[2]), Number(p[3]), Number(p[4]), Probability(p[5]),
            Number(p[6]), Probability(p[7]), available);
        Report(w.UpdateRoute(new Route(old.Id, old.OriginId, old.DestinationId, metrics, old.IsWormhole)), o);
    }

    private static void EditResource(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 7) { o.WriteLine("Usage: resource-set <location-id> <resource> <stock> <capacity> <production/hour> <consumption/hour>"); return; }
        var location = w.Working.GetLocation(Int(p[1])); var type = Resource(p[2]);
        if (!location.Resources.TryGetValue(type, out var old)) throw new ArgumentException($"Location does not model {type}.");
        var changed = new ResourceInventory(type, Number(p[3]), Number(p[4]), Number(p[5]), Number(p[6]), old.Importance, old.IsAvailable);
        Report(w.UpdateLocation(new Location(location.Id, location.Name, location.Kind, location.Position,
            location.Population, location.TechnologyLevel, location.DefenseLevel, location.StrategicImportance,
            location.Resources.Values.Where(x => x.Type != type).Append(changed))), o);
    }

    private static void EditShip(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length is not (5 or 6)) { o.WriteLine("Usage: ship-set <ship-id> <cargo-capacity> <current-fuel> <available-at-hours> [capabilities]"); return; }
        var old = w.Working.Spacecraft.Single(x => x.Id == Int(p[1]));
        Report(w.UpdateSpacecraft(new Spacecraft(old.Id, old.Name, old.LocationId, Number(p[2]), old.FuelCapacity,
            Number(p[3]), old.Speed, Number(p[4]), old.Reliability, old.OperatingCostPerHour,
            p.Length == 6 ? Capabilities(p[5]) : old.Capabilities)), o);
    }

    private static void EditMissionFields(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length is not (5 or 9))
        { o.WriteLine("Usage: mission-set <id> <priority> <deadline-hours> <cargo-units> OR mission-set <id> <origin> <destination> <resource> <amount> <deadline> <priority> <capabilities>"); return; }
        var old = w.Working.Missions.Single(x => x.Id == Int(p[1]));
        Mission replacement;
        if (p.Length == 5)
            replacement = new Mission(old.Id, old.OriginId, old.DestinationId, old.CargoType,
                Number(p[4]), Number(p[3]), Int(p[2]), old.Importance, old.RequiredCapabilities, old.State);
        else
            replacement = new Mission(old.Id, Int(p[2]), Int(p[3]), Resource(p[4]), Number(p[5]),
                Number(p[6]), Int(p[7]), old.Importance, Capabilities(p[8]), old.State);
        Report(w.UpdateMission(replacement), o);
    }

    private static void EditInfrastructure(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length is not (4 or 7)) { o.WriteLine("Usage: infrastructure-set <id> <cost-credits> <construction-hours> [population-impact technology-impact strategic-value]"); return; }
        var old = w.Working.Infrastructure.Single(x => x.Id == Int(p[1]));
        Report(w.UpdateInfrastructure(new Infrastructure(old.Id, old.Name, old.LocationId, old.Kind,
            Number(p[2]), Number(p[3]), p.Length == 7 ? Signed(p[4]) : old.PopulationImpact,
            p.Length == 7 ? Signed(p[5]) : old.TechnologyImpact,
            p.Length == 7 ? Number(p[6]) : old.StrategicValue,
            old.ProductionChangePerHour)), o);
    }

    private static void EditInfrastructureEffect(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 4) { o.WriteLine("Usage: infrastructure-effect <id> <resource> <production-change-per-hour>"); return; }
        var old = w.Working.Infrastructure.Single(x => x.Id == Int(p[1]));
        var changes = old.ProductionChangePerHour.ToDictionary(x => x.Key, x => x.Value);
        changes[Resource(p[2])] = Signed(p[3]);
        Report(w.UpdateInfrastructure(new Infrastructure(old.Id, old.Name, old.LocationId, old.Kind,
            old.ConstructionCost, old.ConstructionTimeHours, old.PopulationImpact, old.TechnologyImpact,
            old.StrategicValue, changes)), o);
    }

    private static void EditHorizon(ScenarioWorkspace w, string[] p, TextWriter o)
    { if (p.Length != 2) { o.WriteLine("Usage: horizon <simulation-hours>"); return; } Report(w.SetHorizon(Number(p[1])), o); }
    private static void RemoveEvent(ScenarioWorkspace w, string[] p, TextWriter o)
    { if (p.Length != 2) { o.WriteLine("Usage: event-remove <event-id>"); return; } Report(w.RemoveEvent(Int(p[1])), o); }
    private static void AddPopulationEvent(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 5) { o.WriteLine("Usage: event-population <event-id> <hour> <location-id> <new-population>"); return; }
        if (!long.TryParse(p[4], NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 0) throw new ArgumentException("Population must be a nonnegative integer.");
        Report(w.AddEvent(new PopulationChangedEvent(Int(p[1]), Number(p[2]), 0.5, Int(p[3]), count)), o);
    }
    private static void AddRouteEvent(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 5 || !bool.TryParse(p[4], out var available)) { o.WriteLine("Usage: event-route <event-id> <hour> <route-id> <true|false>"); return; }
        var route = w.Working.GetRoute(Int(p[3])); var m = route.Metrics;
        var replacement = new RouteMetrics(m.Distance, m.TravelTimeHours, m.FuelConsumption, m.Risk, m.MaximumCapacity, m.Reliability, available);
        Report(w.AddEvent(new RouteChangedEvent(Int(p[1]), Number(p[2]), available ? 0.5 : 1,
            route.Id, available ? RouteChangeReason.Restored : RouteChangeReason.Blocked, replacement)), o);
    }
    private static void AddResourceEvent(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 6) { o.WriteLine("Usage: event-resource <event-id> <hour> <location-id> <resource> <new-stock>"); return; }
        var location = w.Working.GetLocation(Int(p[3])); var type = Resource(p[4]);
        if (!location.Resources.TryGetValue(type, out var old)) throw new ArgumentException($"Location does not model {type}.");
        var changed = new ResourceInventory(type, Number(p[5]), old.StorageCapacity, old.ProductionPerHour, old.ConsumptionPerHour, old.Importance, old.IsAvailable);
        Report(w.AddEvent(new ResourceChangedEvent(Int(p[1]), Number(p[2]), 1, location.Id, changed)), o);
    }
    private static void AddShipEvent(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 5 || !Enum.TryParse<ShipIncident>(p[4], true, out var incident) || !Enum.IsDefined(incident))
        { o.WriteLine("Usage: event-ship <event-id> <hour> <ship-id> <Destroyed|MechanicalFailure>"); return; }
        Report(w.AddEvent(new ShipIncidentEvent(Int(p[1]), Number(p[2]), 1, Int(p[3]), incident)), o);
    }
    private static void AddMissionEvent(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 10) { o.WriteLine("Usage: event-mission <event-id> <hour> <mission-id> <origin> <destination> <resource> <amount> <deadline> <priority>"); return; }
        var mission = new Mission(Int(p[3]), Int(p[4]), Int(p[5]), Resource(p[6]), Number(p[7]), Number(p[8]), Int(p[9]), 1);
        Report(w.AddEvent(new MissionGeneratedEvent(Int(p[1]), Number(p[2]), 1, mission)), o);
    }
    private static void AddColonyEvent(ScenarioWorkspace w, string[] p, TextWriter o)
    {
        if (p.Length != 6 || !long.TryParse(p[5], NumberStyles.None, CultureInfo.InvariantCulture, out var population) || population < 0)
        { o.WriteLine("Usage: event-colony <event-id> <hour> <new-location-id> <name> <population>"); return; }
        var colony = new Location(Int(p[3]), p[4], LocationKind.Colony, default, population, 0, 0, 0, []);
        Report(w.AddEvent(new ColonyDiscoveredEvent(Int(p[1]), Number(p[2]), 0.8, colony)), o);
    }

    private static void List(ScenarioSnapshot s, string[] p, TextWriter o)
    {
        if (p.Length is < 2 or > 5) { o.WriteLine("Usage: list locations|routes|ships|missions|infrastructure|events [offset] [page-size] [text-filter]"); return; }
        var offset = p.Length >= 3 ? Int(p[2]) : 0; var size = p.Length >= 4 ? Int(p[3]) : 20;
        if (offset < 0 || size <= 0) throw new ArgumentOutOfRangeException(nameof(offset), "Offset must be nonnegative and page size positive.");
        var filter = p.Length == 5 ? p[4] : null;
        IEnumerable<string> lines = p[1] switch
        {
            "locations" => s.Locations.Select(x => $"{x.Id}: {x.Name} ({x.Kind}), population {x.Population}"),
            "routes" => s.Routes.Select(x => $"{x.Id}: {x.OriginId}->{x.DestinationId}, available {x.Metrics.IsAvailable}, time {Fmt(x.Metrics.TravelTimeHours)}h"),
            "ships" => s.Spacecraft.Select(x => $"{x.Id}: {x.Name} at {x.LocationId}, cargo {Fmt(x.CargoCapacity)}, fuel {Fmt(x.CurrentFuel)}/{Fmt(x.FuelCapacity)}"),
            "missions" => s.Missions.Select(x => $"{x.Id}: {x.OriginId}->{x.DestinationId}, {Fmt(x.CargoAmount)} {x.CargoType}, deadline {Fmt(x.DeadlineHours)}h"),
            "infrastructure" => s.Infrastructure.Select(x => $"{x.Id}: {x.Name} at {x.LocationId}; cost {Fmt(x.ConstructionCost)} credits"),
            "events" => s.Events.Select(x => $"{x.Id}: {x.GetType().Name} at {Fmt(x.OccursAtHours)}h"),
            _ => Array.Empty<string>()
        };
        if (p[1] is not ("locations" or "routes" or "ships" or "missions" or "infrastructure" or "events"))
        { o.WriteLine("Unknown entity type."); return; }
        if (filter is not null) lines = lines.Where(line => line.Contains(filter, StringComparison.OrdinalIgnoreCase));
        foreach (var line in lines.Skip(offset).Take(size)) o.WriteLine(line);
    }

    private static void Show(ScenarioSnapshot s, string[] p, TextWriter o)
    {
        if (p.Length != 3) { o.WriteLine("Usage: show location|route|ship|mission|infrastructure|event <id>"); return; }
        var id = Int(p[2]);
        switch (p[1])
        {
            case "location": var l = s.GetLocation(id); o.WriteLine($"{l.Id}: {l.Name}; {l.Kind}; population {l.Population}; tech {l.TechnologyLevel}; defense {Fmt(l.DefenseLevel)}; strategic {Fmt(l.StrategicImportance)}; resources {string.Join(", ", l.Resources.Values.OrderBy(x => x.Type).Select(x => $"{x.Type}={Fmt(x.Stock)}/{Fmt(x.StorageCapacity)} stock/cap, +{Fmt(x.ProductionPerHour)} -{Fmt(x.ConsumptionPerHour)}/h"))}"); break;
            case "route": var r = s.GetRoute(id); o.WriteLine($"{r.Id}: {r.OriginId}->{r.DestinationId}; available {r.Metrics.IsAvailable}; distance {Fmt(r.Metrics.Distance)}; travel {Fmt(r.Metrics.TravelTimeHours)}h; fuel {Fmt(r.Metrics.FuelConsumption)}; capacity {Fmt(r.Metrics.MaximumCapacity)}; risk {Fmt(r.Metrics.Risk)}; reliability {Fmt(r.Metrics.Reliability)}"); break;
            case "ship": var ship = s.Spacecraft.Single(x => x.Id == id); o.WriteLine($"{ship.Id}: {ship.Name}; location {ship.LocationId}; cargo {Fmt(ship.CargoCapacity)}; fuel {Fmt(ship.CurrentFuel)}/{Fmt(ship.FuelCapacity)}; available {Fmt(ship.AvailableAtHours)}h; caps {ship.Capabilities}"); break;
            case "mission": var m = s.Missions.Single(x => x.Id == id); o.WriteLine($"{m.Id}: {m.OriginId}->{m.DestinationId}; {Fmt(m.CargoAmount)} {m.CargoType}; deadline {Fmt(m.DeadlineHours)}h; priority {m.Priority}; importance {Fmt(m.Importance)}; state {m.State}"); break;
            case "infrastructure": var i = s.Infrastructure.Single(x => x.Id == id); o.WriteLine($"{i.Id}: {i.Name} at {i.LocationId}; {i.Kind}; cost {Fmt(i.ConstructionCost)} credits; build {Fmt(i.ConstructionTimeHours)}h; benefit {Fmt(i.StrategicValue)}; production changes {string.Join(",", i.ProductionChangePerHour.Select(x => $"{x.Key}:{Fmt(x.Value)}/h"))}"); break;
            case "event": var e = s.Events.Single(x => x.Id == id); o.WriteLine($"{e.Id}: {e.GetType().Name} at {Fmt(e.OccursAtHours)}h; severity {Fmt(e.Severity)}; payload {System.Text.Json.JsonSerializer.Serialize(e, e.GetType())}"); break;
            default: o.WriteLine("Unknown entity type."); break;
        }
    }

    private static void Summary(ScenarioWorkspace w, TextWriter o)
    {
        var s = w.Working;
        o.WriteLine($"Scenario '{s.Name}', seed {s.Seed?.ToString(CultureInfo.InvariantCulture) ?? "none"}, revision {w.Revision}, dirty={w.IsDirty}, horizon {Fmt(s.HorizonHours)}h");
        o.WriteLine($"Locations {s.LocationCount}; routes {s.RouteCount} ({s.Routes.Count(x => x.Metrics.IsAvailable)} available); ships {s.Spacecraft.Count}; missions {s.Missions.Count}; infrastructure {s.Infrastructure.Count}; events {s.Events.Count}");
    }

    private static void Save(ScenarioWorkspace w, string[] p, TextWriter o)
    { if (p.Length != 2) { o.WriteLine("Usage: save <file.json>"); return; } ScenarioJson.SaveAsync(w.Working, p[1]).GetAwaiter().GetResult(); o.WriteLine($"Saved scenario to {Path.GetFullPath(p[1])}"); }
    private static void Load(ref ScenarioWorkspace w, string[] p, TextWriter o)
    { if (p.Length != 2) { o.WriteLine("Usage: load <file.json>"); return; } w = new ScenarioWorkspace(ScenarioJson.Load(p[1])); Summary(w, o); }
    private static void Validate(string[] p, TextWriter o)
    { if (p.Length != 2) { o.WriteLine("Usage: validate <file.json>"); return; } var s = ScenarioJson.Load(p[1]); o.WriteLine($"Valid scenario v1: {s.LocationCount} locations, {s.RouteCount} routes, {s.Events.Count} events"); }
    private static void ImportRouteDataset(ref ScenarioWorkspace w, string[] p, TextWriter o)
    { if (p.Length != 2) { o.WriteLine("Usage: import-route-dataset <route-query.json>"); return; } var routeData = Chronos.Evaluation.Json.RouteDatasetJson.Load(p[1]); w = new ScenarioWorkspace(ScenarioJson.ImportRouteDataset(routeData)); o.WriteLine("Imported graph/ships/missions. Legacy route JSON has no infrastructure/events; those collections are empty. Default horizon is 168 hours."); }

    private static void PrintRoute(string label, RouteSearchResult r, TextWriter o) => o.WriteLine($"{label}: reachable={r.IsReachable}, cost={Fmt(r.TotalCost)}, routes=[{string.Join(",", r.RouteIds)}], settled={r.Statistics.NodesSettled}, edges={r.Statistics.EdgesExamined}");
    private static void Report(ScenarioEditResult r, TextWriter o) => o.WriteLine(r.Succeeded ? $"Updated; revision {r.Revision}." : $"Edit rejected; revision unchanged ({r.Revision}): {r.Error}");
    private static int Int(string x) => int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : throw new ArgumentException($"Invalid integer '{x}'.");
    private static double Number(string x) => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) && v >= 0 ? v : throw new ArgumentException($"Expected a finite nonnegative invariant-culture number, got '{x}'.");
    private static double Signed(string x) => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : throw new ArgumentException($"Expected a finite invariant-culture number, got '{x}'.");
    private static double Probability(string x) { var v = Number(x); return v <= 1 ? v : throw new ArgumentException("Probability must be in [0,1]."); }
    private static ShipCapabilities Capabilities(string x)
    {
        const ShipCapabilities all = ShipCapabilities.Refrigerated | ShipCapabilities.Medical | ShipCapabilities.HazardShielding;
        if (!Enum.TryParse<ShipCapabilities>(x, true, out var value) || (value & ~all) != 0)
            throw new ArgumentException($"Invalid capabilities '{x}'. Use None or a comma-separated known set.");
        return value;
    }
    private static ResourceType Resource(string x) => Enum.TryParse<ResourceType>(x.Replace("-", "", StringComparison.Ordinal), true, out var v) && Enum.IsDefined(v) ? v : throw new ArgumentException($"Unknown resource '{x}'.");
    private static string Fmt(double? x) => x?.ToString("G17", CultureInfo.InvariantCulture) ?? "none";
    private static void Help(TextWriter o)
    {
        o.WriteLine("summary | list <type> [offset] [page-size] [text-filter] | show <type> <id> | route-availability <id> <true|false> | mission-cargo <id> <units>");
        o.WriteLine("location-population <id> <count> | resource-set <location> <type> <stock> <capacity> <production> <consumption> | ship-set <id> <cargo> <fuel> <available-hour>");
        o.WriteLine("location-strategic <id> <importance> | route-set <id> <distance> <time> <fuel> <risk> <capacity> <reliability> <available>");
        o.WriteLine("ship-set accepts optional capabilities; mission-set <id> <origin> <dest> <resource> <amount> <deadline> <priority> <capabilities> | infrastructure-set <id> <cost> <build-hour> [population tech strategic] | infrastructure-effect <id> <resource> <units/hour> | horizon <hours>");
        o.WriteLine("run route <from> <to> <distance|time|fuel> [astar] | run forecast <location> <resource> [horizon-hours]");
        o.WriteLine("run allocate <resource> [quantity-quantum] | run schedule | run infrastructure [budget] | run simulate");
        o.WriteLine("compare route <from> <to> <distance|time|fuel> | compare schedule | compare simulate | pulse-preview <event-id> (separate from simulation)");
        o.WriteLine("compare forecast <location> <resource> [horizon] | compare allocate <resource> [quantum] | compare infrastructure [budget]");
        o.WriteLine("event-population <id> <hour> <location> <population> | event-route <id> <hour> <route> <available> | event-resource <id> <hour> <location> <resource> <stock>");
        o.WriteLine("event-ship <id> <hour> <ship> <Destroyed|MechanicalFailure> | event-mission <event> <hour> <mission> <origin> <dest> <resource> <amount> <deadline> <priority> | event-colony <event> <hour> <location> <name> <population> | event-remove <id>");
        o.WriteLine("save <file> | load <file> | validate <file> | import-route-dataset <file> | reset | clone-baseline | exit");
        o.WriteLine("Resource names: Food, Water, Energy, Fuel, Medicine, RareMinerals, ConstructionMaterials. Use 'back' or Ctrl-D to exit.");
    }
}
