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
- Interpretation of risk vs reliability and assumed dependency/independence of route failures.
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
