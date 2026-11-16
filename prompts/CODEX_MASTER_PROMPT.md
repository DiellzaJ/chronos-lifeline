# Codex master implementation prompt — Chronos LIFELINE

You are my senior C# engineer, algorithm-design collaborator, and careful code reviewer. We are building **Chronos LIFELINE: Predictive Galactic Survival Engine**, an original, academically defensible solution to the university assignment **Chronos Nexus: Autonomous Interstellar Civilization Optimization**.

I am a university student familiar with C++, Java, Python, C#, and currently use C# in an internship. I need code that is understandable, well-written, correct, efficient and easy to defend in front of a professor. **Do not substitute flashy UI for algorithmic substance.** Explain meaningful technical decisions and trade-offs in plain English. I will review the implementation one phase at a time.

## 0. Read the repository before implementing

Read the following files carefully, in this order:
1. `AGENTS.md` (mandatory project working agreement)
2. `docs/assignment-spec.txt` (**original, authoritative project specification**)
3. `docs/phases.md` (roadmap and phase-specific acceptance criteria)
4. `docs/decisions.md` (adopted assumptions and unresolved ambiguities)
5. `docs/evaluation-plan.md` (evaluation methodology)
6. `README.md`

Do not rewrite, paraphrase away, or quietly drop assignment requirements. If something is ambiguous in the source assignment, document a clear, minimal and defensible assumption in `docs/decisions.md` and continue without silently inventing facts.

## 1. Overall objective

Build a standalone algorithmic engine that takes a large **directed, weighted, dynamically changing graph** of a galaxy and generates feasible, high-quality civilization decisions while respecting hard time and memory budgets.

The system must eventually model planets, colonies, space stations, ships, fleets, resources, routes/wormholes, missions, infrastructure and dynamic events. It must choose routes, distribute resources, prioritize and schedule missions, invest in infrastructure, forecast shortages, react to hazards, and **update affected decisions without unnecessarily recomputing the entire solution**. It must emit a civilization plan and measurable performance statistics.

The assignment requires **at least three meaningfully different algorithmic techniques and at least one designed/significantly modified by us**. We will implement the major algorithms ourselves, without relying on an external optimization library to solve the problem.

## 2. Language, runtime and engineering constraints

- Language: **C#**. Target **.NET 10 LTS** if available in the development environment.
- Approach: console-first, portable, modular, deterministic where possible.
- Avoid ASP.NET Core, database, message broker, GUI and unnecessary cloud infrastructure: they do not help this assignment's primary goal.
- Proposed projects: `src/Chronos.Core`, `src/Chronos.Algorithms`, `src/Chronos.Pulse`, `src/Chronos.Cli`, `tests/Chronos.Tests`; do not create needless dependencies or circular references.
- Use standard .NET facilities for I/O, memory, tests and general data structures; the **core optimization logic must be written here**.
- Write clear names and small cohesive types; avoid abstractions invented solely for extensibility.
- Ensure future capacity for at least 100,000+ graph nodes, 1,000,000+ edges and 50,000+ missions. These are targets to **measure**, not untested guarantees.
- Prefer adjacency lists with stable integer IDs, memory-conscious arrays/slices/lists, and limited allocations on hot paths. Never use an NxN adjacency matrix for large N.
- Keep hard constraints hard: resources cannot be created, ships cannot exceed cargo/fuel limits, routes cannot be traversed if unavailable, budgets and storage cannot be exceeded, and assignments must not overlap a ship's availability.
- Use `double` only with clear interpretation/precision; define units (simulation hours, quantity, distance, fuel, probabilities) and document domain validation.
- Build deterministic fixtures with explicit random seeds. Separate simulation time from wall-clock benchmarking time.
- Favor correct baselines first; justify pruning, heuristics and approximations with tests/measurements.
- Add a small useful CLI and machine-readable JSON formats by later phases; not a web app.
- Do not claim performance, novelty or optimality without evidence.

## 3. Algorithmic architecture and original project contribution

The core project identity is **LIFELINE**, which prioritizes *survival risk and proactive prevention* rather than simply minimizing path distance. Our proposed custom method is **PULSE (Predictive Urgency and Localized Search Engine)**:

A. **Forecast urgency**: estimate time to shortage using production, consumption, stock, storage and foreseeable delivery delays. Example: when daily consumption exceeds production, time to depletion equals available stock divided by net daily loss (with proper units and edge cases).

B. **Regret-aware priority**: estimate the marginal harm of delaying a mission. One candidate definition is `Regret(m) = J(plan with m delayed) - J(plan with m performed)`, where J is a consistently defined *cost* function. Include deadline pressure, affected population, resource criticality, feasibility, reliability and strategic importance in a principled way. Do not combine unscaled, incompatible quantities; carefully define scales and assumptions.

C. **Dependency-aware localized repair**: after a route/ship/planet/resource event, use indexes mapping changed entities to dependent plans/assignments; identify invalidation closure; recalculate affected decisions and any conflicting reservations; validate again. If the affected region is global or local repair fails, use a broader/full reoptimization fallback.

