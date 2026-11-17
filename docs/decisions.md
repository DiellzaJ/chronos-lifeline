# Design decisions and open questions

## Adopted decisions (initial)

- Primary language/runtime: **C# / .NET 10 (LTS)**.
- Algorithm-first **console application**, no frontend, database or web API unless later justified.
- Directed weighted dynamic graph; stable numeric node and edge identifiers; adjacency-list design; a missing reverse edge means no reverse route.
- Internal time unit: **simulation hours**, never wall-clock time; workloads and time limits are measured separately.
- Route reliability and failure probability are related but must be validated for consistency; risk is a separate modeling signal. Do not add incompatible quantities without normalization.
- Distances, travel times and fuel consumption are nonnegative; probabilities in [0, 1]. Route availability is explicit.
- Resource flows cannot silently create stock or ignore ship/route transport capacity; if resource allocation relaxes scheduling constraints, the scheduler must reconcile and document any changes.
- PULSE is the proposed novel *combination and decision policy*, not a claim of invention of standard shortest-path, flow or dynamic programming algorithms.
- All heuristic/approximation decisions will include a baseline, assumptions and failure modes.

## To define before using in scoring/optimization

- Detailed scoring function, normalization, priority vs hard survival rules, and weighting rationale.
- Mission arrival/failure transitions and partial completion (latest-arrival deadline adopted below).
- Aggregate congestion and reservation semantics (per-traversal route capacity adopted below).
- Refueling rules, when refueling is permitted, and how operating costs are charged.
- Inventory reservation and in-flight cargo accounting (resource units and dedicated storage adopted below).
- Correlated hazards and extensions to the independent-traversal reliability model adopted in Phase 3.
- Assumed uncertainty distributions for delays and event generation (not specified by assignment).
- Time budget and memory limit used in evaluation when professor's actual limits are unknown.

Document assumptions rather than pretending the assignment supplied them. Prefer minimal, deterministic conventions and make assumptions configurable if practical.

## Phase 1 — foundation conventions

- IDs are nonnegative `int` values, unique within an entity category. Zero and sparse IDs are valid; arrays are never sized by the largest ID. Graph route endpoints must already exist. Model constructors validate local values; cross-entity references outside graph edges will be validated by later scenario loading/planning.
- `Location` represents a planet, colony or station using a validated kind discriminator and common attributes, without an inheritance hierarchy. Coordinates are finite 3D values in abstract distance units and may be negative. They do not assert an admissible routing heuristic.
- Time values are absolute simulation hours from zero unless named as durations; rates are resource units/hour. Resources use abstract divisible units; one unit occupies one cargo unit. Storage is dedicated per resource, not a shared pool. Missing resource entries mean unmodeled resources, not infinite supply. Unavailable inventories retain their data; later planning must honor availability.
- All floating-point inputs must be finite. Quantities/costs are nonnegative, speed and mission cargo are positive, population is a nonnegative `long`, and discrete levels/priorities are nonnegative integers. Zero-capacity ships/routes and zero-duration routes are valid data, not promises of feasibility. Hard capacity comparisons use exact `<=` with no implicit tolerance.
- Spacecraft speed is in distance units/hour, operating cost in abstract credits/hour, and infrastructure cost in credits. Route travel time is a supplied nominal duration. How ship speed modifies route time, particularly through wormholes, remains a Phase 3 decision.
- Mission deadlines are latest-arrival timestamps; higher priority means more urgent. Same-origin/destination cargo missions are permitted as data. Constructors do not certify reachability, fuel sufficiency, schedule feasibility or legal lifecycle transitions.
- Route capacity means cargo units per traversal. Aggregate congestion/reservation rules remain for Phase 6. Reliability is stored once; failure probability is derived as `1 - reliability`. Risk is a separate score in [0,1]. No path independence assumption or combined risk formula is adopted yet.
- Models are immutable snapshots with defensive copies of collections. Infrastructure effects are signed changes in production rates (including energy), population and technology, applied only in a later phase after construction delay. Negative effects are valid option data; future application must preserve nonnegative resulting state and budget limits.
- Typed event payloads describe replacement route metrics/inventory/population, ship incidents, discovered colonies and newly generated missions. Severity is a separate normalized [0,1] descriptor, not an automatically applied multiplier. Events are data only in Phase 1; no event queue or simulator exists.
- Graph edits replace immutable route snapshots while preserving route ID, endpoints and wormhole identity. Adjacency stores IDs and resolves current snapshots. Retained old snapshots remain old; callers must re-read after a revision change. Every successful mutation advances `Revision`, including a redundant availability update; rejected mutations leave it unchanged. This is a coarse stale-data signal, not Phase 9 dependency invalidation.
- The graph permits directed parallel routes, self-loops and disconnected vertices. Disable instead of deleting routes; no ID reuse/removal API exists. Updates and iteration are single-threaded; callers must not mutate during iteration. Unavailable routes remain in adjacency for inspection and future re-enabling.
- The example is hard-coded and reproducible, with no random generator or seed required. Scale targets remain unmeasured; Phase 1 makes no benchmark or extreme-tier claim.

