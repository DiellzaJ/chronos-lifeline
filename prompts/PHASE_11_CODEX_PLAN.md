# Chronos LIFELINE — Phase 11: Interactive Simulation & Custom Scenarios

**Implementation prompt for Codex — based on the latest reviewed GitHub `main`**  
Repository: `https://github.com/DiellzaJ/chronos-lifeline`  
Reviewed commit: `2878df331a2423b7aa56077b697e83c9eb16e769` (Phase 10 complete)  
Target: C# / .NET 10, console-first. Do NOT change GitHub remote or push without the user's explicit authorization.

## Mission

Act as an experienced C# engineer who also understands algorithms and academic evaluation. Implement **Phase 11 only**: an interactive, validated, reproducible scenario-workspace interface that lets a student or examiner change the input galaxy and execute the **existing** algorithms with real results, then compare two snapshots. Phase 11 is a usability/evaluation extension, not a new optimizer or a substitute for the professor's original assignment. Keep every Phase 1–10 feature working.

Before editing anything, read `AGENTS.md`, `docs/assignment-spec.txt`, `docs/phases.md`, `docs/decisions.md`, `docs/phase-8-event-simulation.md`, `docs/phase-9-pulse.md`, `docs/phase-10-evaluation.md`, `README.md`, and the full source/test code for models, graph, scheduling, simulation, PULSE, generator, existing JSON, and CLI. Inspect the **current** working tree and git status; the reviewed commit above is only a starting reference, not permission to overwrite newer changes. If code differs, reconcile this plan against the actual latest code before proceeding. Do not fabricate test results or commit history.

## Verified repository facts to preserve

- The solution has `Chronos.Core`, `Chronos.Algorithms`, `Chronos.Pulse`, `Chronos.Evaluation`, `Chronos.Cli`, and `Chronos.Tests`.
- `ExampleGalaxy.Create()` supplies a fixed tiny demonstration. Most legacy CLI commands use fixed examples.
- `GalaxyGraph` uses stable numeric IDs and has `AddLocation`, `UpdateLocation`, `AddRoute`, `UpdateRouteMetrics`, and `SetRouteAvailability`; models are validated immutable snapshots and graph changes require serialized access.
- `GalaxyDatasetGenerator.Generate(tier, seed, shape)` creates deterministic forward-directed DAGs with a connected chain and shortcuts. Keep existing generator semantics, do not describe these datasets as diverse galaxy topologies.
- `RouteDatasetJson` currently loads/writes **route-query** version-1 JSON with locations, routes, spacecraft and missions, and requires a valid route query. It lacks infrastructure and polymorphic events. Preserve `generate`, `route-json`, and their output compatibility.
- `SimulationScenario` accepts galaxy, spacecraft, missions, events, horizon, scheduling and scoring policies. `SimulationEngine` currently performs **global scheduler reruns**. It can execute **direct delivery legs**, not positioning legs. Scores are illustrative, not official weights.
- `PulseReplanner.Replan` takes a **post-event** graph and current snapshots, previous plan, triggering event, time and options. PULSE performs dependency-indexed local repair or safe fallback. It is **not integrated into `SimulationEngine`** and should be clearly labeled as an independent repair demonstration/comparison.
- Current README and docs report 232 passing tests in Phase 10. This is historical evidence; rerun tests before claiming any Phase 11 results.

## Phase 11 design constraints

