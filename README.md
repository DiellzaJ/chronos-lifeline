# Chronos LIFELINE

**Predictive Galactic Survival Engine** is an undergraduate Design and Analysis of Algorithms project implementing a deterministic planning and simulation engine for a dynamic interstellar civilization. The project is written in C# on .NET 10. It includes a CLI and an optional Blazor web interface.

## What it does

Chronos models a galaxy as a directed multigraph. Locations hold colonies and resource inventories; routes have travel metrics, capacity, reliability and availability; spacecraft transport cargo; missions carry requirements and deadlines; infrastructure options consume a construction budget; and typed events change the system over simulation time.

The engine provides routing, shortage forecasting, resource-allocation proposals, mission scheduling, infrastructure selection, chronological simulation and PULSE event-driven schedule repair. Phase 13 composes these existing methods into an autonomous planning run: forecast shortages, propose conserved supply flows, translate flows into provenance-linked missions, schedule them, and execute them through the simulator. Proposed resource transfers are not treated as completed deliveries unless the simulation records the shipment lifecycle.

PULSE means **Predictive Urgency and Localized Search Engine**. It ranks affected work, repairs a bounded dependency-closed part of a schedule, validates the merged plan and falls back to full scheduling when needed. It combines established techniques; the project does not claim a new shortest-path or globally optimal scheduling method.

## Build and test

Install the .NET 10 SDK. From the repository root:

```sh
dotnet restore Chronos.slnx
dotnet build Chronos.slnx -c Release
dotnet test Chronos.slnx -c Release
```

## Run the project

The CLI's built-in example and common algorithm entry points:

```sh
dotnet run -c Release --project src/Chronos.Cli -- example
dotnet run -c Release --project src/Chronos.Cli -- route 10 20 distance
dotnet run -c Release --project src/Chronos.Cli -- forecast
dotnet run -c Release --project src/Chronos.Cli -- allocate
dotnet run -c Release --project src/Chronos.Cli -- schedule
dotnet run -c Release --project src/Chronos.Cli -- simulate
dotnet run -c Release --project src/Chronos.Cli -- pulse-compare
```

Validate or run a custom scenario:

```sh
dotnet run -c Release --project src/Chronos.Cli -- scenario-validate testdata/scenarios/route-blocked.json
dotnet run -c Release --project src/Chronos.Cli -- scenario-run testdata/scenarios/route-blocked.json --mode simulate
dotnet run -c Release --project src/Chronos.Cli -- scenario-export-examples /tmp/chronos-scenarios
dotnet run -c Release --project src/Chronos.Cli -- scenario-run /tmp/chronos-scenarios/autonomous-rescue.json --mode integrated --strategy pulse-fallback
```

Integrated mode prints structured JSON by default. Add `--text` for a concise report. Strategies are `global-baseline`, `full-improved` and `pulse-fallback`; an optional `--horizon <hours>` must be within the scenario's configured horizon. The preceding export command creates the deterministic autonomous rescue fixture in the temporary directory.

Run the web experience locally:

```sh
dotnet run -c Release --project src/Chronos.Web --launch-profile http --urls http://localhost:5080
```

Open `http://localhost:5080`. The Autonomous Operations page runs the integrated planner against the current scenario workspace or a deterministic example and shows stage outputs, warnings, strategy diagnostics and mission outcomes. PULSE's separate preview remains separate from the chronological simulation.

## Algorithm design and analysis