## Phase 2 — single-objective routing baseline

- The user explicitly authorized Phase 2 after reviewing Phase 1. The original master prompt's Phase 1 stop applies to its initial request; no phase beyond Phase 2 is authorized by the subsequent request.
- A query selects exactly one additive edge metric: distance (distance units), nominal travel time (hours), or fuel consumption (fuel units). This satisfies the weighted single-objective baseline without mixing incompatible units; combined scores and mission feasibility remain Phase 3 work.
- Available edges alone determine structural reachability. No ship is assigned and no capacity/fuel/deadline/reliability feasibility is claimed. Zero-capacity and zero-reliability edges remain valid baseline graph data. Missing endpoints are input errors; unreachable existing destinations are normal results.
- Use .NET's standard priority queue with lazy decrease-key entries, strict improvements, cost/location-ID priorities and first-discovery tie retention. This avoids a custom heap before profiling justifies one. For the directed multigraph the heap bound is O(E), so document O(V + E log(E+1)) time under expected hashing and O(V+E) auxiliary space rather than claiming an indexed-heap bound.
- Costs use finite `double` values and monotone nonnegative addition. No epsilon is used. Any evaluated non-finite accumulated cost throws `OverflowException`, even on a nonwinning branch; silently treating it as disconnected would conflate numeric range failure with graph structure. Exact-real arithmetic is not promised.
- Results contain immutable paths, metric, total cost (null if unreachable), graph revision and precisely defined counters plus monotonic stopwatch duration. Later mutations do not update old results; repeat queries read the current graph. There is no cache, concurrent mutation support, event handler or localized repair yet.
- Bellman–Ford is an independent test-only oracle over tiny fixed-seed inputs, not a new production module or future-phase implementation. Runtime telemetry is diagnostic, not a performance study or proof of scalability.

## Phase 3 — constrained alternatives and safe heuristic search

