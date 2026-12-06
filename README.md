# Chronos LIFELINE

**Predictive Galactic Survival Engine** — a C#/.NET implementation of the university assignment **Chronos Nexus: Autonomous Interstellar Civilization Optimization**.

This repository contains a completed twelve-phase undergraduate **Design and Analysis of Algorithms** project, including a web presentation layer over the algorithmic engine. It provides reproducible methods for a dynamic interstellar civilization, with explicit constraints, complexity, evaluation evidence and limitations.

## Algorithmic contribution

**PULSE** — *Predictive Urgency and Localized Search Engine*: an implemented heuristic that combines forecast and deadline urgency, dependency-closed schedule repair, bounded local replanning and a full-replan fallback. It is a custom combination of established techniques, not a claim of a new shortest-path or scheduling primitive. Its quality and efficiency remain unproven beyond the recorded fixed fixtures.

## Source of truth

- `docs/assignment-spec.txt` — original assignment text, unmodified.
- `docs/phases.md` — full phase roadmap, goals, scope and acceptance criteria.
- `docs/decisions.md` — engineering assumptions and open questions.
- `docs/evaluation-plan.md` — experimental protocol.
- `AGENTS.md` — ongoing instructions for Codex.
- `prompts/CODEX_MASTER_PROMPT.md` — initial master instruction: **implement Phase 1 only**.

## Technology

C# with **.NET 10 LTS**, separated core/algorithm/PULSE/evaluation/CLI/web/test projects. `Chronos.Web` is an optional local Blazor presentation experience; the CLI and algorithm libraries remain usable independently.

## Project state

- **Phase 0:** documentation and local Git bootstrap complete.
- **Phase 1:** implemented — validated models, directed dynamic graph, deterministic example, CLI summary and automated tests.
- **Phase 2:** implemented — Dijkstra single-objective routing, route reconstruction, search telemetry, CLI queries and oracle-based tests.
- **Phase 3:** implemented — normalized objectives, bounded Pareto route alternatives, hard routing constraints and A* with validated bounds/fallback.
- **Phase 4:** implemented — constant-rate resource forecasts, safety/lead-time alerts, explicit rate/population snapshot changes and a reactive-baseline comparison.
- **Phase 5:** implemented — from-scratch minimum-cost flow, reduced single-resource networks, conserved proposals and explicit shortages/quantization.
- **Phase 6:** implemented — deterministic greedy mission scheduling, ship repositioning, hard route/fuel/deadline/capability checks, conservative inventory reservations and bounded order repair.
- **Phase 7:** implemented — budgeted 0/1 infrastructure selection using discretized dynamic programming and a benefit/cost greedy baseline. See [Phase 7 report](docs/phase-7-infrastructure-optimization.md).
- **Phase 8:** implemented — deterministic event-driven state simulation, cargo lifecycle accounting, global scheduler reruns and normalized score/telemetry. See [Phase 8 report](docs/phase-8-event-simulation.md).
- **Phase 9:** implemented — PULSE dependency indexes, regret-ranked local repair, merged-plan validation and global fallback. See [Phase 9 report](docs/phase-9-pulse.md).
- **Phase 10:** implemented — deterministic assignment-tier generators, repeated routing/scheduling/PULSE comparisons, adversarial A* tie case, adaptive recommendations and versioned route-query JSON. See [Phase 10 evaluation](docs/phase-10-evaluation.md).
- **Phase 11:** implemented — validated interactive scenario workspace, full scenario JSON v1, real algorithm execution on edited snapshots, baseline comparisons and a separate PULSE repair preview. See [Phase 11 report](docs/phase-11-interactive-scenarios.md).
- **Phase 12:** implemented — Interactive Server Blazor UI with scoped scenario sessions, Cytoscape galaxy explorer, route lab, validated scenario editing and JSON, logistics planners, simulation checkpoint chart, separate PULSE lab, and professor demo guide. See [Phase 12 report](docs/phase-12-web-visualization.md).
- Route planning was measured on generated inputs through 100,000 locations and 1,000,000 routes. This does not establish large-scale mission scheduling, whole-simulation or peak-memory performance.