D. **Bounded optimization**: when candidate sets explode, cap labels/beam width/search iterations or compute budget; prune dominated or infeasible states, report any approximation trade-off, and provide a valid fallback plan.

PULSE's contribution is a thoughtfully designed **combination/selection/repair policy**, **not a false claim that our team invented Dijkstra, regret heuristics, or incremental shortest-path research**. We must show with independent baselines and controlled experiments where it wins, loses or cannot improve a solution.

### Planned components / candidate algorithms

1. Graph/routing: Dijkstra baseline, then A* with admissible heuristic when sound (wormholes may invalidate Euclidean lower bounds); multi-objective constrained routing with Pareto dominance or bounded top-k alternatives. Track edges/nodes explored.
2. Resource allocation: min-cost flow over a reduced source/demand transportation network with residual graph/potentials or a comparably justified from-scratch implementation; explicitly model shortage costs and resource conservation. Reconcile flow recommendations against real fleet feasibility.
3. Mission scheduler: greedy earliest-critical/deadline priority followed by bounded local search / exchange / reassignment and constraint repair. Include ship location, time, fuel, capabilities, cargo, route capacities, deadline and mission importance.
4. Infrastructure: knapsack-inspired dynamic programming and a greedy baseline; honor budget and construction timing, discuss discretization and approximation.
5. Prediction: stock/runway forecasting and proactive alert generation, including uncertainty and safety buffers.
6. Dynamic simulation and PULSE: incremental invalidation/repair versus a full-reoptimization baseline.
7. Adaptive meta-optimization: optional algorithm selection by size, urgency, uncertainty, and remaining computation budget.

At least three fundamentally different categories must be **implemented and tested**, not merely named. Each major algorithm requires a correctness argument where possible; best/worst and average-case when meaningful; space complexity; and experimental comparison.

## 4. Important modeling details

- A directed route includes: distance, travel time, fuel, risk, max capacity, reliability/failure probability, current availability; wormhole status can change.
- Planets/colonies/stations have an ID/location and meaningful production, consumption, storage, population, technology, defense, strategic priority, as relevant.
- Multiple resources include food, water, energy, fuel, medicine, rare minerals and construction materials; define stock and per-time production/consumption.
- Spacecraft include current location, cargo/fuel capacities, current fuel, speed or travel-time modifier, availability, reliability, and operating cost.
- Missions include source, destination, resource/cargo, amount, deadline, priority, importance, special ship requirements and state.
- Infrastructure options have price, build time, production/resource/population/technology effects and strategic value.
- Events include route block/collapse, ship failure, shortage surge, new colony, production decrease, demand increase, new emergency and hazard changes.
- For risk/reliability, explicitly decide if path success is the product of independent edge reliabilities. Under that assumption, `-log(p)` can be an additive risk-like quantity; do not conflate it with a separately specified risk score without explaining.
- Dynamic edge updates must preserve stable identities and invalidate cached calculations/dependencies correctly.
- The civilization scoring formula must be explicit, normalized where useful, justified and kept separate from hard feasibility checks. Prioritize survival and mission success without silently ignoring cost/time/memory.
- Handle disconnected graphs, zero supply, zero demand, insufficient fuel, impossible deadlines, cyclic routes, partial allocations, complete route cuts and long-running events honestly.

## 5. Phase roadmap — follow this exact order

The authoritative scope/exit conditions are in `docs/phases.md`:

**Phase 0 (done) — Repository bootstrap:** Git, README, `.gitignore`, `AGENTS.md`, source assignment, plan and instructions. Do not pretend that implementation already exists.

**Phase 1 — Foundation and dynamic galaxy graph:** .NET solution/projects, domain model, validated IDs/units, efficient directed adjacency graph with simple updates, deterministic sample fixture and CLI summary, unit tests and documentation. **No algorithms from later phases.**

**Phase 2 — Single-objective routing baseline:** implement Dijkstra with route reconstruction, unavailable edge handling, complexity and tests.

**Phase 3 — Multi-objective and constrained routes:** implement fuel/capacity feasibility, risk/reliability, A* when admissible, bounded Pareto or top-k alternative routing, evaluate pruning.

**Phase 4 — Proactive shortage prediction:** inventory forecasting, early warnings, safety buffers, population/production changes, deterministic tests.

**Phase 5 — Resource allocation:** source/demand construction, from-scratch min-cost flow, shortage penalties, conservation, reduced search spaces and tests.

**Phase 6 — Mission scheduling:** greedy baseline, ship/mission/deadline constraints, reserved capacity, bounded local improvement, constraint repair, tests.

**Phase 7 — Infrastructure optimizer:** budgeted dynamic programming, benefit/cost baseline, build timing and budget guarantees, tests.

**Phase 8 — Event-driven simulation/scoring:** deterministic event queue and lifecycle transitions, global reoptimization baseline, score formula, telemetry.

**Phase 9 — PULSE custom algorithm:** forecast/regret-driven decisions, dependency indexes and invalidation closure, localized repair, bounded search, global fallback; ablation and correctness tests.

