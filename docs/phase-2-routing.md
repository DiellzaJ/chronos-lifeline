# Phase 2 — single-objective shortest-path baseline

## Scope and contract

`DijkstraRouter.FindShortestPath(graph, originId, destinationId, metric)` implements
the priority-queue Dijkstra baseline in `Chronos.Algorithms`. It searches the
available directed routes of a fixed graph revision. Both locations must exist,
including when origin equals destination. Negative IDs and invalid metric values
throw `ArgumentOutOfRangeException`; missing IDs throw `KeyNotFoundException`.
Null graphs are rejected. Searches do not modify the graph or retain cached state.

The selected weight is exactly one of:

| Metric | Edge weight | Total-cost unit |
|---|---|---|
| `Distance` (default) | `RouteMetrics.Distance` | abstract distance units |
| `TravelTime` | `RouteMetrics.TravelTimeHours` | simulation hours of nominal travel |
| `FuelConsumption` | `RouteMetrics.FuelConsumption` | fuel units |

For the chosen metric w, the objective is to minimize the additive weight
`C(P) = sum(w(e) for e in P)` over available directed paths from s to t. This is a
weighted single-objective graph problem. It does not mix dimensions or adopt a
multi-objective scoring formula. Domain constructors already guarantee finite,
nonnegative edge weights, including zero. Wormholes are ordinary edges for this
baseline; there is no geometric heuristic.

A reachable result contains cost, ordered location IDs, ordered route IDs,
selected metric, endpoints, graph revision and statistics. Parallel routes remain
distinguishable by edge ID. An unreachable result has `TotalCost = null`, empty
paths and `IsReachable = false`. Origin equals destination returns cost zero,
one location and no routes. Paths are exposed through read-only collections.

There are **no ship, inventory, cargo, fuel-budget, capacity, deadline, reliability
or risk feasibility checks** in this baseline. Availability is the only edge
filter. A zero-capacity or zero-reliability route can therefore be a structural
shortest path; the result is not a mission assignment. Phase 3 introduces the
constrained routing layer. A*, Pareto search, forecasting, scheduling, simulation
and PULSE are not implemented in Phase 2.

## Data structures and algorithm

Labels are stored in a dictionary keyed by stable location IDs, allocated only
for discovered locations. Each label holds cost and its predecessor route ID.
There are no arrays sized by the maximum ID and no full graph copy.

The .NET priority queue stores location IDs with `(cost, locationId)` priorities.
The algorithm implements its own relaxation and reconstruction logic; the queue
is a standard collection, not an external shortest-path implementation. A strict
improvement inserts a new queue entry. Older entries remain until dequeued and
are skipped if their cost differs from the current label. This lazy decrease-key
strategy is simple but may keep O(E) queue entries in a multigraph.

```text
validate request; remember graph revision
label[s] = (0, no predecessor)
enqueue s with priority (0, s)
while queue is nonempty:
    extract minimum (cost, vertex ID)
    if cost differs from current label: count stale entry; continue
    count settled node
    if vertex is t: reconstruct predecessor route IDs; return found
    for each outgoing route:
        count examined edge
        if unavailable: continue
        count relaxation attempt
        candidate = label[vertex].cost + selected edge weight
        if candidate is not finite: throw OverflowException
        if destination has no label or candidate is strictly smaller:
            replace its label and predecessor
            enqueue (candidate, destination ID); count improvement
return unreachable
```

Queue ties use the smaller location ID first; equal-cost proposals do not replace
an existing predecessor. Outgoing routes retain insertion order. Identical inputs
and insertion order therefore produce the same path and search counters. This
does not guarantee the lexicographically smallest path or fewest hops among ties.
Elapsed time is intentionally nondeterministic.

Reconstruction follows predecessor edge IDs backwards, looks up their origins,
then reverses the collected edge/location sequences. It is iterative, so long
paths do not consume recursion stack. The graph must remain unchanged throughout
the call; concurrent access is unsupported by `GalaxyGraph`. Returned results are
historical answers for `GraphRevision`, not automatically maintained plans. Later
graph edits require a new search; localized invalidation is a future phase.

## Correctness argument and numeric limits

Initially the source label represents its empty path. Each successful relaxation
extends an already represented path using an available directed edge, so every
finite label has a corresponding path. Labels are upper bounds on the true
shortest costs under exact nonnegative arithmetic.

Consider an extracted non-stale vertex u. If a cheaper path existed, take its
first unsettled vertex x. Its settled predecessor would already have relaxed the
edge to x; since all remaining edge weights are nonnegative, x would have a label
no larger than that cheaper path's cost. It would have been extracted before u,
a contradiction. Thus a non-stale extraction finalizes the minimum cost. A
settled vertex never improves again, so an additional settled set is unnecessary.
Strict improvements also prevent zero-cost cycles from creating predecessor
cycles. Each new predecessor comes from an earlier settled vertex.

The destination can be returned when extracted with its current label, not when
first discovered. If the queue empties, no available path can reach an unlabeled
destination; every available extension from a reachable settled vertex has been
examined. Predecessor reconstruction consequently returns an available path with
the reported minimum additive cost under these assumptions.

Actual arithmetic uses finite IEEE `double` values, left-to-right path sums and
strict comparisons, with no epsilon that would silently ignore improvements.
Nonnegative addition is monotone, but rounding can merge mathematically distinct
costs. No exact-real-number precision guarantee is claimed. If **any evaluated
candidate sum** overflows, the search throws `OverflowException`; it does not
misreport infinity as unreachability. This conservative fail-fast rule can reject
a query even if another finite solution exists. It does not validate unvisited
edges or branches after early exit. Use reasonable domain scales; arbitrary
precision and overflow-path classification are outside Phase 2.

