namespace Chronos.Evaluation.Datasets;

public enum DatasetShape { Typical, EqualBound }

public readonly record struct DatasetTier(string Name, int LocationCount, int RouteCount, int MissionCount)
{
    public static DatasetTier Small { get; } = new("small", 100, 500, 50);
    public static DatasetTier Medium { get; } = new("medium", 1_000, 10_000, 500);
    public static DatasetTier Large { get; } = new("large", 10_000, 100_000, 5_000);
    public static DatasetTier Extreme { get; } = new("extreme", 100_000, 1_000_000, 50_000);

    public static IReadOnlyList<DatasetTier> All { get; } = [Small, Medium, Large, Extreme];

    public static DatasetTier Parse(string name) => All.FirstOrDefault(tier =>
        string.Equals(tier.Name, name, StringComparison.OrdinalIgnoreCase)) is { LocationCount: > 0 } tier
        ? tier
        : throw new ArgumentException($"Unknown dataset tier '{name}'. Expected small, medium, large, or extreme.", nameof(name));
}
