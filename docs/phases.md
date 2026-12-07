# Chronos LIFELINE — development roadmap

This roadmap covers the assignment end-to-end. Work sequentially. Phases 1–11 are complete. Phase 12 was explicitly authorized as a visualization/presentation layer over the existing algorithms; it adds no new optimization algorithm.

## Phase 13 — autonomous integration and final repository preparation
**Status:** milestones 1–3 complete; Web integration, integrated CLI mode, README rewrite and final development-file cleanup remain. The authorized scope is the Phase 13 plan supplied for this task; work is isolated on `feat/phase-13-final-integration` from the clean local `main` containing Phase 12.

- Integrate forecasting, resource allocation, deterministic supply-mission proposals, existing scheduling and chronological execution while preserving conservation and hard feasibility constraints.
- Introduce an above-algorithm replanning strategy contract; preserve default global behavior and add actual PULSE event-driven repair with verified fallback diagnostics.
- Evaluate uncertainty assumptions and planning strategies with deterministic repeated runs, measured budgets and honest quality/runtime/resource reporting.
- Expose real integrated execution through the existing Web UI and CLI with structured results and backward-compatible scenario JSON.
- Rewrite README as a concise product guide and assignment-compliant technical report.
- Only after all work and evidence is complete, untrack local development docs/prompts/guidance while retaining source code, tests, fixtures and configuration.
**Exit:** integrated execution works from Web and CLI, PULSE participates in chronological replanning, experiments and limits are documented, tests/build/browser checks are reported truthfully, and the current tracked tree is professionally documented without internal development instructions.

## Phase 0 — Repository bootstrap (complete)
- Git repository, `.gitignore`, `.editorconfig`, README, instructions, assignment copy, roadmap and Codex master prompt.
- One genuine bootstrap commit; runtime implementation was added in Phases 1–11 below.

## Phase 1 — Foundation & dynamic graph
**Status:** complete. See [foundation report](phase-1-foundation.md) and README for implementation, validation and limitations.

**Goal:** compile a minimal .NET 10 multi-project solution with validated domain models and a directed graph.
- Create solution/projects: `Chronos.Core`, `Chronos.Algorithms`, `Chronos.Pulse`, `Chronos.Cli`, `Chronos.Tests` (sane references; future modules can initially be empty).
- Implement only required models/types/validation for locations, planets, resources, spacecraft, missions, infrastructure, routes and dynamic events.
- Establish time, resource, probability and ID conventions.
- Implement adjacency-list graph with integer IDs; support adding vertices/routes, looking up neighbors and enabling/disabling or editing route properties without losing ID identity.
- Deterministic small fixture and a CLI entry point that prints summary information (no optimization yet).
- Unit tests: directed edges, stable IDs, mutation and availability behavior, invalid values, disconnected graphs, empty graph and duplicate IDs.
- Document invariants, data structure choices and their asymptotic costs.
**Exit:** `dotnet build` and `dotnet test` pass where tooling is available; no route planning, forecasting or scheduling is implemented.
**Example meaningful commits:**
1. `chore: scaffold .NET solution and project references`
2. `feat: add validated galaxy domain models`
3. `feat: implement mutable adjacency-list galaxy graph`
4. `test: cover graph invariants and model validation`

## Phase 2 — Shortest-path baseline
**Status:** complete. See [routing report](phase-2-routing.md) and README for implementation, correctness, costs and observed validation.

- Implement Dijkstra with a priority queue for nonnegative additive weights and reconstructable routes.
- Handle inaccessible routes and unreachable destinations.
- Use a weighted single-objective travel metric with explicit units.
- Validate against manual tiny graphs and a small reference implementation.
- Record nodes explored, relaxations, complexity and runtime.
**Exit:** deterministic correct shortest paths for appropriate metrics.

## Phase 3 — Constrained / multi-objective routing
**Status:** complete. See [constrained routing report](phase-3-constrained-routing.md) for constraints, scoring, A* safety, pruning, cap-loss examples, costs and observed comparisons.

- Mission-sensitive distance/time/fuel/risk score with normalization or documented scaling.
- Fuel and route-capacity feasibility; reliability composition with documented assumptions.
- A* when admissible heuristic exists; fall back to zero heuristic when wormholes break distance lower bounds.
- Implement a bounded Pareto-label or k-candidate search with dominance/pruning; explain lost optimality when labels are capped.
- Compare feasibility, quality, explored states and memory against Phase 2 baseline.
**Exit:** several feasible route choices and an explicit quality/computation tradeoff.

