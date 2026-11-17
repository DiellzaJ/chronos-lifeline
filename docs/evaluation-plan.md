# Evaluation plan (to be executed, not fabricated)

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
