# Phase 3 — constrained and multi-objective routing

## Scope and interfaces

`ConstrainedRouter.FindRoutes(graph, request, objective, options)` returns bounded
Pareto route alternatives for one ship and one mission. `AStarRouter` also supplies
a single-objective counterpart to Phase 2's unchanged Dijkstra algorithm. Both
search the current graph without mutating it or caching prior decisions. The
graph must remain unchanged throughout a query; results carry its revision.

Phase 3 includes routing feasibility and normalized scoring, not inventory
allocation, fleet scheduling, reservations, refuelling, forecasting, event
processing, infrastructure optimization or PULSE. The assignment's remaining
constraints still require their planned later components. No mission is executed
or assigned by these APIs.

## Explicit model and hard constraints

A `ConstrainedRouteRequest` contains immutable ship/mission snapshots, a departure
timestamp in simulation hours, and a minimum modeled success probability in [0,1].
All referenced locations must exist. Invalid/null inputs throw; well-formed but
infeasible requests return an explanation without searching.

The routing model enforces:

- Ship location equals mission origin; repositioning is a scheduling concern.
- Mission state is pending or assigned; required capability bits are present.
- Entire cargo fits the ship and every traversed route. No partial/split cargo.
- Departure is no earlier than ship availability and no later than the deadline.
- All traversed routes are available and have positive reliability.
- Cumulative fuel is at most current ship fuel; there is no refuelling.
- Arrival, including departure time, is no later than the mission deadline.
- Modeled success probability is at least the requested threshold; zero-reliability
  ships/routes are excluded even if the requested minimum is zero.

For a normal edge, duration is `max(nominal hours, distance / ship speed)`. This
treats supplied nominal time as a lower transit/handling limit and prevents a slow
ship from exceeding its speed. Wormholes use supplied nominal hours because normal
distance/speed travel is not assumed inside a wormhole. Fuel remains the supplied
fixed per-traversal consumption, independent of cargo/speed. These are adopted
conventions, not claims that the professor specified a physical flight model.

Capacity remains per traversal, as adopted in Phase 1. Congestion, concurrent
reservations, stock availability at departure and destination storage are not
represented by a routing query; allocation/scheduling must check them later.
"Feasible" in this API means feasible under the routing model above.

Reliability is `ship reliability * product(edge reliability)` with one ship factor
per mission and independent success on each traversal. Correlated hazards would
invalidate this probability model. Risk is a separate additive **exposure score**,
`sum(edge risk)`; it can exceed one and is not a failure probability. Products can
underflow to zero on very long low-reliability routes; positive reliability minima
then conservatively reject them. There is no epsilon relaxing a hard constraint.

## Dimensionless objective and mission sensitivity

Each edge contributes

`wD * distance / sD + wT * actualHours / sT + wF * fuel / sF + wR * risk / sR`.

`RouteObjective` requires finite nonnegative weights, at least one positive weight,
and finite positive scales. Scales are distance units, hours, fuel units and risk
exposure respectively. Thus terms and total score are dimensionless. Total score
is accumulated edge by edge. Smaller is preferred; hard feasibility is never a
penalty that a favorable score can override. Reliability is a separate constraint
and Pareto dimension, not silently conflated with risk.

Callers supply mission-appropriate weights. `route-options` demonstrates two
illustrative profiles on a fixed fixture, with `(sD,sT,sF,sR) = (4,4,10,1)`:

| Profile | Distance weight | Time | Fuel | Risk |
|---|---:|---:|---:|---:|
| Cargo | 0.20 | 0.10 | 0.60 | 0.10 |
| Emergency | 0.05 | 0.70 | 0.05 | 0.20 |

These example preferences are not calibrated survival weights or an automatic
mission-priority policy. Cargo ranks the fuel-saving path first; emergency ranks
the direct fast path first. Global scoring and regret policies remain later work.

## Pareto labels, pruning and bounds

