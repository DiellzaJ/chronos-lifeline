using Chronos.Core.Domain;
using Chronos.Evaluation.Scenarios;

namespace Chronos.Web.Services;

public static class ScenarioResourceChoices
{
    public static IReadOnlyList<ResourceType> ForLocation(ScenarioSnapshot snapshot, int locationId) =>
        snapshot.Locations.FirstOrDefault(x => x.Id == locationId)?.Resources.Keys.Order().ToArray()
        ?? Array.Empty<ResourceType>();

    public static IReadOnlyList<ResourceType> ForAllocation(ScenarioSnapshot snapshot) =>
        snapshot.Locations.SelectMany(x => x.Resources.Keys).Distinct().Order().ToArray();
}
