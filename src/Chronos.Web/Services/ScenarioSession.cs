using Chronos.Evaluation.Scenarios;

namespace Chronos.Web.Services;

/// <summary>Scoped to one Blazor circuit; mutable scenario state is never shared across sessions.</summary>
public sealed class ScenarioSession
{
    private readonly IReadOnlyDictionary<string, ScenarioSnapshot> _examples = ScenarioExamples.CreateAll();
    public string ExampleKey { get; private set; } = "route-blocked";
    public ScenarioWorkspace Workspace { get; private set; }
    public event Action? Changed;
    public event Action? ScenarioChanged;

    public ScenarioSession() => Workspace = new ScenarioWorkspace(_examples[ExampleKey]);
    public IReadOnlyDictionary<string, ScenarioSnapshot> Examples => _examples;
    public ScenarioSnapshot Baseline => Workspace.Baseline;
    public ScenarioSnapshot Working => Workspace.Working;
    public long Revision => Workspace.Revision;
    public bool IsDirty => Workspace.IsDirty;
    public object? LastRun => Workspace.LastRunResult;
    public RouteLabAlgorithm RouteLabAlgorithm { get; private set; } = RouteLabAlgorithm.Dijkstra;
    public string AutonomousStrategy { get; private set; } = "global-baseline";

    public void SetRouteLabAlgorithm(string value) => RouteLabAlgorithm = RouteLabAlgorithmSelection.Parse(value);

    public void SetAutonomousStrategy(string value)
    {
        if (value is not ("global-baseline" or "full-improved" or "pulse-fallback"))
            throw new ArgumentException("Unknown autonomous replanning strategy.", nameof(value));
        AutonomousStrategy = value;
    }

    public void LoadExample(string key)
    {
        if (!_examples.TryGetValue(key, out var snapshot)) throw new ArgumentException("Unknown example scenario.", nameof(key));
        ExampleKey = key;
        Workspace = new ScenarioWorkspace(snapshot);
        NotifyScenarioChanged();
    }
    /// <summary>Loads an imported scenario as a new baseline and working copy.</summary>
    public void LoadCustomScenario(ScenarioSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ExampleKey = "custom";
        Workspace = new ScenarioWorkspace(snapshot);
        NotifyScenarioChanged();
    }
    public void NotifyChanged() => NotifyScenarioChanged();
    public void RecordRun(object result) { Workspace.RecordRun(result); Changed?.Invoke(); }

    private void NotifyScenarioChanged()
    {
        ScenarioChanged?.Invoke();
        Changed?.Invoke();
    }
}