Each label records a location ID, totals (distance, hours, fuel, risk, reliability,
score), predecessor label and predecessor route ID. A single cheapest label per
location is insufficient: it may consume fuel needed for the final edge.

At the same vertex A weakly dominates B when A has no greater distance, time,
fuel, risk or score and no lower reliability. Equality collapses duplicate vectors.
Score is also compared to preserve numeric distinctions introduced by rounding.
An untruncated frontier contains representatives of distinct nondominated vectors,
not every equal-vector path or the k shortest paths.

```text
validate request; build safe heuristic or choose zero
insert source label with zero costs and ship reliability
while the priority queue has an active label:
    stop with an explicit flag if the expansion budget is exceeded
    pop smallest (score + h, score, vertex ID, creation ID)
    ignore inactive labels; count active pops
    if at destination: do not expand outgoing edges; continue
    for each outgoing route:
        reject availability/capacity/zero-reliability violations
        extend all totals; reject fuel/deadline/reliability violations
        if enabled, reject a label dominated by an existing label
        stop with an explicit flag if the generation budget is exceeded
        create label; deactivate and remove labels it dominates
        if vertex cap is full: drop largest score, breaking ties by creation ID
        enqueue retained label
filter destination labels for dominance; sort by score/creation ID
reconstruct at most MaxRoutes alternatives; report all limits
```

The worst-score cap retains an existing label on an equal-score tie. Search does
not stop at its first destination: later labels may supply different tradeoffs.
Predecessor references are immutable; deactivating a dominated/capped ancestor
does not invalidate an already constructed descendant's path. Inactive queue
entries are skipped. No route/ship state is changed.

Default limits are **16 active labels/vertex**, **100,000 generated labels**,
**50,000 active pops**, and **8 returned routes**. Generated labels include the seed
and newly allocated labels later discarded by the vertex cap. Any vertex-cap drop
marks truncation. Generation/expansion flags are set when further work would exceed
the limit. Output truncation is separate. Counters include examined edges, failed
feasibility extensions, dominance discards/removals, cap drops, stale queue pops,
peak queue entries, peak active labels and heuristic checks. Elapsed time includes
heuristic construction, search, frontier filtering and reconstruction.

Results distinguish:

| Conclusion | Meaning |
|---|---|
| Feasible | At least one returned route satisfies the modeled hard constraints |
| Infeasible | Request checks or an untruncated search establish no modeled route |
| Inconclusive | No route found, but a search limit may have hidden one |

`ParetoFrontComplete` is true only if neither search nor output was truncated.
Finite caps give **no approximation ratio or completeness guarantee** when hit.
On the bridge fixture, distance-1/fuel-8 and distance-2/fuel-1 prefixes reach the
same node; a fuel-3 final edge needs the second prefix with a fuel budget of 10.
A one-label cap retains the first, discards the only feasible prefix, and must
report inconclusive. With a direct alternative it instead returns a feasible
distance-4 route while losing the distance-3 optimum. Both failures are tested.

Labels describe walks. Nonnegative extensions make cycles unhelpful: without cap
losses, an ancestor or its dominating replacement rejects cyclic continuations.
With pruning disabled, zero-cost cycles can keep producing duplicate walks;
finite global budgets still terminate and report incompleteness. Under bounded
or unpruned operation, routes are not promised to be simple or globally Pareto
optimal. Final filtering only certifies nondominance among retained goal labels.

## Correctness and A* safety

Every generated label is an actual predecessor-linked available walk. Induction
over extensions establishes its totals and all hard prefix constraints. Fuel and
time never decrease and reliability never increases, so rejecting a violating
prefix cannot hide a feasible extension under this model. A dominating prefix
can follow the same suffix with no worse nonnegative costs/resources and at least
as much reliability. Thus dominance preserves representative feasible frontier
vectors absent cap losses. Destination labels are valid even if a budget stops
before their queue entries are popped. Caps discard search information, but never
relax a feasibility check. Oracle tests exercise these claims on tractable inputs.

