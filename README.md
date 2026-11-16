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
- Algorithms and PULSE projects are empty scaffolds. No routing, forecasting, scheduling or optimization is implemented.
- No benchmarks, optimality guarantees or extreme-scale results are claimed.

## Build, test and run

Install a stable .NET 10 SDK (`dotnet --info`); `global.json` allows newer .NET 10 feature bands. From the repository root:

```sh
dotnet build --disable-build-servers
dotnet test --disable-build-servers
dotnet run --no-build --project src/Chronos.Cli -- example
```

The example prints four locations, four routes (three available), one spacecraft, one mission, one infrastructure option and one unapplied event. No arguments also select the example; invalid commands return exit code 1. Initial test-package restore requires NuGet access. Build servers are disabled in these commands because sandboxed build-server startup stalled during development.

## Phase 1 technical report

The galaxy is a directed multigraph G=(V,E). A dictionary maps stable sparse location IDs to vertices, and each vertex stores an outgoing list of route IDs. A second dictionary resolves route IDs to immutable route snapshots. Disabling or changing route metrics preserves identity and adjacency. No reverse connection is implied.

Lookup and edits have expected O(1) cost; insertion is amortized expected O(1), outgoing traversal is expected O(d(v)), and storage is O(V+E) plus resource data. Hash collisions/resizing produce larger worst-case costs. Models enforce finite numeric values, probabilities in [0,1], nonnegative quantities, and stock/fuel capacity bounds. Plan feasibility will require later algorithms.

See [Phase 1 foundations](docs/phase-1-foundation.md) for architecture, model details, invariants, correctness reasoning, worst-case costs, test fixtures and limitations. [Design decisions](docs/decisions.md) records units and assumptions. Automated tests exercise boundary validation, directed adjacency, stable IDs, rejected edits, snapshots and seeded updates checked against a reference model.

Phase 1 verification on .NET SDK **10.0.401**, macOS ARM64: the build command above passed with **0 warnings and 0 errors**; the test command passed **67 tests**, with **0 failures and 0 skipped**. The example command returned exit code 0 with the expected summary. Additional CLI smoke checks verified default invocation, repeatable output and exit code 1 for unknown commands or excess arguments. These are correctness results, not performance experiments.

Review Phase 1 before explicitly requesting Phase 2 (Dijkstra baseline). No later phase starts automatically.

## Ethical and reproducibility notes

Keep actual source authorship and commit history transparent. Do not fabricate commits, experiments or benchmark figures. Implement the core algorithms in this project instead of delegating their solution to an optimization library. Follow your university's academic integrity requirements.