1. Preserve all existing public command signatures and outputs unless additive help/documentation is needed. In particular, `example`, `route`, `route-astar`, `route-options`, `routing-compare`, `forecast`, `forecast-compare`, `allocate`, `schedule`, `infrastructure`, `simulate`, `pulse-compare`, `benchmark`, `generate`, `route-json`, `select`, `pulse-benchmark`, and `schedule-benchmark` must remain callable and compatible.
2. Implement a **single interactive workspace** that stores a scenario snapshot with galaxy, ships, missions, infrastructure, dynamic events, configuration and metadata. Use immutable replacements/validated transactional updates so failed edits do not partly mutate the workspace. Prefer reuse of existing domain constructors and graph copy helpers over new parallel domain models.
3. Keep console I/O in `Chronos.Cli`. Put parsing/validation/serialization and workspace-independent scenario services in an appropriate reusable module (e.g. `Chronos.Evaluation/Scenarios`), ensuring project references remain acyclic. No database, web API, frontend, ORM or third-party optimization solver.
4. Use deterministic ordering for listing and JSON export. Provide `seed` controls for generated inputs. Avoid a global random seed reused accidentally across separate examples. Preserve graph identity and verify reference IDs.
5. No hardcoded *algorithm outputs* or fake improvements. All route/forecast/allocation/schedule/infrastructure/simulation results must come from existing services. The output must state the actual solver mode, constraints, skipped decisions, and known limitations.
6. Respect performance: listing 100,000 planets or one million routes must be paginated/filterable and never printed by default. Do not automatically execute large scheduling/simulation as a side-effect of loading/generating data. Provide clear warnings or require explicit confirmation for expensive operations and document time/memory limits.
7. Phase 11 MUST NOT silently integrate PULSE into the simulator, claim exact counterfactual regret, claim adaptive learning, claim globally optimal galaxy plans, or invent an official hidden competition protocol. Those would require separate validation and scope.

## Detailed work breakdown and acceptance criteria

### 11.1 — Scenario workspace and editing invariants

Build a workspace controller/entity independent of CLI display. It should hold **original baseline snapshot**, **working snapshot**, optional **last run result**, and a clear revision/dirty indicator. Allow: `reset`, `clone baseline`, `show summary`, `list by entity type with paging/filtering`, and updates by stable ID. Editable fields include, at minimum:

- Location: population, strategic importance and one resource's stock, storage limit, production and consumption rates.
- Route: availability, risk, reliability, time, fuel, capacity (and distance if compatible with safe domain construction).
- Spacecraft: cargo capacity, current fuel, availability and relevant capabilities; ensure current fuel remains within capacity.
- Mission: priority, deadline, cargo amount, resource type, source/destination IDs and required capabilities.
- Infrastructure: cost, construction duration, effects and strategic value.
- Dynamic events: add/remove supported event types at supplied simulation hours, with their required typed payloads.

Use a **candidate copy → validation → atomic replace** rule. Reject duplicate IDs, unknown references, impossible numeric values (NaN/infinity, negatives where prohibited), invalid enum strings, stock over capacity, fuel over capacity, and events outside the chosen horizon. Display actionable validation errors and avoid crashes for normal input mistakes. Distinguish edits to the initial scenario from **events occurring later during simulation**. Never edit a simulation result as if it were the original input.

Acceptance: editing a value changes the working snapshot; baseline remains intact; invalid edit leaves the working snapshot unchanged; `reset` restores equality with baseline.

### 11.2 — Full scenario JSON without breaking route-query JSON

Implement an explicit, documented, versioned **full scenario** format in e.g. `Chronos.Evaluation/Scenarios/ScenarioJson.cs`, separate from `RouteDatasetJson`, or an equally safe additive format. Include: locations with resources, routes, spacecraft, missions, infrastructure, dynamic events, horizon, scheduling configuration and scoring policy, plus optional seed/name. For polymorphic events use a defined `type` discriminator (route changed, resource changed, ship incident, population changed, colony discovered, mission generated), with typed payloads and meaningful unknown-type errors. For `RouteChangedEvent`, explicitly serialize `newMetrics` and reason. Use existing model constructors for validation.

Commands should support `save scenario.json`, `load scenario.json`, and `validate scenario.json`; add a noninteractive option such as `scenario-run scenario.json --mode simulate` suitable for automated checks. Make JSON round trips deterministic (byte-identical when appropriate after canonical ordering, or semantic equality if formatting differs). Add tests for every event variant, incomplete/malformed input, duplicate IDs, unknown route, invalid horizon, backwards-compatible legacy route JSON. **Do not break** `route-json` or `generate`. A separate `import-route-dataset` adapter for existing generated route JSON is strongly preferred: make clear that such documents do not include events/infrastructure, and choose explicit defaults rather than inventing full simulation facts.

Acceptance: a custom scenario can be exported/imported with equivalent data and executed; old route-json fixtures continue passing.