## Complexity

Let V and E be total graph locations/routes and L the returned number of routes
(L <= V-1 unless s=t, where L=0). Each non-stale vertex is settled at most once;
each outgoing edge of a settled vertex is examined once. There are at most E
strict improvements and E+1 queue insertions/removals. A queue operation costs
O(log(E+1)), giving expected-hashing worst-search time **O(V + E log(E+1))** and
auxiliary space **O(V + E)**. Reconstruction adds expected O(L) time and O(L)
result space. The query only allocates for discovered nodes and queued entries.

The heap bound is log E, not automatically log V: the graph permits arbitrarily
many parallel edges and the lazy queue has no one-entry-per-vertex guarantee.
For simple graphs the familiar O((V+E) log V) bound follows. Early exit often
visits only part of a graph, but no empirical speedup is claimed.

The best case s=t is expected O(1) time and auxiliary/result space after validation.
An isolated source with a different destination is also expected O(1). There is
no graph-input distribution defining a meaningful average-case search bound;
"expected" above refers to hash-table behavior, not typical galaxy structure.
With pathological dictionary collisions, a conservative absolute upper bound is
O((V+E)^2 + E log(E+1)) time, because vertex/label/route dictionary operations can
be linear in their sizes. Space remains O(V+E).

## Counters and runtime

| Statistic | Definition |
|---|---|
| `NodesSettled` | Non-stale removals, including the destination when reached |
| `EdgesExamined` | All outgoing entries inspected, including unavailable ones |
| `RelaxationAttempts` | Available outgoing edges whose candidate sum is evaluated |
| `SuccessfulRelaxations` | Strict improvements, including first discoveries |
| `StaleQueueEntries` | Old-cost entries actually dequeued and discarded |
| `Elapsed` | Monotonic stopwatch duration after request validation through path reconstruction |

The destination's outgoing edges are not examined on early exit. Stale entries
still queued at that point are not counted. The runtime is wall-clock diagnostic
telemetry, separate from simulation hours. Single CLI samples include JIT/runtime
noise; they are not warmed, repeated benchmark evidence or algorithm comparisons.
Full performance experiments remain governed by `evaluation-plan.md` in Phase 10.

## Tests and CLI

Hand-calculated cases cover all metrics, first-discovery versus final distance,
direction, unavailability, unreachable targets, origin equals destination,
zero-weight self-loops/cycles, parallel edges, sparse/maximal IDs, tie handling,
stale labels, early exit, route edits, invalid requests and overflow. A separate
Bellman–Ford test oracle uses a flat edge list, dense local indices and no priority
queue. It compares all pairs under all three metrics on 36 tiny directed
multigraphs, using seeds **104729, 1729 and 42**. Generated weights are exact binary
quarters, allowing exact cost comparisons. Reconstruction checks verify edge
continuity, availability, no repeated vertex and summed cost. The oracle is
test-only; it is not a second production algorithm or a benchmark.

The example summary command from Phase 1 remains available. New queries use the
same built-in fixture:

```sh
dotnet build --disable-build-servers
dotnet test --disable-build-servers
dotnet run --no-build --project src/Chronos.Cli -- route 10 20 distance
dotnet run --no-build --project src/Chronos.Cli -- route 10 20 time
dotnet run --no-build --project src/Chronos.Cli -- route 10 20 fuel
dotnet run --no-build --project src/Chronos.Cli -- route 10 99 distance
```

The available direct route 100 from Helios (10) to Dawn (20) costs 15 distance
units, 10 hours or 25 fuel units, respectively. The cheaper connection through
Relay cannot reach Dawn while route 103 is unavailable. Farhaven (99) is
disconnected. CLI exit codes: 0 found/summary, 1 invalid input/unknown location,
2 unreachable, 3 accumulated-cost overflow. Metric names are `distance`, `time`
and `fuel`; IDs are nonnegative invariant decimal integers. Costs and elapsed
milliseconds are printed using invariant culture.

## Observed completion checks

Environment: .NET SDK **10.0.401**, macOS ARM64. Commands run from repository root:

| Command/check | Observed result |
|---|---|
| `dotnet build --disable-build-servers` | Passed, 0 warnings and 0 errors |
| `dotnet test --disable-build-servers` | Passed, 85 total, 0 failures, 0 skipped |
| `dotnet test --disable-build-servers --filter FullyQualifiedName~Dijkstra` | Passed, 18 routing cases |
| `dotnet run --no-build --project src/Chronos.Cli -- route 10 20 distance` | Exit 0, cost 15, route 100, locations 10 -> 20 |
| CLI smoke checks against the built DLL | Passed summary/default, all metrics, repeatability, blocked/disconnected destinations, self-route, invalid/unknown IDs and commands |

The displayed distance-query sample settled 3 nodes, examined 3 edges, attempted
2 relaxations, made 2 improvements, and dequeued no stale entries. Its recorded
search duration was **2.163 ms**, a single un-warmed diagnostic observation,
not a benchmark estimate. No timing comparison or scalability conclusion follows.

The initial sandboxed test attempt failed with MSBuild named-pipe socket permission
errors. Build/test verification then succeeded with approved sandbox escalation;
the failed attempt is not counted as a passing run. All Phase 1 tests remain green.
At Phase 2 completion, Phase 3 was not implemented or authorized. The subsequent
explicit request authorized it; its implementation and validation are documented
separately in `phase-3-constrained-routing.md`.
