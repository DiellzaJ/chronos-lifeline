# Chronos LIFELINE

**Predictive Galactic Survival Engine** — a C#/.NET implementation of the university assignment **Chronos Nexus: Autonomous Interstellar Civilization Optimization**.

This repository is being developed incrementally for a **Design and Analysis of Algorithms** course. The goal is to provide reproducible, correct and measurable algorithmic methods for a dynamic interstellar civilization, not merely a visual simulation.

## Proposed algorithmic contribution

**PULSE** — *Predictive Urgency and Localized Search Engine*: a planned hybrid that combines predicted shortage urgency, regret-aware mission priority, and dependency-aware localized replanning. This is a **research/design hypothesis**, not an already-proven algorithm. Its effectiveness must be demonstrated against baselines and its limitations described honestly.

## Source of truth

- `docs/assignment-spec.txt` — original assignment text, unmodified.
- `docs/phases.md` — full phase roadmap, goals, scope and acceptance criteria.
- `docs/decisions.md` — engineering assumptions and open questions.
- `docs/evaluation-plan.md` — experimental protocol.
- `AGENTS.md` — ongoing instructions for Codex.
- `prompts/CODEX_MASTER_PROMPT.md` — initial master instruction: **implement Phase 1 only**.

## Technology

C# with **.NET 10 LTS**, console-first solution and separated core/algorithm/PULSE/CLI/test projects. No ASP.NET, database or GUI is needed for the algorithmic requirements.

## Project state

- **Phase 0:** documentation and local Git bootstrap complete.
- **Phase 1:** implemented — validated models, directed dynamic graph, deterministic example, CLI summary and automated tests.
- **Phase 2:** implemented — Dijkstra single-objective routing, route reconstruction, search telemetry, CLI queries and oracle-based tests.
- PULSE remains an empty scaffold. Constrained/multi-objective routing, forecasting, allocation, scheduling and simulation are not implemented.
- No benchmark comparisons or extreme-scale results are claimed.

## Build, test and run

Install a stable .NET 10 SDK (`dotnet --info`); `global.json` allows newer .NET 10 feature bands. From the repository root:

```sh
dotnet build --disable-build-servers
dotnet test --disable-build-servers
dotnet run --no-build --project src/Chronos.Cli -- example
dotnet run --no-build --project src/Chronos.Cli -- route 10 20 distance
```

The example prints four locations, four routes (three available), one spacecraft, one mission, one infrastructure option and one unapplied event. No arguments also select the example; invalid commands return exit code 1. Initial test-package restore requires NuGet access. Build servers are disabled in these commands because sandboxed build-server startup stalled during development.

The `route` command searches the built-in example with `distance`, `time` or `fuel` as a single objective. It prints cost with units, ordered location/route IDs, graph revision, search counters and elapsed milliseconds. For example, `route 10 20 time` returns route 100 with cost 10 hours; `route 10 99 distance` reports unreachable and exits 2. Input errors exit 1, and accumulated-cost overflow exits 3. A baseline path is not a ship-feasible mission plan.

## Phase 1 technical report

The galaxy is a directed multigraph G=(V,E). A dictionary maps stable sparse location IDs to vertices, and each vertex stores an outgoing list of route IDs. A second dictionary resolves route IDs to immutable route snapshots. Disabling or changing route metrics preserves identity and adjacency. No reverse connection is implied.

Lookup and edits have expected O(1) cost; insertion is amortized expected O(1), outgoing traversal is expected O(d(v)), and storage is O(V+E) plus resource data. Hash collisions/resizing produce larger worst-case costs. Models enforce finite numeric values, probabilities in [0,1], nonnegative quantities, and stock/fuel capacity bounds. Plan feasibility will require later algorithms.

See [Phase 1 foundations](docs/phase-1-foundation.md) for architecture, model details, invariants, correctness reasoning, worst-case costs, test fixtures and limitations. [Design decisions](docs/decisions.md) records units and assumptions. Automated tests exercise boundary validation, directed adjacency, stable IDs, rejected edits, snapshots and seeded updates checked against a reference model.

Phase 1 verification on .NET SDK **10.0.401**, macOS ARM64: the build command above passed with **0 warnings and 0 errors**; the test command passed **67 tests**, with **0 failures and 0 skipped**. The example command returned exit code 0 with the expected summary. Additional CLI smoke checks verified default invocation, repeatable output and exit code 1 for unknown commands or excess arguments. These are correctness results, not performance experiments.

## Phase 2 technical report

For a fixed graph revision and one nonnegative edge metric, Dijkstra minimizes additive path cost over available directed routes. The implementation uses sparse-ID label dictionaries and a priority queue with lazy updates. Stale entries are skipped, equal-cost ties are deterministic for fixed input order, and search stops when the destination is settled. Predecessor route IDs distinguish parallel edges and reconstruct the returned path.

The lazy queue may hold O(E) entries in a multigraph: time is O(V + E log(E+1)) under expected hashing, with O(V+E) auxiliary space. Finite `double` arithmetic can round near ties; evaluated cost overflow is reported explicitly. See [Phase 2 routing](docs/phase-2-routing.md) for the contract, pseudocode, correctness argument, numeric limits, full complexity analysis and telemetry definitions.

Phase 2 verification on SDK **10.0.401**, macOS ARM64: `dotnet build --disable-build-servers` passed with **0 warnings/errors**; `dotnet test --disable-build-servers` passed **85 tests**, with **0 failures/skipped**. This includes 18 routing test cases and all 67 Phase 1 cases. Independent Bellman–Ford oracle checks cover all pairs and all three metrics across 36 seeded tiny graphs. CLI smoke checks passed for each metric, blocked/disconnected targets, self-routes, deterministic paths/counters and invalid requests.

Phase 2 is complete. Phase 3 (constrained/multi-objective routing) requires a new explicit request. No later phase starts automatically.

## Ethical and reproducibility notes

Keep actual source authorship and commit history transparent. Do not fabricate commits, experiments or benchmark figures. Implement the core algorithms in this project instead of delegating their solution to an optimization library. Follow your university's academic integrity requirements.