### 11.3 — Interactive CLI and optional noninteractive commands

Add `interactive` (and `--help` with usage) while preserving existing top-level commands. Sample menu:

```
CHRONOS LIFELINE — Scenario Workspace
1. Load example / import scenario / import route dataset / generate seeded tier
2. View summary; list/show a planet, route, ship, mission or event by ID
3. Edit initial state: resources, planets, routes, ships, missions, infrastructure
4. Add or remove a scheduled dynamic event
5. Run: route, forecast, allocate, schedule, infrastructure, simulate
6. Compare baseline vs edited scenario
7. PULSE repair demonstration (separate from simulation)
8. Save / load / reset scenario
0. Exit
```

Names and menu numbers are illustrative; implement user-friendly equivalents. Accept cancel/back and EOF without infinite loops; use `CultureInfo.InvariantCulture` for saved machine formats and show expected units in prompts. Do not force loading the entire giant graph on screen.

Acceptance: a person can change route availability and mission cargo from the terminal, run actual planning, inspect reasons for rejection and then save the modified data.

### 11.4 — Real algorithm invocation on a selected working snapshot

Adapt CLI orchestration so algorithms accept a user-supplied scenario instead of constructing `ExampleGalaxy` inside every command. Keep legacy commands unchanged. Support:

- `route`: Dijkstra or A*, selected metric, reachable/unreachable + graph revision + stats. A* heuristic validation/fallback must stay intact.
- `forecast`: select planet/resource and horizon; show stockout warning and dispatch guidance as estimates, not accomplished deliveries.
- `allocate`: select resource/horizon/quantum; show proposed flows, shortages, conservation and the limitations of assignment to a ship.
- `schedule`: baseline vs improved; show assigned/unscheduled count, utility, ship/route/deadline explanations and bounded-search settings.
- `infrastructure`: select budget/quantum/horizon and show recommendations; do not pretend facilities have already been constructed.
- `simulate`: run from a fresh snapshot, report event order, outcomes, shortage/waste/score and unsupported repositioning proposals; remind that simulator uses global reruns.

Decide whether advanced runner methods need thin adapters; don't clone algorithms and don't change solver semantics merely to support UI.

Acceptance: changing user input can legitimately change the route/forecast/schedule/simulation outcome on appropriate controlled fixtures; unchanged inputs repeat same substantive results.

### 11.5 — Before/after comparison and traceability

Provide a **controlled comparison** from baseline and edited snapshots under the same algorithm, horizon and configuration. Show input differences first (entity ID + field + old/new), then comparable metrics. Depending on mode, show:

- route path, cost, reachable status, settled nodes and examined edges;
- forecast stockout/safety/dispatch times;
- allocation flow, shortages, conservation and costs;
- scheduling assigned/unscheduled counts, mission utility and route score;
- simulator completed/failed missions, shortage/waste, illustrative score, global reruns, elapsed time.

Explain when results are *incomparable* because the user altered horizon, scoring weights or algorithm settings. Surface actual algorithm work, avoid saying every change improves results, and do not label one-off diagnostic timings as rigorous benchmark evidence. Support save of a comparison report as structured JSON optionally.

Acceptance: controlled test fixture with baseline route 1→2→3 and an alternative 1→3 shows different selected route after blocking one edge (or an honestly unreachable state). Test a ship-capacity reduction with a mission that becomes infeasible, preserving correct unscheduled reasoning.

### 11.6 — PULSE interactive **demonstration**, not simulator integration

Provide an optional explicit `pulse-preview` mode, separate from `simulate`:

1. Starting with a feasible previous plan from the pre-event state, create an event and **apply it to a cloned post-event graph/state** using valid existing event semantics.
2. Call the actual `PulseReplanner.Replan` or `Compare` with previous plan, triggering event, current ships/missions, `nowHours` and options; follow its post-event contract exactly.
3. Display seeded/affected/preserved missions, whether localized repair happened, fallback reason, assigned utility/count, route score, elapsed diagnostics and managed allocated bytes (NOT peak resident memory).
4. If safe event application is not implemented for a particular event, reject it transparently; don't silently fake an event. For new or unrepresented missions, existing PULSE semantics may trigger full-scheduler fallback.