| Problem | Implemented method | Cost model and guarantee |
|---|---|---|
| Dynamic galaxy representation | Directed adjacency lists indexed by stable numeric IDs; route changes update the graph revision. | Storage `O(V+E)`; local adjacency access is proportional to a location's out-degree. |
| Single-objective route | Dijkstra with a lazy priority queue; A* uses a validated consistent geometric lower bound or falls back to zero. | Dijkstra `O(V + E log(E+1))` expected with the standard heap model; A* has Dijkstra's worst case. Nonnegative route costs are required. |
| Constrained route alternatives | Bounded multi-label search with Pareto dominance across route resources and feasibility dimensions. | Frontier size can be exponential; explicit caps bound work and can make a result incomplete. No approximation ratio is claimed. |
| Shortage forecast | Closed-form constant-rate inventory projection with capacity, safety and lead-time boundaries. | `O(1)` time and space per inventory snapshot under the stated constant-rate model. |
| Resource allocation | Successive shortest augmenting paths with residual reverse arcs, reduced costs and explicit shortage arcs. | For compact network `N` vertices, `M` arcs and `A` augmentations: `O(N+M + A(N + M log(M+1)))`; quantities and costs are discretized conservatively. |
| Mission scheduling | Deterministic feasible assignment, best-fit scoring and bounded order relocation, with ship, route, fuel, cargo, inventory, storage and deadline checks. | Bounded heuristic; not globally optimal. Work depends on mission, ship, route-alternative and reconstruction caps. |
| Infrastructure | 0/1 budget dynamic programming plus a greedy benefit/cost baseline. | `O(nB)` time and `O(B+P)` state/backpointer space for `n` options, discretized budget `B`, and retained path nodes `P`. Exact only for the discretized additive model. |
| Dynamic simulation and PULSE | Event queue for chronological execution; dependency-indexed localized repair with plan validation and global fallback. | Simulator cost depends on events, missions and invoked planners. PULSE repair is bounded and heuristic; fallback preserves a full scheduling path. |
| Autonomous integration | Forecast → allocation → flow decomposition → supply mission proposal → scheduling → simulation → infrastructure recommendation. | Composition of the stages above. Resource and mission proposals remain explicit until simulation execution confirms outcomes. |

The graph and algorithm libraries are separate from parsing, CLI presentation, Web UI and evaluation. All examples and generated workloads use deterministic seeds. Complexity details, invariants, assumptions and test evidence were recorded in the project's development reports.

## Correctness and evaluation

The automated suite includes model and boundary validation, graph mutation and directionality, seeded routing comparisons with small reference oracles, allocation conservation checks, scheduler constraint cases, simulation event-ordering and cargo lifecycle tests, PULSE merge/fallback checks, scenario round-trips, and Phase 13 autonomous integration coverage.

Reproducible evaluation commands and raw measurements are in `results/`. Measurements cover generated route and scheduler workloads, PULSE fixtures, constrained-route pruning and a small end-to-end rescue scenario. They are workload-specific. The constrained-route ablation hit configured limits in both variants, whole-system experiments cover only the small tier, and the measured process peak working set was unavailable. Managed allocation is reported separately and is not peak memory. These results do not prove general speedups or extreme-scale scheduling/simulation performance.

The simulator's 0–100 score is a normalized quality index, not the professor's suggested final score `αQ − βT − γM − δR`. The assignment does not supply the coefficients or a peak-memory measurement protocol; quality, runtime and modeled outcomes are therefore reported separately rather than presented as that final score.

## Project structure

- `src/Chronos.Core` — validated domain models, scenario graph and deterministic example.
- `src/Chronos.Algorithms` — routing, forecasting, allocation, scheduling and simulation.
- `src/Chronos.Pulse` — dependency-aware schedule repair and simulation strategy adapter.
- `src/Chronos.Evaluation` — scenario snapshots, autonomous orchestration and reproducible experiments.
- `src/Chronos.Cli` — command-line interface.
- `src/Chronos.Web` — interactive Blazor experience.
- `tests/Chronos.Tests` — automated model, algorithm, integration and regression tests.
- `testdata/scenarios` — deterministic editable scenario fixtures.

The implementation follows the university assignment's directed-galaxy, resource, fleet, mission, infrastructure, event and algorithm-analysis requirements. Detailed assignment notes and phase design records are maintained in the local development workspace.