For geometric A*, candidate `h(v)` is the distance coefficient times Euclidean
distance to the target. **Coordinates are not assumed to be valid route bounds.**
Every query validates `h(target)=0`, finite nonnegative values, and consistency
`h(u) <= edgeScore(u,v) + h(v)` on every available edge. Available wormholes force
zero; inconsistent or non-finite geometry also forces zero. No distance weight or
disabled A* chooses zero without assuming a time/fuel geometric bound. Unavailable
wormholes do not force fallback. Results expose the chosen mode and check counts.

Consistency telescopes to a lower bound for every available suffix in exact
arithmetic. The usual A* invariant therefore justifies stopping the scalar
`AStarRouter` when the destination is popped. Zero fallback gives the corresponding
uniform-cost search. The multi-label search uses the same safe priority ordering
but keeps searching for tradeoffs; it does not promise fewer expansions for an
entire frontier. Both scalar algorithms agree with the prior Bellman–Ford oracle;
additional nonzero-heuristic grid cases agree with Dijkstra.

All arithmetic uses `double`; roundoff can merge real-valued distinctions. Evaluated
non-finite costs, accumulated totals, arrival times or priorities throw rather than
masquerading as infeasibility. Unsafe heuristic arithmetic falls back to zero.
These are numerical-model guarantees, not exact-real arithmetic or a model of
correlated uncertainty. Results must be reconsidered after graph revision changes;
there is no dependency-aware repair in this phase.

## Complexity and storage

Let V/E be graph sizes, K the per-vertex label cap, G the actual generated labels
(bounded by M=`MaxGeneratedLabels`), B the actual examined outgoing entries,
P the returned routes and L the longest reconstructed predecessor chain (L<=G).

Heuristic construction/validation costs O(V+E) expected time and O(V) space when
attempted. Scalar A* then has the same expected-hashing worst-search heap bound as
lazy Dijkstra: **O(V + E log(E+1)) time, O(V+E) space**, including preprocessing.
Its best case still pays preprocessing O(V+E) when enabled/validated; a zero bound
selected without a scan avoids this. Fewer settled nodes alone does not establish
lower runtime. Path copying adds O(L) expected time/result space.

For constrained search, each extension scans up to K labels; cap selection/removal
is O(K), with constant-time swap removal for dominated entries. Queue operations
cost O(log(G+1)). Final frontier filtering is O(K^2), reconstruction O(P*L).
Total expected-hashing time is **O(V+E + B*K + G log(G+1) + K^2 + P*L)** when
geometric validation is attempted; the V/E scan is omitted in zero-disabled mode.
B is bounded by active-pop limit times maximum out-degree, not by E alone: many
labels can revisit a vertex's adjacency. Budgets bound operations and storage,
not elapsed milliseconds, and do not cap heuristic preprocessing or a single
large adjacency scan. There is no distribution-based average-case claim.

Workspace is **O(V+G)** including heuristic values, active buckets, stale queue
entries and predecessor objects; returned copied paths add O(P*L). Peak active
labels exclude inactive ancestors still referenced by descendants; active-label
counts alone are not a retained-memory measurement. Global generation limits
bound those allocations. Pathological hash collisions can add linear factors in
V/E/G to lookup costs; expected hashing is an explicit cost-model assumption.

Without caps, the nondominated frontier can be exponential (binary route choices
trade fuel against distance). No polynomial exact resource-constrained routing or
general optimality claim is made for capped search.

## Verification and focused measurements

Final checks: `dotnet build -c Release --disable-build-servers` passed with **0
warnings/errors**; `dotnet test -c Release --disable-build-servers` passed **116
tests**, **0 failed/skipped**, including all 85 prior cases. New tests cover hard
boundaries, independent probabilities, speed/wormholes, multiple tradeoffs,
request validation, budgets, lost feasible routes, duplicate cycles and snapshots.
An exhaustive test oracle enumerates paths on **24 tiny DAG multigraphs**, seeds
**104729, 1729, 42**, with pruning/A* on and off. It compares every frontier vector
and independently checks reconstructed path totals. Three further seeded geometric
graphs exercise 432 all-pairs A* comparisons with a nonzero heuristic. Tests are
correctness checks, separate from the observations below.