## Phase 4 — Shortage prediction
**Status:** complete. See [forecasting report](phase-4-shortage-forecasting.md) for units, safety/deadline conventions, snapshot changes, correctness, costs, tests and the reactive-baseline comparison.

- Forecast stock using production/consumption and storage bounds, including zero/positive net change.
- Trigger proactive supply alerts with deadlines and safety stock.
- Handle time/quantity units and unexpected production or population changes.
- Compare early-warning behavior with a no-forecast baseline.
**Exit:** reproducible shortage alerts and edge-case tests.

## Phase 5 — Resource allocation
**Status:** complete. See [allocation report](phase-5-resource-allocation.md) for the integer flow model, source/demand construction, reduction, conservation, shortage semantics, proofs, costs, tests and limitations.

- Define supply/demand over candidate source-destination pairs; build a reduced transportation network.
- Implement minimum-cost flow (e.g. successive shortest augmenting path with residual edges and potentials), not an external solver.
- Include shortage penalties and quotas/capacities; return partial or infeasible allocations safely.
- Document relaxation vs ship scheduling and validate conservation of stock.
- Test against tiny exhaustive scenarios and an independent simple baseline.
**Exit:** feasible resource allocation proposals with verified conservation.

## Phase 6 — Fleet and mission scheduling
**Status:** complete. See [mission scheduling report](phase-6-mission-scheduling.md) for the deterministic greedy baseline, route/ship constraints, reservations, bounded improvement, correctness, costs, tests and limitations. Phase 7 was subsequently authorized and is complete below.

- Deterministic priority/urgency heuristic using mission deadlines, ship position, capabilities and availability.
- Enforce ship cargo/fuel/availability, route capacities and inventory reservation.
- Add bounded local improvement (swap/move/reassign) and constraint repair; support unscheduled missions.
- Compare with first-feasible greedy baseline and document computational budgets.
**Exit:** feasible multi-ship schedules with measurable gains/losses.

## Phase 7 — Infrastructure construction
**Status:** complete. See [infrastructure report](phase-7-infrastructure-optimization.md) for the configurable benefit model, conservative budget units, 0/1 DP, greedy baseline, time horizon, correctness, costs, tests and limits. Phase 8 was subsequently authorized and is complete below.

- Define construction choices, resource impact, budget and construction delay.
- Implement budgeted knapsack-style dynamic programming on discretized budget and discuss precision/complexity.
- Compare to greedy benefit/cost baseline; consider prerequisite constraints if modeled.
- Test zero budget, unaffordable, equal benefit and large budget cases.
**Exit:** auditable construction recommendations that never exceed budget.

## Phase 8 — Event-driven simulator and evaluation
**Status:** complete. See [event simulation report](phase-8-event-simulation.md) for deterministic queue ordering, event effects, resource/cargo lifecycle, the global-rerun baseline, scoring, telemetry, tests and limitations. Phase 9 was subsequently authorized and is complete below.

- Implement discrete simulation steps/event queue: wormhole collapse, piracy, route change, ship loss, demand shock, new colony, emergency mission, etc.
- Track mission lifecycle and in-flight cargo consistently; do not double-count resources.
- Implement complete reoptimization baseline after each event.
- Define and document a transparent civilization scoring function, penalties and normalization.
- Collect metrics, deterministic scenarios, feasibility checks and reference reports.
**Exit:** end-to-end CLI simulation and baseline event rerun.

## Phase 9 — PULSE algorithm and localized repair
**Status:** complete. See [PULSE report](phase-9-pulse.md) for urgency/regret units, reverse indexes, dependency closure, local repair, hard-constraint validation, fallback budgets, baseline comparison, complexity and limitations. Phase 10 was subsequently authorized and is complete below.