Do not advertise this as the internal algorithm used by `SimulationEngine` unless you independently implement and prove a separate integration, which is **out of scope** for Phase 11.

Acceptance: a controlled route-event test triggers local PULSE repair/preservation correctly; a cap or unsupported change triggers explicit fallback/refusal, never an invalid merged plan.

### 11.7 — Tests, docs, report and Git

Extend `Chronos.Tests` with focused unit/integration tests for:

1. Edit/reset invariants, stable IDs, invalid input rollback and validation messages.
2. Full JSON roundtrips (all supported event types), malformed/unknown types, missing mandatory data, old route query compatibility.
3. Interactive UI parsing, cancel/EOF, pagination and avoiding accidental large calculations.
4. Real algorithms on modified scenarios; no fixture-only accidental fallback.
5. Baseline-vs-edited comparison and deterministic output with same seed.
6. PULSE preview's post-event contract, local repair, global fallback and non-integration disclaimer.
7. Existing core regression suite still passes.

Update `AGENTS.md` only if necessary, `docs/phases.md` (Phase 11), `docs/phase-11-interactive-scenarios.md` (design, architecture, input schema, correctness, complexity, limitations, examples), and `README.md` (short interactive demo and CLI commands). Add a small `testdata/scenarios/` with a few intentionally designed human-readable example files, including: route blocked, food shortage, insufficient ship cargo, and emergency mission; no fabricated observations.

Commands to execute and report when available:

```
dotnet build -c Release --disable-build-servers
dotnet test -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Cli -- interactive
dotnet run -c Release --no-build --project src/Chronos.Cli -- scenario-validate testdata/scenarios/<example>.json
dotnet run -c Release --no-build --project src/Chronos.Cli -- scenario-run testdata/scenarios/<example>.json --mode simulate
```

These are *planned* commands; only document exact supported syntax after implementing. Do not assert that the commands already exist.

### Recommended incremental commits (only after real work)

1. `feat: add validated scenario workspace and snapshot editing`
2. `feat: support full scenario JSON roundtrip and event discriminators`
3. `feat: add interactive console scenario editor`
4. `feat: run existing optimizers on custom scenario snapshots`
5. `feat: compare original and edited scenario outcomes`
6. `feat: expose separate PULSE repair preview on user scenarios`
7. `test: cover interactive scenarios and regression invariants`
8. `docs: report Phase 11 design, limits and reproducible demos`

Use a separate `feat/phase-11-interactive-scenarios` branch if appropriate. Do not create empty/ceremonial commits and do not rewrite history. Preserve each small green checkpoint. **No push to GitHub unless I explicitly authorize it**.

## Non-negotiable honesty and evaluation boundaries

- Phase 10 route-query JSON is not a full hidden competition protocol. Phase 11's scenario format is an extension, not the professor's official API.
- PULSE currently repairs a post-event **plan** in a separate component, not `SimulationEngine`'s runtime.
- The simulator's direct-leg-only behavior and full global replans must remain explicit.
- Forecasts are advice. Allocation and infrastructure outputs are proposals, not automatically executed projects.
- The normalized score uses illustrative weights; do not claim an officially graded score.
- Heuristic scheduling and bounded multi-objective search are not globally optimal.
- Managed allocated bytes ≠ peak resident memory. Small fixture observations ≠ extreme-scale end-to-end proof.
- Keep deterministic, correct behavior ahead of visual polish; ASCII/text UI is enough.

## Stop condition and deliverables

Start by summarizing the current implementation dependencies and outlining a **short implementation plan** (do not ask the user to reconfirm what has already been authorized). Then implement **Phase 11 only**, with meaningful incremental commits, tests, practical console demos, updated docs and clear migration/compatibility statements. If a nontrivial gap cannot be safely resolved within Phase 11, document it rather than pretending completion. At the end, report: changed files, implemented commands, sample usage, test/build command outputs, commits, limitations and any items deferred. **STOP and wait for explicit approval before pushing or beginning another phase.**
