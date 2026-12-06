using Chronos.Core.Domain;

namespace Chronos.Evaluation.Scenarios;

public sealed record ScenarioEditResult(bool Succeeded, long Revision, string? Error = null, bool Changed = false);

/// <summary>Transactional editor: each change validates a complete candidate before replacing Working.</summary>
public sealed class ScenarioWorkspace
{
    public ScenarioSnapshot Baseline { get; private set; }
    public ScenarioSnapshot Working { get; private set; }
    public long Revision { get; private set; }
    public bool IsDirty { get; private set; }
    public object? LastRunResult { get; private set; }

    public ScenarioWorkspace(ScenarioSnapshot baseline)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        Baseline = Clone(baseline);
        Working = Clone(baseline);
    }

    public ScenarioEditResult Replace(ScenarioSnapshot candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        try
        {
            var validated = Clone(candidate);
            if (Working.ContentEquals(validated)) return new(true, Revision);
            Working = validated;
            Revision++;
            IsDirty = true;
            LastRunResult = null;
            return new(true, Revision, Changed: true);
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException)
        { return new(false, Revision, ex.Message); }
    }

    public ScenarioEditResult UpdateLocation(Location replacement) => EditGraph(graph => graph.UpdateLocation(replacement));

    /// <summary>Adds one location to a cloned working graph and commits only if the complete snapshot validates.</summary>
    public ScenarioEditResult AddLocation(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (location.Id <= 0) return new(false, Revision, "New location IDs must be positive integers.");
        return EditGraph(graph => graph.AddLocation(location));
    }

    /// <summary>Adds one directed route to a cloned working graph and commits only if the complete snapshot validates.</summary>
    public ScenarioEditResult AddRoute(Route route)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (route.Id <= 0) return new(false, Revision, "New route IDs must be positive integers.");
        return EditGraph(graph => graph.AddRoute(route));
    }

    public ScenarioEditResult UpdateRoute(Route replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        try
        {
            var graph = Working.CopyGraph();
            var current = graph.GetRoute(replacement.Id);
            if (current.OriginId != replacement.OriginId || current.DestinationId != replacement.DestinationId ||
                current.IsWormhole != replacement.IsWormhole)
                return new(false, Revision, "Route edits cannot change endpoints or wormhole identity.");
            graph.UpdateRouteMetrics(replacement.Id, replacement.Metrics);
            return Replace(Working.With(graph: graph));
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException)
        { return new(false, Revision, ex.Message); }
    }
    public ScenarioEditResult UpdateSpacecraft(Spacecraft replacement) => UpdateById(replacement,
        Working.Spacecraft, x => x.Id, (items, value) => items.Select(x => x.Id == value.Id ? value : x).ToArray(),
        values => Working.With(spacecraft: values));
    public ScenarioEditResult UpdateMission(Mission replacement) => UpdateById(replacement,
        Working.Missions, x => x.Id, (items, value) => items.Select(x => x.Id == value.Id ? value : x).ToArray(),
        values => Working.With(missions: values));
    public ScenarioEditResult UpdateInfrastructure(Infrastructure replacement) => UpdateById(replacement,
        Working.Infrastructure, x => x.Id, (items, value) => items.Select(x => x.Id == value.Id ? value : x).ToArray(),
        values => Working.With(infrastructure: values));

    public ScenarioEditResult SetEvents(IEnumerable<DynamicEvent> events) => Attempt(() => Working.With(events: events));
    public ScenarioEditResult AddEvent(DynamicEvent item) => SetEvents(Working.Events.Append(item));
    public ScenarioEditResult RemoveEvent(int eventId) => Working.Events.Any(x => x.Id == eventId)
        ? SetEvents(Working.Events.Where(x => x.Id != eventId))
        : new(false, Revision, $"Unknown event ID {eventId}.");
    public ScenarioEditResult SetHorizon(double horizonHours) => Attempt(() => Working.With(horizonHours: horizonHours));

    public ScenarioEditResult Reset()
    {
        if (Working.ContentEquals(Baseline)) return new(true, Revision);
        Working = Clone(Baseline);
        Revision++;
        IsDirty = false;
        LastRunResult = null;
        return new(true, Revision, Changed: true);
    }

    public ScenarioEditResult CloneWorkingAsBaseline()
    {
        if (Baseline.ContentEquals(Working)) return new(true, Revision);
        Baseline = Clone(Working);
        Revision++;
        IsDirty = false;
        LastRunResult = null;
        return new(true, Revision, Changed: true);
    }

    public void RecordRun(object result) => LastRunResult = result ?? throw new ArgumentNullException(nameof(result));

    public IReadOnlyList<T> Page<T>(IReadOnlyList<T> items, int offset, int pageSize,
        Func<T, bool>? predicate = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (offset < 0 || pageSize <= 0) throw new ArgumentOutOfRangeException(nameof(offset));
        IEnumerable<T> selected = predicate is null ? items : items.Where(predicate);
        return Array.AsReadOnly(selected.Skip(offset).Take(pageSize).ToArray());
    }

    private ScenarioEditResult EditGraph(Action<Chronos.Core.Graph.GalaxyGraph> change)
    {
        try { var graph = Working.CopyGraph(); change(graph); return Replace(Working.With(graph: graph)); }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException)
        { return new(false, Revision, ex.Message); }
    }

    private ScenarioEditResult UpdateById<T>(T replacement, IReadOnlyList<T> current, Func<T, int> id,
        Func<IReadOnlyList<T>, T, T[]> replace, Func<T[], ScenarioSnapshot> build) where T : class
    {
        ArgumentNullException.ThrowIfNull(replacement);
        if (!current.Any(x => id(x) == id(replacement))) return new(false, Revision, $"Unknown entity ID {id(replacement)}.");
        return Attempt(() => build(replace(current, replacement)));
    }

    private ScenarioEditResult Attempt(Func<ScenarioSnapshot> create)
    {
        try { return Replace(create()); }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException or OverflowException)
        { return new(false, Revision, ex.Message); }
    }

    private static ScenarioSnapshot Clone(ScenarioSnapshot value) => value.With();
}