Reproduce the focused comparison:

```sh
dotnet run -c Release --no-build --project src/Chronos.Cli -- routing-compare
```

Observed on **2026-11-17**: SDK **10.0.401**, runtime **.NET 10.0.12**, macOS
**26.6.2**, **ARM64**, **10 logical processors**. CPU model was unavailable through
the sandbox. Hard-coded fixtures need no seed. Each query uses **2 warmups and 7
measured repetitions**, sequentially, with default runtime settings and no forced
GC. Timers include complete API calls, including heuristic preprocessing. Allocation
uses calling-thread managed allocated-byte deltas. **Peak resident memory is not
measured**; structural peaks supplement allocation counts. Tiny timings and their
ranges are noisy; no statistical significance or general scalability is inferred.

Geometry fixture, V=3/E=2, both algorithms return distance cost 10:

| Method | Settled | Examined | Heuristic V/E checks | Median allocated bytes | Median ms [min,max] |
|---|---:|---:|---:|---:|---|
| Dijkstra | 3 | 2 | 0/0 | 896 | 0.001200 [0.001200,0.001600] |
| A* | 2 | 2 | 3/2 | 1504 | 0.002300 [0.002100,0.002900] |

A* settles fewer nodes here but allocates more and takes more total time. Its
validation cost matters; this fixture does not demonstrate an overall speed win.

Fuel-tradeoff fixture, V=3/E=12, current fuel=10, cargo=5, deadline=100,
minimum reliability=0.8, distance-only objective. The Phase 2 route costs 2 but
uses **11 fuel**, so its lower cost is **not a feasible quality improvement**.
Pruning comparisons disable A* to isolate dominance. Full/pruning-off use K=64;
the capped case uses K=1; remaining budgets use defaults.

| Method | Best score | Choices | Frontier complete | Generated/expanded | Peak active/queue | Median allocated bytes | Median ms [min,max] |
|---|---:|---:|---|---|---|---:|---|
| Phase 2 Dijkstra (fuel-infeasible) | 2 | 1 | n/a | n/a / 3 settled | n/a | 896 | 0.002600 [0.002400,0.003100] |
| Pareto, pruning on | 3 | 2 | yes | 5/5 | 5/3 | 3856 | 0.005100 [0.004700,0.007200] |
| Pareto, pruning off | 3 | 2 | yes | 21/21 | 21/11 | 8224 | 0.016400 [0.015400,0.024100] |
| Pareto, K=1 | 4 | 1 | no | 12/3 | 3/2 | 3984 | 0.004800 [0.004400,0.009200] |

On this duplicate-edge fixture pruning retains the same two frontier vectors with
fewer generated labels/allocations. K=1 loses quality and completeness. Allocations
can exceed a larger-cap run because discarded labels are still allocated; a small
active cap is not by itself a total allocation bound. These observations do not
replace the increasing-size, adversarial and peak-memory evaluation in Phase 10.

Additional commands, all using built-in data:

```sh
dotnet run -c Release --no-build --project src/Chronos.Cli -- route-astar 10 20 distance
dotnet run -c Release --no-build --project src/Chronos.Cli -- route-options cargo
dotnet run -c Release --no-build --project src/Chronos.Cli -- route-options emergency
```

CLI smoke checks passed old commands, all A* metrics, wormhole fallback,
blocked/disconnected targets, invalid requests and both profile rankings. An early
CLI build found formatting errors; they were corrected before successful final
verification. Graph/algorithm code uses no new external dependencies. Phase 3 is
complete. At its completion Phase 4 was unimplemented and required a new explicit
request. The subsequent request authorized it; see `phase-4-shortage-forecasting.md`
for the separate implementation and validation.