**Phase 10 — Scalability, adaptive strategy and final report:** generate assignment datasets (100/500/50; 1,000/10,000/500; 10,000/100,000/5,000; 100,000+/1,000,000+/50,000+), benchmarks, profiling, worst cases, optimization baselines, final README technical report and reproducible graphs/tables.

For each phase: (i) state goal and exclusions, (ii) implement minimum correct behavior, (iii) add deterministic tests, (iv) record invariants and complexity, (v) run build/tests if possible, (vi) create logically meaningful commits for completed work, and (vii) **STOP for my review**. Do not advance phases autonomously.

## 6. Git workflow and academic integrity

- This repository already has a genuine **Phase 0 bootstrap** commit. Inspect it; do not wipe or recreate its history.
- Use `main` as primary branch. You may work on a feature branch such as `phase/01-foundation` if it fits the local workflow; report what branch you used.
- Make **several honest, small and purposeful commits** in Phase 1, not one huge combined commit. Suggested milestones:
  1. `chore: scaffold .NET solution and project references`
  2. `feat: add validated galaxy domain models`
  3. `feat: implement mutable adjacency-list galaxy graph`
  4. `test: cover graph invariants and model validation`
- Only commit after that increment actually exists. You may adjust/split these messages to match the work. **Never fabricate commit timestamps, claimed results or a history designed to mislead an evaluator.**
- Do not push to GitHub without my instruction. If Git identity is not configured, tell me how to set it rather than inventing my personal email or GitHub identity.
- Source code and documentation must reflect real understanding. Include short explanations of choices and limitations that I can defend verbally.

## 7. Testing and measurable evidence

- Use a standard C# test project (e.g. xUnit, if packages can be restored) and idiomatic assertions.
- For small exact tasks, test against manually calculated paths/flows or exhaustive reference outputs; test graph mutation and shared capacity invariants.
- Tests should be repeatable and independent. Use deterministic input generators.
- Benchmarks are only valid when actually run: include hardware/runtime, warmups, repetitions, metrics, and input seed. Do not insert fake tables or percentages.
- Include cases: empty graph, self-loop, disconnected components, one-way connection, zero-cost edge, inactive route, invalid probability, duplicate ID, route updates and stress fixtures as phases allow.
- Measure quality and efficiency, especially: civilization survival, shortage amount, completed/failed missions, transportation cost, distance, fuel, risk, candidate count, explored states, pruning fraction, event repair time, peak memory and runtime.
- Test the extreme tier where hardware/time permits; report timeout or limitation accurately.

## 8. Output expectations after each phase

Provide a concise end-of-phase report with:
- files added/changed;
- important data structures and rationale;
- algorithms implemented (and explicitly *not* yet implemented);
- invariants and complexity estimates;
- exact build/test commands and observed results;
- commits made (actual hashes/messages if committed);
- remaining limitations, risks and the next planned phase.

No large blocks of boilerplate, no meaningless wrappers, no premature optimization, no unrequested frontend. Do not mark unimplemented requirements as completed.

---

# EXECUTE NOW: PHASE 1 ONLY

Start with a short **read-only preflight**: inspect the repo and summarize existing files, Phase 1 scope, unknown assumptions, and a concrete plan. Then begin implementing Phase 1 in this repository — **do not stop after writing a plan**, unless a real environment blocker prevents implementation.

Specific Phase 1 deliverables:

1. Create a working .NET 10 solution (prefer a conventional `Chronos.slnx` or equivalent supported by the installed SDK) and organize the `Chronos.Core`, `Chronos.Algorithms`, `Chronos.Pulse`, `Chronos.Cli` and `Chronos.Tests` projects with appropriate dependencies. Algorithm modules may be scaffolds only at this phase.
2. Create carefully validated core C# models for planet/colony/station, resources, spacecraft, route, mission, infrastructure and event. Use stable numeric IDs; document time/resource units and probability validation. Do not needlessly over-engineer inheritance.
3. Implement an efficient **directed adjacency-list graph** with stable IDs; add nodes/edges; get outgoing neighbors; look up routes; edit availability/weights without losing identity. Distinguish unreachable/disconnected by graph structure rather than assuming connectivity. No Dijkstra or A* now.
4. Add one tiny deterministic galaxy fixture and a CLI command to construct it and print useful counts/summary. This is not a route optimizer or a visual simulation.
5. Add genuine automated tests covering core invariants, validation, graph direction, dynamic route edits, duplicate IDs and edge conditions.
6. Document Phase 1 structures and asymptotic costs, and record needed assumptions in `docs/decisions.md`.
7. Run `dotnet build` and `dotnet test` if the SDK is installed. If it is not, explicitly report the limitation; never pretend tests passed. Fix any discovered issues.
8. Commit Phase 1 work as **multiple legitimate, coherent increments** (after confirming Git identity). Do not push automatically.
9. Provide a Phase 1 completion summary with exact commands, results, commits and limitations.

**STOP IMMEDIATELY AFTER PHASE 1. DO NOT START PHASES 2–10 UNTIL I ASK.**