## Build, test and run

Install a stable .NET 10 SDK (`dotnet --info`); `global.json` allows newer .NET 10 feature bands. From the repository root:

```sh
dotnet build --disable-build-servers
dotnet test --disable-build-servers
dotnet run --no-build --project src/Chronos.Cli -- example
dotnet run --no-build --project src/Chronos.Cli -- route 10 20 distance
dotnet run --no-build --project src/Chronos.Cli -- schedule
dotnet run --no-build --project src/Chronos.Cli -- pulse-compare
dotnet run --no-build --project src/Chronos.Cli -- benchmark small 7 42
dotnet run --no-build --project src/Chronos.Cli -- schedule-benchmark small 7 42 4
dotnet run --no-build --project src/Chronos.Cli -- pulse-benchmark 7
dotnet run --no-build --project src/Chronos.Cli -- generate small /tmp/chronos-small.json 42
dotnet run --no-build --project src/Chronos.Cli -- route-json /tmp/chronos-small.json astar
dotnet run --no-build --project src/Chronos.Cli -- benchmark small 3 42 --json
dotnet run --no-build --project src/Chronos.Cli -- interactive
dotnet run --no-build --project src/Chronos.Cli -- scenario-validate testdata/scenarios/route-blocked.json
dotnet run --no-build --project src/Chronos.Cli -- scenario-run testdata/scenarios/food-shortage.json --mode simulate
dotnet run --no-build --project src/Chronos.Cli -- pulse-preview testdata/scenarios/route-blocked.json 1
dotnet run -c Release --project src/Chronos.Web --launch-profile http --urls http://localhost:5080
```

The example prints four locations, four routes (three available), one spacecraft, one mission, one infrastructure option and one unapplied event. No arguments also select the example; invalid commands return exit code 1. Initial test-package restore requires NuGet access. Build servers are disabled in these commands because sandboxed build-server startup stalled during development.

The `route` command searches the built-in example with `distance`, `time` or `fuel` as a single objective. It prints cost with units, ordered location/route IDs, graph revision, search counters and elapsed milliseconds. For example, `route 10 20 time` returns route 100 with cost 10 hours; `route 10 99 distance` reports unreachable and exits 2. Input errors exit 1, and accumulated-cost overflow exits 3. A baseline path is not a ship-feasible mission plan.

## Phase 11 — interactive scenarios

Start `interactive` to load the deterministic example, inspect/filter/page its entities, change fields by stable ID, add/remove typed events, run existing algorithms, compare results, save/load full scenarios, reset to the baseline or create a new baseline. Use `help` inside the workspace for exact commands. Every edit is validated as a complete candidate; a rejected edit leaves the working snapshot and revision unchanged. Type `back`/`exit` or send EOF to leave.

```sh
dotnet run --no-build --project src/Chronos.Cli -- interactive
dotnet run --no-build --project src/Chronos.Cli -- scenario-validate testdata/scenarios/route-blocked.json
dotnet run --no-build --project src/Chronos.Cli -- scenario-run testdata/scenarios/insufficient-ship-cargo.json --mode schedule
dotnet run --no-build --project src/Chronos.Cli -- import-route-dataset /tmp/chronos-small.json /tmp/chronos-scenario.json
dotnet run --no-build --project src/Chronos.Cli -- scenario-run /tmp/chronos-scenario.json --mode simulate
```

The full scenario JSON v1 contains locations and inventories, routes, spacecraft, missions, infrastructure, six typed dynamic-event variants, horizon, scheduling settings and illustrative scoring weights. It is independent of the legacy route-query JSON; the existing `generate` and `route-json` contracts remain intact. Route-dataset import explicitly supplies a 168-hour horizon and empty event/infrastructure lists because those values are absent from that format. Four deterministic fixtures live in `testdata/scenarios/`.