- The user explicitly authorized Phase 3 after Phase 2. No forecasting, allocation, scheduling, simulation or PULSE implementation is authorized by this request.
- `RouteObjective` uses nonnegative weights over distance/positive distance scale, actual hours/positive time scale, fuel/positive fuel scale and additive risk exposure/positive risk scale. At least one weight is positive. Edge scores are dimensionless and additive; hard constraints remain separate. CLI cargo/emergency weights are illustrative preferences, not calibrated global scoring or automatic scheduling policies.
- Route requests bind one ship already at the mission origin to one pending/assigned mission and an explicit departure time. Entire cargo must fit the ship and every route; the ship must have capabilities and be available. Cumulative fuel cannot exceed current fuel, arrival cannot exceed deadline, routes must be available, and modeled success must meet the requested minimum. No refuelling or split cargo is modeled. Inventory/storage and aggregate capacity reservations remain allocation/scheduling responsibilities.
- Normal-route hours are `max(nominal hours, distance / ship speed)`; wormhole hours use nominal time. Fuel is fixed per traversal, independent of speed/cargo. This resolves the Phase 1 open speed convention without changing the Phase 2 nominal-time baseline.
- Modeled success is ship reliability once times independent per-traversal route reliabilities. Zero-reliability ships/routes are excluded. Products can underflow to zero; positive minima then conservatively reject them. Risk exposure is a separate sum, not failure probability. Correlation and travel-time uncertainty distributions remain unmodeled.
- Keep Pareto labels over distance, actual time, fuel, exposure, reliability and accumulated score. Compare score as well to respect floating-point distinctions. Duplicate vectors are collapsed; no lexicographic or distinct-path k-shortest guarantee is claimed. Caps drop the largest score with deterministic ties; they can lose the only feasible prefix and have no approximation ratio.
- Defaults: 16 active labels/vertex, 100,000 generated labels, 50,000 active pops, 8 output routes. Report vertex, generation, expansion and output truncation. Empty capped results are inconclusive; they do not prove infeasibility. Predecessor references may retain inactive ancestors; total generation is bounded separately from active labels. Pruning-off zero-cost cycles rely on finite global budgets for termination.
- A* validates query-specific Euclidean consistency against every available edge before enabling it. Available wormholes, inconsistent geometry or non-finite bounds force zero; time/fuel-only queries have no assumed geometric bound. Full validation adds O(V+E) expected preprocessing, counted in timings. The constrained search uses A* ordering but continues to collect alternatives; scalar A* stops at the settled destination.
- `double` checks are strict; no epsilon weakens capacities/deadlines. Non-finite evaluated scores, totals or priorities fail explicitly. Graph mutation/concurrent access during queries is unsupported; fresh searches read current revisions and old results remain snapshots.
- Focused comparisons use 2 warmups, 7 measurements, median/range time, calling-thread allocated bytes and label/queue peaks. Allocated bytes are not peak resident memory. Results and limitations are in `phase-3-constrained-routing.md`; extreme-scale tests and peak resident-memory experiments remain Phase 10 work.

## Phase 4 — constant-rate shortage forecasts and early alerts

- The user explicitly authorized Phase 4. Forecasting is pure and stateless over one current inventory snapshot; it creates no missions, reservations, allocations, event queue or deliveries. No phase beyond Phase 4 is authorized by this request.
- Use continuous simultaneous production/consumption at constant hourly rates until a refreshed snapshot. Clamp projected usable stock to dedicated storage; separately report cumulative net unmet demand below zero and excess/waste above capacity. Zero stock with production >= consumption is not an immediate deficit under this model. Missing resource entries remain unmodeled.
- An unavailable inventory contributes zero usable stock/production while demand continues for the forecast window. Physical source stock is preserved, and an availability alert is separate from a current-deficit alert. Future restoration requires an available snapshot, not an invented restoration time.
- Safety stock is an explicit resource-unit target that must fit storage. Horizon, supplied delivery lead time and additive delay buffer are hours. Falling-stock zero/safety boundaries are solved analytically; latest dispatch subtracts lead/buffer. Signed overdue dispatch estimates are allowed as advisory outputs, while actual domain event/schedule inputs remain nonnegative.
- Use inclusive warning/deadline comparisons, with no epsilon. A stockout boundary can be within the horizon while cumulative unmet units are still zero exactly at that boundary. Already-below-safety snapshots get a deadline of now, including when recovering; alerts do not by themselves prove a delivery is required or feasible.
- Optional production loss fraction [0,1] and consumption increase fraction >=0 define deterministic stress rates. They are not probabilities or confidence bounds. No distribution, planned receipt or route/ship decision is inferred.
- `WithProduction` and opt-in `ForPopulation` return immutable resource snapshots with unchanged stock/capacity/availability/importance. Population-linked consumption is proportional to the supplied reference population; a zero reference cannot infer a positive population's rate. No location/graph/event state is applied or mutated. Callers must use explicit rates when demand is not population-linked.
- All numeric inputs are finite; evaluated arithmetic overflow fails explicitly, including far-future runway or raw pre-clamp balances. Nullable times mean no predicted boundary under the assumed rates, not numeric range failure. Relative slack is computed before converting to absolute time.
- The no-forecast baseline observes only an immediate nominal deficit. The deterministic Silent Famine comparison uses identical zero-margin rates: predictive warning at hour 0, dispatch due 5, depletion/reactive detection 15. This establishes early-warning behavior only; no delivery or survival improvement is claimed. Correctness is also checked against 300 seeded hourly-accounting cases.
