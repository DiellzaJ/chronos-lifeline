using System.Globalization;
using System.Text.Json;
using Chronos.Algorithms.Routing;
using Chronos.Evaluation.Benchmarking;
using Chronos.Evaluation.Datasets;
using Chronos.Evaluation.Json;
using Chronos.Evaluation.Selection;

internal static class EvaluationCommands
{
    public static int Benchmark(string[] args)
    {
        if (args.Length < 2 || args.Length > 7) return Usage();
        var machineOutput = args.Contains("--json", StringComparer.Ordinal);
        var values = args.Skip(2).ToList();
        var shape = DatasetShape.Typical;
        var caseIndex = values.IndexOf("--case");
        if (caseIndex >= 0)
        {
            if (caseIndex + 1 >= values.Count ||
                !Enum.TryParse(values[caseIndex + 1], ignoreCase: true, out shape) || !Enum.IsDefined(shape))
                return Usage();
            values.RemoveRange(caseIndex, 2);
        }
        values.RemoveAll(value => value == "--json");
        if (values.Count > 2 ||
            (values.Count > 0 && (!int.TryParse(values[0], NumberStyles.None,
                CultureInfo.InvariantCulture, out var repetitions) || repetitions <= 0)) ||
            (values.Count > 1 && !int.TryParse(values[1], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out _))) return Usage();

        try
        {
            var tier = DatasetTier.Parse(args[1]);
            var repeatCount = values.Count > 0 ? int.Parse(values[0], CultureInfo.InvariantCulture) : 7;
            var seed = values.Count > 1 ? int.Parse(values[1], CultureInfo.InvariantCulture) : 42;
            var generated = GalaxyDatasetGenerator.Generate(tier, seed, shape);
            var report = RouteBenchmarkRunner.Run(generated, repeatCount);
            if (machineOutput)
            {
                Console.WriteLine(JsonSerializer.Serialize(report, RouteDatasetJson.SerializerOptions));
                return 0;
            }
            Print(report);
            return 0;
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    public static async Task<int> Generate(string[] args)
    {
        if (args.Length is < 3 or > 4 ||
            (args.Length == 4 && !int.TryParse(args[3], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out _))) return Usage();
        try
        {
            var tier = DatasetTier.Parse(args[1]);
            var seed = args.Length == 4 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 42;
            var generated = GalaxyDatasetGenerator.Generate(tier, seed);
            await RouteDatasetJson.SaveAsync(generated, args[2]);
            Console.WriteLine($"Wrote {tier.Name} dataset (seed {seed}) to {Path.GetFullPath(args[2])}");
            Console.WriteLine($"Locations: {generated.Graph.LocationCount}; routes: {generated.Graph.RouteCount}; " +
                $"spacecraft: {generated.Spacecraft.Count}; missions: {generated.Missions.Count}");
            return 0;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    public static int RouteJson(string[] args)
    {
        if (args.Length is < 2 or > 3 ||
            (args.Length == 3 && args[2] is not ("dijkstra" or "astar"))) return Usage();
        try
        {
            var input = RouteDatasetJson.Load(args[1]);
            var algorithm = args.Length == 3 ? args[2] : "dijkstra";
            var query = input.Query;
            var result = algorithm == "astar"
                ? AStarRouter.FindShortestPath(input.Graph, query.OriginId, query.DestinationId, query.Metric)
                : DijkstraRouter.FindShortestPath(input.Graph, query.OriginId, query.DestinationId, query.Metric);
            Console.WriteLine(JsonSerializer.Serialize(RouteDatasetJson.ToMachineResult(algorithm, input, result),
                RouteDatasetJson.SerializerOptions));
            return result.IsReachable ? 0 : 2;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or JsonException or
            InvalidDataException or KeyNotFoundException or OverflowException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    public static int Select(string[] args)
    {
        if (args.Length is < 2 or > 5) return Usage();
        try
        {
            var tier = DatasetTier.Parse(args[1]);
            var urgency = args.Length > 2 ? ParseNonnegative(args[2], "urgency hours") : 24;
            var uncertainty = args.Length > 3 ? ParseProbability(args[3], "uncertainty") : 0.05;
            var budget = args.Length > 4
                ? long.Parse(args[4], NumberStyles.None, CultureInfo.InvariantCulture)
                : (long)tier.LocationCount + tier.RouteCount + tier.MissionCount * 16L;
            var affected = Math.Min(64, Math.Max(1, tier.MissionCount / 100));
            var recommendation = AdaptiveStrategySelector.Recommend(new(tier.LocationCount,
                tier.RouteCount, tier.MissionCount, affected, urgency, uncertainty, budget,
                HasPreviousPlan: true, HasDynamicEvent: true));
            Console.WriteLine(JsonSerializer.Serialize(recommendation, RouteDatasetJson.SerializerOptions));
            return 0;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    public static int PulseBenchmark(string[] args)
    {
        if (args.Length > 2 || (args.Length == 2 &&
            (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)))
            return Usage();
        var repetitions = args.Length == 2 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 7;
        var report = PulseBenchmarkRunner.Run(repetitions);
        Console.WriteLine(JsonSerializer.Serialize(report, RouteDatasetJson.SerializerOptions));
        return 0;
    }

    public static int ScheduleBenchmark(string[] args)
    {
        if (args.Length is < 1 or > 5) return Usage();
        try
        {
            var tier = DatasetTier.Parse(args.Length > 1 ? args[1] : "small");
            var repetitions = args.Length > 2 ? int.Parse(args[2], NumberStyles.None, CultureInfo.InvariantCulture) : 5;
            var seed = args.Length > 3 ? int.Parse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture) : 42;
            var improvementAttempts = args.Length > 4 ? int.Parse(args[4], NumberStyles.None, CultureInfo.InvariantCulture) : 4;
            if (repetitions <= 0 || improvementAttempts < 0) return Usage();
            var generated = GalaxyDatasetGenerator.Generate(tier, seed);
            var report = SchedulingBenchmarkRunner.Run(generated, repetitions, improvementAttempts: improvementAttempts);
            Console.WriteLine(JsonSerializer.Serialize(report, RouteDatasetJson.SerializerOptions));
            return 0;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    public static int IntegratedBenchmark(string[] args)
    {
        if (args.Length > 3 ||
            (args.Length > 1 && (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seedCount) || seedCount <= 0)) ||
            (args.Length > 2 && (!int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out var repetitions) || repetitions <= 0)))
            return Usage();
        try
        {
            var count = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 2;
            var repeatCount = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 3;
            using var cancellation = new CancellationTokenSource();
            void Cancel(object? sender, ConsoleCancelEventArgs eventArgs)
            {
                eventArgs.Cancel = true;
                cancellation.Cancel();
            }
            Console.CancelKeyPress += Cancel;
            try
            {
                var report = IntegratedPlanningBenchmarkRunner.Run(
                    Enumerable.Range(42, count), repetitions: repeatCount, warmups: 1,
                    cancellationToken: cancellation.Token);
                Console.WriteLine(JsonSerializer.Serialize(report, RouteDatasetJson.SerializerOptions));
                return 0;
            }
            finally { Console.CancelKeyPress -= Cancel; }
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Integrated benchmark cancelled between complete planning runs; partial rows were not emitted.");
            return 130;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or
            OverflowException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    public static int PruningBenchmark(string[] args)
    {
        if (args.Length is < 1 or > 4) return Usage();
        try
        {
            var tier = DatasetTier.Parse(args.Length > 1 ? args[1] : "small");
            var repetitions = args.Length > 2
                ? int.Parse(args[2], NumberStyles.None, CultureInfo.InvariantCulture) : 5;
            var seed = args.Length > 3
                ? int.Parse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture) : 42;
            if (repetitions <= 0) return Usage();
            var generated = GalaxyDatasetGenerator.Generate(tier, seed);
            var report = RouteDominanceBenchmarkRunner.Run(generated, repetitions);
            Console.WriteLine(JsonSerializer.Serialize(report, RouteDatasetJson.SerializerOptions));
            return 0;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or
            InvalidOperationException or OverflowException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static double ParseNonnegative(string text, string name)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !double.IsFinite(value) || value < 0) throw new ArgumentException($"Invalid {name}.");
        return value;
    }

    private static double ParseProbability(string text, string name)
    {
        var value = ParseNonnegative(text, name);
        if (value > 1) throw new ArgumentException($"{name} must be in [0,1].");
        return value;
    }

    private static void Print(RouteBenchmarkReport report)
    {
        Console.WriteLine($"Route benchmark — {report.Tier}/{report.Scenario}, seed {report.Seed}; {report.Warmups} warmups, {report.Repetitions} measured runs");
        Console.WriteLine($"Input: {report.Locations:N0} locations; {report.Routes:N0} routes; {report.Missions:N0} missions");
        Console.WriteLine($"Runtime: {report.Runtime}; OS: {report.OperatingSystem}");
        Console.WriteLine(report.ProcessPeakWorkingSetBytes is long peak
            ? $"Process peak working set: {peak:N0} bytes"
            : "Process peak working set: unavailable from the .NET process API on this platform");
        Print(report.Dijkstra);
        Print(report.AStar);
        Console.WriteLine($"Route costs agree: {report.ResultsAgree}");
    }

    private static void Print(AlgorithmBenchmark result) => Console.WriteLine(
        $"{result.Name}: median {result.MedianMilliseconds:F3} ms, range {result.MinimumMilliseconds:F3}–{result.MaximumMilliseconds:F3} ms, " +
        $"median managed allocated {result.MedianAllocatedBytes:N0} bytes, settled {result.SettledNodes:N0}, " +
        $"examined {result.ExaminedEdges:N0}, cost {result.RouteCost?.ToString("G17", CultureInfo.InvariantCulture) ?? "unreachable"}");

    private static int Usage()
    {
        Console.Error.WriteLine("Usage: Chronos.Cli benchmark <tier> [repetitions] [seed] [--case typical|equalbound] [--json]");
        Console.Error.WriteLine("       Chronos.Cli generate <tier> <output.json> [seed]");
        Console.Error.WriteLine("       Chronos.Cli route-json <input.json> [dijkstra|astar]");
        Console.Error.WriteLine("       Chronos.Cli select <tier> [urgency-hours] [uncertainty-0..1] [work-budget]");
        Console.Error.WriteLine("       Chronos.Cli pulse-benchmark [repetitions]");
        Console.Error.WriteLine("       Chronos.Cli schedule-benchmark [tier] [repetitions] [seed] [improvement-attempts]");
        Console.Error.WriteLine("       Chronos.Cli integrated-benchmark [seed-count] [repetitions]");
        Console.Error.WriteLine("       Chronos.Cli pruning-benchmark [tier] [repetitions] [seed]");
        return 1;
    }
}