- Define urgency and opportunity cost/regret from delaying a mission (units and baseline model must be explicit).
- Maintain dependency indexes mapping changed routes/ships/planets/resources to affected assignments.
- Compute invalidation closure where dependencies propagate, repair only the affected subproblem, revalidate impacted reservations and fallback to broad/full replanning when required.
- Limit candidates and time/space budgets; prune infeasible states and use incremental state updates.
- Compare versus full replanning and blind greedy: quality, runtime, memory, and failure cases.
**Exit:** novel algorithm with pseudocode, correctness arguments for hard constraints, complexity bounds and honest limitations.

## Phase 10 — Adaptive algorithm selection, scaling & final technical report
**Status:** complete. See [final evaluation report](phase-10-evaluation.md) for deterministic tier generation, repeated route/scheduler/PULSE measurements, worst-case observations, selector policy, JSON interface, complexity and explicit experimental limits.

- Optionally adapt strategy by graph size, urgency, uncertainty and compute budget, with deterministic fallback.
- Deterministic generators for specified small/medium/large/extreme tiers; hidden-data-ready JSON input and machine-readable output.
- Benchmark suite with repeated runs, profiling, worst-case tests and search-space-reduction ablations.
- Optimize only measured bottlenecks; maintain correctness tests.
- Complete README technical report: formal problem, model, algorithms, pseudocode, correctness, best/worst/average where meaningful, space, baselines, plots, tables, limitations, conclusions.
**Exit:** reproducible package with executable tests, docs and observed results, no invented numbers.

## Phase 11 — Interactive simulation & custom scenarios
**Status:** complete. See [Phase 11 report](phase-11-interactive-scenarios.md) for the full scenario schema, workspace invariants, CLI examples, complexity and limitations.

- Add a validated baseline/working scenario workspace with transactional edits, reset, revision tracking, filtering and pagination.
- Add a full versioned scenario JSON format while preserving the Phase 10 route-query format and commands.
- Run existing route, forecast, allocation, scheduling, infrastructure and simulation algorithms against custom snapshots; do not add a new optimizer.
- Compare baseline and working inputs/results. Expose PULSE through a separate post-event preview, not through simulator integration.
- Add deterministic examples, tests and documentation for editing, imports, event payloads and result boundaries.
**Exit:** custom scenarios load, validate, edit, export and execute through existing algorithms; automated tests and the Release build pass.

## Phase 12 — Web visualization and presentation interface
**Status:** complete. See [Phase 12 web report](phase-12-web-visualization.md) for the Blazor architecture, screen behavior, session state, browser-rendering limits, verification and presentation walkthrough.

- Add an ASP.NET Core Blazor Web App on .NET 10 with Interactive Server rendering and a scoped scenario workspace per circuit.
- Visualize the directed multigraph with Cytoscape.js while preserving stable route IDs and bounding browser-rendered data.
- Expose existing routing, scenario editing/JSON, forecasting, allocation, scheduling, infrastructure, simulation and separate PULSE preview through thin UI orchestration.
- Show only actual result values and checkpoint charts; do not reinterpret one-off execution times as benchmarks.
- Add web-layer tests, a deterministic demo guide and local running instructions.
**Exit:** the web application builds and launches, screens call existing algorithms, automated tests pass, and documentation states the limits of the browser renderer and algorithm models.

## Phase 13 — Autonomous integration and interactive operations
**Status:** implementation complete; Chrome interaction verification remains outstanding because the app viewport rendered blank during the available browser check. See [Phase 13 integration log](phase-13-final-integration.md) and [evaluation/model review](phase-13-evaluation.md).

- Compose existing forecast, allocation, scheduling, simulation and infrastructure methods in a reusable autonomous-planning pipeline; keep proposals distinct from executed outcomes.
- Integrate global-baseline, full-improved and PULSE-backed replanning into chronological simulation with truthful repair/fallback diagnostics.
- Add deterministic end-to-end evaluation, explicit travel-time stress cases, raw results and a review of the illustrative score against assignment requirements.
- Expose the complete pipeline in the Web experience and a structured integrated CLI mode while preserving existing entry points.
- Replace the README with a concise product overview and technical report.
**Exit:** algorithm, library, CLI and Web changes are implemented and automated tests pass; browser interaction is still an unverified behavior per the Phase 13 work log.

## Commit discipline
- Commit changes as logically completed, tested increments; avoid a single giant commit.
- Do not artificially backdate commits, invent implementation history, or commit failed/unverified claims.
- No automatic `git push`. Review each phase before moving on.