Phase 11 final verification: `dotnet build -c Release --disable-build-servers` completed with **0 warnings and 0 errors**; `dotnet test -c Release --disable-build-servers` passed **241 tests**, with **0 failures and 0 skipped**. Manual CLI smoke checks confirmed the old no-argument example and `route-json` remain functional, all six custom scenario modes run, legacy route-dataset import/export validates, and the route-blocked PULSE preview uses localized repair on the controlled fixture. These checks do not establish large-scale simulation performance.

Use `compare route|forecast|allocate|schedule|infrastructure|simulate` in the workspace for a baseline/working comparison. It lists field-level input changes first and then reruns the selected existing method against both snapshots. Forecasts, allocation plans and construction choices are proposals. Simulation still uses full scheduler reruns and direct delivery legs. `pulse-preview <event-id>` applies the chosen event to a clone and calls the actual post-event PULSE API separately; it does not insert PULSE into simulation. Its timing and managed-byte counters are diagnostics, not benchmark or peak-memory evidence.

## Phase 1 technical report

The galaxy is a directed multigraph G=(V,E). A dictionary maps stable sparse location IDs to vertices, and each vertex stores an outgoing list of route IDs. A second dictionary resolves route IDs to immutable route snapshots. Disabling or changing route metrics preserves identity and adjacency. No reverse connection is implied.

Lookup and edits have expected O(1) cost; insertion is amortized expected O(1), outgoing traversal is expected O(d(v)), and storage is O(V+E) plus resource data. Hash collisions/resizing produce larger worst-case costs. Models enforce finite numeric values, probabilities in [0,1], nonnegative quantities, and stock/fuel capacity bounds. Plan feasibility will require later algorithms.

See [Phase 1 foundations](docs/phase-1-foundation.md) for architecture, model details, invariants, correctness reasoning, worst-case costs, test fixtures and limitations. [Design decisions](docs/decisions.md) records units and assumptions. Automated tests exercise boundary validation, directed adjacency, stable IDs, rejected edits, snapshots and seeded updates checked against a reference model.

Phase 1 verification on .NET SDK **10.0.401**, macOS ARM64: the build command above passed with **0 warnings and 0 errors**; the test command passed **67 tests**, with **0 failures and 0 skipped**. The example command returned exit code 0 with the expected summary. Additional CLI smoke checks verified default invocation, repeatable output and exit code 1 for unknown commands or excess arguments. These are correctness results, not performance experiments.

## Phase 2 technical report

For a fixed graph revision and one nonnegative edge metric, Dijkstra minimizes additive path cost over available directed routes. The implementation uses sparse-ID label dictionaries and a priority queue with lazy updates. Stale entries are skipped, equal-cost ties are deterministic for fixed input order, and search stops when the destination is settled. Predecessor route IDs distinguish parallel edges and reconstruct the returned path.

The lazy queue may hold O(E) entries in a multigraph: time is O(V + E log(E+1)) under expected hashing, with O(V+E) auxiliary space. Finite `double` arithmetic can round near ties; evaluated cost overflow is reported explicitly. See [Phase 2 routing](docs/phase-2-routing.md) for the contract, pseudocode, correctness argument, numeric limits, full complexity analysis and telemetry definitions.

Phase 2 verification on SDK **10.0.401**, macOS ARM64: `dotnet build --disable-build-servers` passed with **0 warnings/errors**; `dotnet test --disable-build-servers` passed **85 tests**, with **0 failures/skipped**. This includes 18 routing test cases and all 67 Phase 1 cases. Independent Bellman–Ford oracle checks cover all pairs and all three metrics across 36 seeded tiny graphs. CLI smoke checks passed for each metric, blocked/disconnected targets, self-routes, deterministic paths/counters and invalid requests.

## Phase 3 technical report

Constrained routing binds one ship to one mission and returns nondominated route tradeoffs, ranked by an explicit dimensionless distance/time/fuel/risk objective. It checks capabilities, availability, ship/route cargo capacity, cumulative fuel, arrival deadline and modeled reliability. Reliability composes one ship factor and independent traversal probabilities; risk remains a separate exposure score. These routes do not reserve stock, storage or fleet capacity.

