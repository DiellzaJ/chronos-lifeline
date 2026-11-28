using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Evaluation.Datasets;

public sealed record GeneratedGalaxyDataset(DatasetTier Tier, int Seed, GalaxyGraph Graph,
    IReadOnlyList<Spacecraft> Spacecraft, IReadOnlyList<Mission> Missions, DatasetShape Shape);
