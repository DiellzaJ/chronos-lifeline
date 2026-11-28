# Phase 9 — PULSE localized repair

## Scope and interface

PULSE (Predictive Urgency and Localized Search Engine) repairs a previously feasible mission plan after a dynamic event. The caller supplies the **post-event** graph and current ship/mission snapshots; the event identifies which dependencies changed. PULSE does not apply events or mutate simulation state. The implementation lives in `Chronos.Pulse`, separate from the base routing and scheduling project.

## Regret proxy

For mission (m), PULSE computes `regret(m) = U(m) × urgency(m)`, where `U=(priority+1)×mission importance`. This puts the value in the scheduler's utility units. Urgency is a weighted sum, normalized to [0,1]:

| Component | Weight | Definition |
|---|---:|---|
| Deadline pressure | 0.25 | `clamp(1 - max(0, deadline-now)/24h, 0, 1)` |
| Stockout pressure | 0.30 | Forecast stockout pressure, adjusted by the prior assignment's delivery delay |
| Destination population | 0.15 | `log(1+population)/log(100001)` |
| Resource criticality | 0.10 | `importance/(1+importance)` |
| Strategic importance | 0.10 | `importance/(1+importance)` |
| Risk | 0.05 | Blend of route reliability loss and normalized risk exposure |
| Feasibility confidence | 0.05 | 1 for a complete route search; 0.5 when alternatives were truncated |

The forecast pressure uses a 24-hour window. These coefficients and the population reference are explicit policy choices, not learned values. Regret is a deterministic ranking proxy; it is not the exact counterfactual difference `J(plan delayed)-J(plan executed)` and gives no optimality or improvement guarantee. The existing scheduler's priority/deadline ordering breaks ties after regret ordering.

## Dependency closure and repair

`DecisionDependencyIndex` maps assignments to routes on both legs, ships, endpoint locations, and source/destination `(location, resource)` inventory reservations. Route, ship, resource and population events seed affected mission IDs. PULSE closes the set transitively across assignments sharing a ship timeline or inventory reservation. This is conservative with respect to Phase 6's modeled resource and sequential-ship conflicts.

Assignments outside the closure remain fixed, and their ships are excluded from the local scheduling problem. The affected missions are rescheduled with all other available ships using regret-ranked ordering. The merged result is checked against the current graph and snapshots: route direction/availability/capacity, ship capability/cargo/fuel/location/availability/deadline, source stock, destination storage, and sequential ship timelines. Existing in-transit deliveries reserve destination headroom through a private planning graph view; the supplied graph remains unchanged.

When active missions are new, previously unassigned, semantically changed, or absent from the prior plan, the dependency closure exceeds its configured budget, or merged-plan validation fails, PULSE runs the full improved scheduler. The fallback does not discard assignments to honor a local cap. An event that has no assignment dependency can retain the previous plan only after current-state validation succeeds.

Default PULSE limits are 64 affected missions and 256 dependency expansions. Route-label and local-search budgets come from the existing scheduling options. These limits bound the local-repair work; fallback work is bounded by the existing full scheduler's own configured budgets.

## Correctness argument and cost model

Dependency closure includes all prior assignments that can share a modeled ship sequence or a source/destination inventory reservation with a seeded assignment. Therefore, preserving assignments outside the closure preserves their prior modeled reservations, while local scheduling accounts for all affected assignments and available ships. The merge validator independently checks the hard constraints before returning a localized result. If those assumptions fail validation, the result is replaced by the full scheduler's plan. This argument covers the modeled Phase 6 constraints; it does not establish global schedule optimality.

Let `A` be prior assignments, `C` indexed dependency memberships, `a` affected assignments, `V/E` graph vertices/routes, and `M` active missions. Building reverse indexes is expected `O(A+C)` time and `O(A+C)` space using hash maps. Closure visits each assignment and each distinct dependency group at most once; stable ordering adds `O(a log a)` in the worst case. Regret ranking is `O(a log a)` including deterministic ordering, plus per-mission forecasting work. Local scheduling inherits Phase 6's bounded route-search and reconstruction costs, with input restricted to `a` missions and unblocked ships. Merged-plan validation is `O(a log a + C')` for sorted ship timelines and inventory reservation aggregation, where `C'` is the number of path references checked. A full fallback inherits the full scheduler cost over `M` missions. Space is `O(A+C+M+F)` for index, snapshots, assignments and local scheduler frontier `F`; cloning the graph for in-transit reservations adds `O(V+E)` space when needed. Hash operations are expected-time, not worst-case constant-time.

## Comparison and evidence

The `pulse-compare` CLI evaluates blind first-feasible scheduling, full improved scheduling, and PULSE against the same deterministic post-event fixture. It prints assigned utility/count/route score, localized/fallback diagnostics, elapsed wall time, and calling-thread managed allocated bytes. The fixture has two independent missions and a change to one mission's route. All methods have assigned utility 14, count 2 and route score 0.213; PULSE repairs one assignment and preserves the other. This fixture demonstrates the intended localized behavior, not a quality or speed advantage. The one-run bytes are not peak memory measurements.

The ten PULSE tests cover route-local repair, dependency closure over a shared ship, regret ordering, dependency and affected-set caps, global fallback for an unrepresented mission, in-transit storage reservation, stale-route revalidation, no-op validation, three-way comparison reporting, and invalid inputs. The full suite contains 220 tests; the exact final build and test results are recorded in the completion summary.

## Limitations

- PULSE is not wired into `SimulationEngine`; Phase 8 continues to use complete scheduler reruns. This phase exposes and compares the repair API on an already-applied event snapshot.
- New mission creation, and other unrepresented active-plan changes, force full replanning. A new colony alone has no prior assignment dependency.
- The urgency weights are hand-set and the regret score is only a proxy. The fixture does not show a general quality gain.
- The model assumes serialized graph access and caller-provided current snapshots. It does not reserve or execute returned assignments.
- No repeated timing study, large-tier experiment, or peak resident-memory measurement was performed. Those belong to Phase 10 evaluation.