The label search keeps multiple resource tradeoffs at each vertex. Finite label/generation/expansion limits bound work and allocations; hitting them explicitly marks incompleteness, and an empty capped result is **inconclusive**. Single-objective A* and the label search use a geometric bound only after consistency validation. Available wormholes or unsafe geometry force a zero heuristic. See the [Phase 3 report](docs/phase-3-constrained-routing.md) for assumptions, pseudocode, correctness, complexity, numerical limits and full observed tables.

```sh
dotnet build -c Release --disable-build-servers
dotnet test -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Cli -- route-astar 10 20 distance
dotnet run -c Release --no-build --project src/Chronos.Cli -- route-options cargo
dotnet run -c Release --no-build --project src/Chronos.Cli -- route-options emergency
dotnet run -c Release --no-build --project src/Chronos.Cli -- routing-compare
```

Final Release build: **0 warnings/errors**; **116 tests passed**, **0 failed/skipped**, retaining all 85 previous cases. Exhaustive oracles check 24 small DAGs with pruning/A* on and off; A* also matches scalar reference cases. CLI checks passed old commands, fallback behavior, errors and both profile rankings.

On the recorded fuel fixture, the Phase 2 distance path uses 11 fuel against a budget of 10. Constrained search returns two feasible choices; a one-label cap loses the better option. Dominance pruning generated 5 labels versus 21 without pruning, with 3,856 versus 8,224 managed bytes allocated per query. On the geometry fixture A* settled fewer nodes but took more total time after validation. These observations are specific to the documented tiny fixtures, not general performance or peak-memory claims.

## Phase 4 technical report

`ResourceForecaster` analytically projects usable stock under constant hourly production and consumption, bounded by storage. It reports unmet demand and waste, estimates depletion/safety times, and subtracts a supplied lead time plus delay buffer to determine latest dispatch. Availability is honored; optional rate margins are explicit stress assumptions. Production and opt-in population-demand changes create new snapshots without mutating graph or simulation state.

Each forecast takes **O(1) time and space**. The [Phase 4 report](docs/phase-4-shortage-forecasting.md) gives equations, correctness reasoning, units, alert boundaries, numerical limits and assumptions. Alerts are advisory; they do not allocate resources, create missions or guarantee feasible delivery.

```sh
dotnet build -c Release --disable-build-servers
dotnet test -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Cli -- forecast
dotnet run -c Release --no-build --project src/Chronos.Cli -- forecast 24
dotnet run -c Release --no-build --project src/Chronos.Cli -- forecast-compare
```

Final Release build: **0 warnings/errors**; **142 tests passed**, **0 failed/skipped**, including all 116 previous cases. Forecast tests compare 300 seeded cases against independent hourly stock accounting and reproduce the assignment's 25-day depletion example as 600 hours. CLI checks passed forecasting, invalid input/overflow, repeatability and prior commands.

The Silent Famine fixture warns at hour 0, identifies dispatch due at hour 5 while stock is still 20, and predicts depletion at hour 15. Reactive detection begins at hour 15. This demonstrates warning lead time; no deliveries or survival improvements have been executed.

## Phase 5 technical report

The allocator builds a single-resource corridor network from current stock and forecasts. Exact integer flow quanta and cost ticks support residual rerouting, shared route allowances, protected export budgets and receiving-storage limits. Artificial shortage arcs account for unmet demand without creating resources; completing the optimization is distinct from supplying all demand. Fractional demand outside the selected quantum stays visible.

The solver implements successive shortest augmenting paths with potentials and a standard priority queue. For compact N vertices, M arcs and A augmentations, time is O(N+M + A*(N + M log(M+1))) and space O(N+M). The cap can stop optimization with a conserved, explicitly incomplete proposal. See the [Phase 5 report](docs/phase-5-resource-allocation.md) for the objective, equations, correctness proof, reduction costs, baseline tests and limitations.

```sh
dotnet build -c Release --disable-build-servers
dotnet test -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Cli -- allocate
dotnet run -c Release --no-build --project src/Chronos.Cli -- allocate food 24 0.25
dotnet run -c Release --no-build --project src/Chronos.Cli -- allocate medicine 40
```

