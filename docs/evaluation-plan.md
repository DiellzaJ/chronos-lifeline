# Evaluation plan (to be executed, not fabricated)

Phase 11 scenario comparisons are controlled repeat calls to existing algorithms, not benchmark experiments. Report the actual returned objective/statistics and any configuration mismatch; do not infer speed/quality gains from before/after values. Scenario JSON fixtures are for correctness and demonstrations. PULSE preview elapsed/managed allocation fields are single-call diagnostics; managed allocated bytes are not peak resident memory.

## Assignment dataset tiers

| Tier | Planets | Routes | Missions |
|---|---:|---:|---:|
| Small | 100 | 500 | 50 |
| Medium | 1,000 | 10,000 | 500 |
| Large | 10,000 | 100,000 | 5,000 |
| Extreme | 100,000+ | 1,000,000+ | 50,000+ |

Input structure, density, hazard profile and number of resource types must be recorded. Hidden final data is unknown.

## Method

1. Use fixed scenario seeds, deterministic input generation and known runtime/SDK/CPU settings.
2. Verify feasibility and numerical correctness before measuring speed.
3. Warm up the runtime and run multiple repetitions; report median, distribution and peak memory.
4. Compare both solution quality and resources consumed (runtime, memory, states and edges explored).
5. Compare at least: Dijkstra vs A* where A* uses an admissible heuristic; greedy scheduling vs bounded local search; no-forecast vs forecast; global rerun vs PULSE localized repair; pruning on vs off.
6. Where tractable, compare algorithms to exact small-case oracles; for approximate solutions report gap/uncertainty when measurable.
7. Record input sizes, assumptions, timeout rate and any infeasible or unsolved cases.
8. Separate performance of initial optimization, each event update, and whole simulation.

## Adversarial scenarios

- **Broken Bridge:** a high-traffic wormhole collapses or a graph cut separates regions.
- **Silent Famine:** shortage forecast must trigger before an actual deficit.
- **Fleet Collapse:** concurrent ship failures invalidate several assignments.
- **Domino Crisis:** energy production decreases, indirectly affecting other resource flows.
- **Unreachable Colony:** no route can satisfy a mission; planner must report infeasibility.

## Core telemetry

Civilization score (after its formula is documented), survival %, shortage amount, waste, successful and failed missions, distance, fuel, operational cost, accumulated risk, explored nodes/states, candidate count, estimated pruning reduction, number of events, repair time, full optimization time, execution time, peak memory, and feasibility violations (expected to be zero in accepted plans).

**Focused Phase 3 comparisons have been run only on two tiny hard-coded fixtures.** Their warmups/repetitions, timing ranges, managed allocation measurements, structural peaks and limitations are recorded in `phase-3-constrained-routing.md` and reproduced by `routing-compare`. They do not establish increasing-size scalability, general speed or peak resident-memory conclusions. Phase 2's single CLI timing remains diagnostic. The full dataset tiers, repeated adversarial experiments and peak resident-memory evaluation above remain future work; populate those results only after actually running them.

**Phase 4 adds deterministic early-warning checks, not an end-to-end outcome experiment.** `forecast-compare` contrasts forecast attention/dispatch deadlines with reactive empty-stock detection on identical no-delivery snapshots. The observed table and 300 seeded stock-accounting oracle cases are documented in `phase-4-shortage-forecasting.md`. No survival, delivery success, runtime scalability or peak-memory improvement is inferred. Forecast/no-forecast comparisons of executed civilization plans remain future simulation/evaluation work.

**Phase 5 adds exact small-model correctness/quality checks, not scaling results.** Ninety exhaustive integer flow networks and ninety exhaustive transportation tables check sent flow/objective/conservation; a test-only greedy counterexample costs 100 versus 2 for residual repair. The observed allocation CLI example and all modeling/quantization/fleet limitations are in `phase-5-resource-allocation.md`. No executed delivery, global civilization optimality, runtime improvement or extreme-tier memory conclusion is inferred.

**Phase 6 adds deterministic schedule feasibility and local-search checks, not a benchmark study.** Thirteen scheduler cases check reservations, sequential ships, repositioning, hard constraints, truncated alternatives and an order-repair counterexample. The built-in CLI fixture assigns one mission in both baseline and improved schedules. No general schedule-quality, runtime, scaling or event-repair gain is claimed; see `phase-6-mission-scheduling.md`.

**Phase 7 adds small exact subset-oracle and greedy comparison checks, not a benchmark study.** Ninety seeded facility subsets verify the discretized 0/1 DP benefit; one fixed instance gives DP benefit 6 and greedy benefit 5. The built-in farm fixture ties at 31.8 points. No runtime, scaling or civilization-wide construction-quality gain is inferred; modeling weights, quantization and state limits are documented in `phase-7-infrastructure-optimization.md`.

**Phase 8 adds deterministic event/lifecycle checks and a runnable end-to-end fixture, not a benchmark study.** Tests cover event tie ordering, route and ship incidents, mission generation and completion/failure, cargo conservation, reserved storage, resource flow, population/colony changes, scoring normalization and snapshot isolation. The sample CLI handles one route event and one delivery. It does not measure runtime improvement, survival improvement or scalability; see `phase-8-event-simulation.md` for the observed correctness results and modeling limits.

**Phase 9 adds deterministic dependency-closure, repair, reservation validation and fallback tests, plus a three-way fixed-fixture comparison.** The fixture preserves one independent assignment while repairing the route-dependent assignment; blind greedy, full improved scheduling and PULSE have equal assigned utility. CLI wall time and thread-allocated bytes are single-run diagnostics, not a benchmark. No general quality/runtime/memory win is inferred. See `phase-9-pulse.md` for test counts and limitations.

**Phase 10 route experiments were run across all four assignment tiers** using seed 42, 2 warmups and 7 sequential repetitions on the generated forward-DAG workload. Dijkstra/A* costs agreed at every tier. A* examined fewer nodes/edges in this workload, but a 100-location equal-bound worst case had equal search counts and higher A* time/allocation. A small-tier scheduler comparison (1 warmup, 7 runs, four relocation attempts) and a repeated two-mission PULSE comparison (2 warmups, 7 runs) record both quality and resource trade-offs. `phase-10-evaluation.md` records exact data, environment and limits. The generator measures graph routing through 100,000 locations/1,000,000 routes; it does not establish extreme-tier schedule or simulation performance.

**Phase 10 reproducibility limits:** runtime/allocation metrics are observed on one arm64 macOS machine and one seed. Process peak working set was unavailable through the platform API/sandbox; managed allocation is not peak memory. Existing Phase 3 pruning and Phase 4 early-warning observations are cross-referenced, not repeated at larger tiers. The JSON interface currently accepts graph/resource/ship/mission snapshots for route queries, not the complete event/infrastructure competition protocol.