Final Release build: **0 warnings/errors**; **173 tests passed**, **0 failed/skipped**, retaining all 142 previous cases. New tests include 90 exhaustive flow networks, 90 exhaustive transportation tables, conservation/storage/scarcity/quantization boundaries and a greedy counterexample (100 ticks versus 2 with residual repair). CLI checks passed allocation inputs, repeatability, shortages, zero/fractional demand, numeric failures and prior commands.

The default example proposes 18 food units on route 100: donor remaining stock 482, recipient resulting stock 48, transport/risk cost 288 ticks and no modeled shortage. No stock or spacecraft state is changed. These are quantized current-stock proposals requiring fleet scheduling, timing and fresh-state reservations; independent resource calls do not reserve shared budgets. Dynamic source-waste costs remain later integration work.

At Phase 5 completion, Phase 6 required a new explicit request. That request has
since authorized the separately documented Phase 6 implementation below.

## Phase 6 technical report

`MissionScheduler` returns a first-feasible baseline and an improved schedule proposal. Missions are ordered deterministically by priority, deadline, importance and ID. The baseline takes the first ship by stable ID that can serve a mission; the main pass compares feasible ship/route scores. A bounded single-mission order-relocation search rebuilds and validates schedules, using total mission utility, scheduled count and total route score as its objective. This is a heuristic and has no global optimality guarantee.

Each spacecraft is advanced sequentially through empty repositioning and cargo legs, carrying its remaining fuel and availability time forward. Cargo is checked against every route and ship capacity. Modeled source stock and destination storage are reserved across the schedule. Repositioning uses zero cargo; combined reliability counts ship reliability once. Inputs are snapshots and remain unchanged.

```sh
dotnet build -c Release --disable-build-servers
dotnet test -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Cli -- schedule
dotnet run -c Release --no-build --project src/Chronos.Cli -- schedule 0
```

For M candidate missions, S ships, A bounded order-repair reconstructions, R route alternatives and C the cost of one bounded constrained route search, the conservative scheduler bound is O((A+2) * M * S * (R+1) * C), plus O(M log M) ordering and O(M+S) reservation/state storage. See [Phase 6 mission scheduling](docs/phase-6-mission-scheduling.md) for constraints, assumptions, detailed bounds and limitations.

Phase 6 Release build: **0 warnings/errors**; **186 tests passed**, **0 failed/skipped**. Thirteen new tests cover inventory/storage reservations, sequential ship state, empty repositioning, combined fuel/reliability, greedy baseline comparison, order repair, invalid inputs, truncated route alternatives and snapshot immutability. The CLI schedules the built-in medicine mission from hour 0 to 15 over route 100, consuming 25 fuel with combined reliability 0.9603. The baseline and improved fixture both schedule one mission; no performance or quality gain is claimed.

Phase 6 was complete before the user authorized Phase 7. Phase 7 was subsequently completed before Phase 8 authorization.

## Phase 7 — infrastructure construction

`infrastructure [budget-credits] [cost-quantum] [horizon-hours]` prints a bounded 0/1 dynamic programming proposal and a deterministic benefit/cost greedy comparison for the built-in galaxy. Budget units round the available budget down and each project's cost up, preserving the hard credit limit at the cost of potentially excluding combinations. Benefits use configurable illustrative weights; they are not a calibrated civilization score. DP is exact only for this additive, discretized model. The report describes correctness, complexity, state limits, validation and limitations.

The Phase 7 Release build completed with 0 warnings/errors and the full suite passed 199 tests. Small exhaustive subset checks support the discretized model; no scaling or general construction-quality claim is made.

## Phase 8 — event-driven simulation

`simulate [horizon-hours]` runs the deterministic example through dynamic events and mission deliveries. The event queue orders arrivals before same-time external events and dispatches, so completed travel is accounted before a route/ship change and same-time changes invalidate not-yet-launched proposals. Between boundaries, resource rates are integrated and in-flight cargo reserves destination storage. Dynamic events trigger a full scheduler rerun. The score is a configurable normalized weighted sum of population survival, current resource security, mission completion utility and completed-mission reliability. These weights are illustrative, not an official assignment formula. See the [Phase 8 report](docs/phase-8-event-simulation.md) for lifecycle rules, complexity and limitations.

Phase 8 Release build: 0 warnings/errors; full suite: 210 passed. The CLI fixture is a correctness demonstration, not a runtime or quality benchmark.

## Phase 9 — PULSE localized repair

`PulseReplanner` accepts a post-event state snapshot and the previous assignment plan. Reverse indexes map route, ship, location and `(location, resource)` dependencies to affected missions. Closure expands through shared ship schedules and inventory reservations; unaffected assignments remain fixed. A bounded local scheduler prioritizes by a delay-regret proxy combining mission utility, deadline pressure, forecast stockout relative to planned arrival, population, resource criticality, strategic importance, reliability/risk and route-search completeness. The merged schedule is checked against route, ship, timing, stock and storage constraints; oversized, incomplete or invalid repairs fall back to full reoptimization. `pulse-compare` shows blind first-feasible, full improved scheduling and PULSE on one fixed event fixture.

Phase 9 adds 10 deterministic tests; the full suite passes 220 tests. The CLI fixture preserves one independent assignment and repairs one affected assignment with equal utility across all three methods. Its one-run timing and managed allocation are diagnostics only, not performance evidence. See [Phase 9 report](docs/phase-9-pulse.md) for the formula, proof obligations, complexity and limitations.

## Final technical report — Phase 10

### Problem model and assumptions

The galaxy is a directed multigraph `G=(V,E)`: locations are vertices with stable positive integer IDs; routes are directed edges with nonnegative distance, travel time and fuel, bounded risk/reliability, cargo capacity and availability. A route update preserves its ID and changes the graph revision. No reverse travel is implied. Resource stocks, capacities and production/consumption are resource units and units per simulation hour. Mission deadlines and availability use simulation hours. Probabilities are in `[0,1]`.

Each subsystem returns a feasible proposal under its own stated model. The implementation does not solve one monolithic global objective. Hard constraints (route direction/availability, ship fuel/cargo/capabilities/deadlines, stock/storage, construction budget) are checked independently of soft priorities. The event simulator reports a normalized illustrative score combining population survival, resource security, completed mission utility and reliability; these weights are disclosed in the Phase 8 report and are not supplied by the professor. No solver is claimed to produce a globally optimal civilization plan.

### Algorithm design and correctness

| Component | Method and invariant | Cost model / guarantee |
|---|---|---|
| Single-objective routing | Lazy-priority-queue Dijkstra; finalized nonnegative labels yield minimum additive cost. Stable route predecessors reconstruct directed paths. | Expected `O(V + E log(E+1))` time and `O(V+E)` space; unreachable is explicit. |
| Constrained routing | Bounded Pareto labels over distance, time, fuel, risk, reliability and score; discard dominated labels; validate the Euclidean A* bound before using it. Each retained label is an actual feasible walk. | With generated labels `G`, examined adjacency entries `B`, per-vertex cap `K`, and returned paths `P` of length at most `L`: `O(V+E + B K + G log(G+1) + K² + P L)` when heuristic validation runs; `O(V+G)` workspace. Caps can make an empty result inconclusive and provide no approximation ratio. |
| Shortage forecast | Constant-rate stock accounting with analytic depletion/safety/dispatch boundaries. | `O(1)` time/space per inventory snapshot under the stated rate model. |
| Resource allocation | From-scratch successive shortest augmenting paths with residual reverse edges, integer potentials and shortage arcs; quantities/costs are conservatively quantized. | For compact network `N` vertices, `M` arcs and `A` augmentations: `O(N+M + A(N + M log(M+1)))`, `O(N+M)` space; capped/quantized proposal is not continuous global optimum. |
| Mission scheduling | Deterministic first-feasible and best-fit greedy plans plus bounded mission-order relocation; recheck ship, route and inventory constraints after each reconstruction. | For `M` missions, `S` ships, `A` reconstruction attempts, route-output cap `R` and one bounded routing call `C`: `O((A+2)MS(R+1)C + M log M)` plus `O(M+S)` reservation state. Heuristic, no global guarantee. |
| Infrastructure | 0/1 dynamic programming on conservatively discretized credit budget; descending capacity update prevents reusing an option. | `O(nB)` time and `O(B+P)` state/backpointer space for `n` options, budget units `B`, retained path nodes `P`; exact only for the discretized additive model. |
| Event repair / PULSE | Map changed dependencies to assignments, close over shared ship/inventory reservations, repair locally, validate the merge, then fall back to full scheduling on unsupported/large/invalid cases. | Expected `O(A+C)` reverse-index build for `A` assignments and `C` memberships, closure plus sorting and bounded local scheduler work; full fallback retains scheduler cost. Regret and repair are heuristics, not optimality proofs. |

The algorithms represent distinct techniques: graph search, residual network flow, dynamic programming, greedy construction, local search, forecasting and dependency-aware incremental repair. NP-hard or frontier-exponential components are bounded or approximated explicitly. Correctness checks and detailed pseudocode, assumptions, best/worst-case qualifications and test oracles are recorded per phase in the linked reports above.

### Experimental findings

The final reproducible route benchmark generated the four assignment tiers with fixed seed 42 and compared Dijkstra against A* (two warmups, seven runs). Costs agreed exactly. On the disclosed forward-DAG workloads, A* reduced explored nodes/edges, but its worst case added validation cost without reducing exploration. The small scheduling fixture showed a utility/assignment increase at higher time/allocation cost; the repeated PULSE fixture retained one independent assignment with the same quality as full replanning and lower median time/allocation. These are limited observations, not general rankings.

See [Phase 10 evaluation](docs/phase-10-evaluation.md) for the full measured tables, run ranges, machine/runtime, generated topology, JSON commands, strategy thresholds and experiment limitations. Phase 3 records the dominance-pruning ablation; Phase 4 records forecast warning lead time. No peak resident-memory measurement or whole-civilization quality/scaling result is claimed.

Search-space reduction across the four generated route tiers is shown below. The first line series is Dijkstra and the second is A*. The vertical axis is `log10(examined edges + 1)` so all four scales remain visible.

```mermaid
xychart-beta
    title "Route search work by generated tier"
    x-axis [Small, Medium, Large, Extreme]
    y-axis "log10(edges + 1)" 0 --> 6
    line [2.700, 4.000, 5.000, 6.000]
    line [1.633, 3.244, 2.887, 4.085]
```

### Remaining limits

The current JSON protocol supports route queries over graph/resource/ship/mission snapshots, not complete infrastructure and polymorphic event ingestion. Generated large datasets contain no wormholes or dynamic hazards; only route search was run at all four tiers. Scheduler/PULSE measurements use small fixtures, and the strategy selector is a rule-based recommendation API rather than a calibrated self-tuning optimizer. Peak process memory was unavailable in the current environment; managed allocation figures must not be read as peak memory.

## Ethical and reproducibility notes

Keep actual source authorship and commit history transparent. Do not fabricate commits, experiments or benchmark figures. Implement the core algorithms in this project instead of delegating their solution to an optimization library. Follow your university's academic integrity requirements.

## Phase 12 — local web experience

Run `dotnet run -c Release --project src/Chronos.Web --launch-profile http --urls http://localhost:5080` from the repository root, then open `http://localhost:5080`. The HTTP launch profile sets Development mode so the .NET static web asset manifest serves the generated Blazor CSS and JavaScript assets during local runs. The Blazor UI runs against a per-circuit scenario workspace; Cytoscape.js and Chart.js are included locally. Start with Demo Guide for the deterministic presentation sequence and Reset Demo to reload the route example. See [Phase 12 documentation](docs/phase-12-web-visualization.md) for features, limitations, verification and the route-block demonstration.
