# Phase 1 — foundation and dynamic graph

## Scope and architecture

This phase supplies validated data and graph operations. No route search, forecast,
allocation, scheduling, infrastructure selection, event processing or PULSE algorithm
is implemented. The original assignment remains authoritative; its remaining
requirements are assigned to later phases in `phases.md`.

| Project | Responsibility and references |
|---|---|
| `Chronos.Core` | Domain models, graph and deterministic example; no project dependencies |
| `Chronos.Algorithms` | Empty future algorithm module; references Core |
| `Chronos.Pulse` | Empty future PULSE module; references Core and Algorithms |
| `Chronos.Cli` | Constructs and summarizes the example; references Core |
| `Chronos.Tests` | xUnit tests; references Core |

All projects target `net10.0`, with nullable references enabled. `global.json` selects
an installed stable .NET 10 SDK feature band at or above 10.0.100. Production code
has no third-party package dependencies. Tests use xUnit and the .NET test SDK.

## Domain model

`Location` uses a `LocationKind` discriminator for planets, colonies and stations.
It holds stable ID, name, finite 3D coordinates, population, technology, defense,
strategic importance and a dictionary of resource inventories. Each inventory
holds stock, dedicated storage capacity, production/consumption rates, importance
and availability. All seven assignment resource types are represented.

`Spacecraft` holds location, cargo/fuel capacities, current fuel, positive speed,
availability timestamp, reliability, operating cost and capability flags.
`Mission` holds endpoints, resource type/amount, deadline, priority, importance,
required capabilities and lifecycle state. These are data snapshots, not schedules.

`Route` holds ID, endpoints, wormhole identity and immutable `RouteMetrics`:
distance, nominal travel time, fuel, risk, capacity, reliability and availability.
Failure probability is derived from reliability to prevent inconsistent inputs.
`Infrastructure` describes construction cost/time and signed resource, population
and technology effects, plus strategic value. Energy impact is the energy entry
in its resource effects. No option is selected or constructed in Phase 1.

Typed `DynamicEvent` payloads cover route blocks/collapses/hazard edits/restoration,
ship destruction/failure, inventory changes (including production decrease, demand
increase and temporary unavailability), population changes, new colonies and new
missions (including emergency supply requests). Events are not applied yet.

Every public constructor rejects invalid local values: negative IDs/counts,
non-finite numbers, negative physical quantities, blank names, undefined enums,
unknown capability bits, probabilities outside [0,1], excess stock/fuel and null
required data. Zero-capacity and disconnected data are allowed. Collections are
copied into read-only wrappers; get-only properties prevent bypassing validation
through ordinary setters or record `with` expressions. Default coordinates are
the valid origin (0,0,0).

Time is in simulation hours; rates are units/hour, cargo and stock use abstract
divisible units, and money uses credits. Full conventions and unresolved modeling
choices are in `decisions.md`. Constructors do not establish plan feasibility;
cross-entity references outside graph edges, reservations, lifecycle transitions,
conservation and construction budgets require later scenario/planner validation.

## Graph representation and invariants

`GalaxyGraph` is a directed multigraph. Its vertex dictionary maps sparse integer
IDs to locations and outgoing lists of route IDs. Its route dictionary maps route
IDs to current immutable snapshots. Adjacency lists are allocated only when a
vertex first receives an outgoing edge. No matrix or maximum-ID-sized array is used.

The representation maintains these invariants:

1. Each location and route ID is unique within its category. Locations and routes
   may share the same numeric ID; they are different namespaces.
2. Both endpoints exist before an edge can be inserted.
3. Each route occurs exactly once in its origin's outgoing list. No reverse edge
   is synthesized. Parallel edges and self-loops have distinct route IDs.
4. Metric/availability edits preserve route ID, endpoints and wormhole identity.
5. Adjacency enumeration resolves the current route by ID, including unavailable
   routes. Future routing must explicitly filter availability.
6. Successful mutations increment `Revision`; normal validation failures leave
   counts, revision, identities and adjacency unchanged.

These follow by induction over operations: an empty graph satisfies them; adding
a unique vertex cannot change any edge; adding a unique edge first checks both
endpoints and then appends its ID only to the origin; replacing metrics modifies
only the route dictionary value under an existing key. Tests check these properties
against an independent flat edge list. As usual, recovery from allocation failure
or process termination is outside this in-memory API's guarantees.

Old `Route` references remain old snapshots after updates. Re-read after a revision
change. `Revision` is a coarse change signal; there are no caches or dependency
indexes to invalidate yet. The graph is single-threaded and must not be mutated
during enumeration. Revision is a signed 64-bit counter; wraparound after roughly
9.22e18 changes is outside the supported operational lifetime.

Unknown nonnegative IDs throw `KeyNotFoundException`; negative IDs throw
`ArgumentOutOfRangeException`. Duplicates throw `ArgumentException`. There is no
physical deletion, endpoint reassignment or ID-reuse API. Routes can be disabled
and later enabled. No reachability computation is performed.

## Theoretical costs

Let V be locations, E routes and d(v) the out-degree, including unavailable routes.
The expected costs below assume normal hash-table behavior; insertion costs are
amortized over resizing. They are theoretical estimates, not measured speed claims.

| Operation | Best / expected cost | Worst case |
|---|---|---|
| Add location | O(1) / amortized O(1) | O(V) for resize/collisions |
| Add route | O(1) / amortized O(1) | O(V + E), including dictionaries and list growth |
| Get location | O(1) / O(1) | O(V) |
| Get route, update metrics or availability | O(1) / O(1) | O(E) |
| Request outgoing enumeration (without iterating) | O(1) / O(1) | O(V) for vertex lookup |
| Consume outgoing enumeration | O(d(v)) expected; O(1) if empty | O(V + d(v)E) including initial lookup and pathological route hashing |
| Enumerate all locations / routes | O(V) / O(E) | O(V) / O(E) |
| Counts, revision | O(1) | O(1) |

Graph storage is O(V + E): each edge has one route record and one integer in one
adjacency list. Location resource data adds O(R) entries across the galaxy, so
the total is O(V + E + R); the current seven resource types bound R by 7V. Model
construction is O(1) for scalar-only models; copying k resource/effect entries
costs O(k) expected time and space. Outgoing iteration uses O(1) auxiliary space;
it does not copy a neighbor array. Retained old snapshots consume additional
caller-owned memory. New route/metric objects on updates trade allocations for
simple, enforceable validation and immutable snapshots. Profiling may justify a
more compact representation later; the extreme dataset has not been benchmarked.

## Reproducible example and checks

Run from the repository root:

```sh
dotnet build --disable-build-servers
dotnet test --disable-build-servers
dotnet run --no-build --project src/Chronos.Cli -- example
```

No CLI arguments also select the example. An unknown command or excess arguments
print usage to stderr and return exit code 1. The CLI prints four locations, four
routes (three available), one ship, one pending mission, one infrastructure option
and one unapplied event. Farhaven has no incoming or outgoing routes. The fixture
is hard-coded without random input; each call constructs independent graph state.

Tests cover model boundaries and invalid values, defensive copies, event payloads,
direction, duplicate/sparse/maximal IDs, empty/disconnected graphs, parallel routes,
self-loops, zero weights/capacity, availability toggles, all-weight replacement,
old snapshots, revision tracking and failed-mutation invariants. A 20-node/100-edge
reference test uses seed **104729** and 300 mixed edits. A 2,000-node/10,000-edge
fixture verifies that every edge appears exactly once in the correct adjacency.
Neither test is a timing or memory benchmark.

Observed completion checks (SDK 10.0.401, macOS ARM64):

| Check | Result |
|---|---|
| `dotnet build --disable-build-servers` | Passed, 0 warnings, 0 errors |
| `dotnet test --disable-build-servers` | Passed, 67 tests, 0 failures, 0 skipped |
| `dotnet run --no-build --project src/Chronos.Cli -- example` | Exit 0, expected summary |
| CLI smoke checks using the built DLL | Default/example output equal and repeatable; unknown command and excess arguments exit 1 with stderr usage |

Sandboxed builds stalled on some attempts; the final successful build and example
were run with approved sandbox escalation. The final test run and CLI smoke checks
also completed successfully. No results are inferred from interrupted builds.

## Remaining work

No JSON input/output, fleets, simulation, scoring, decision dependencies or
optimization exists yet. No claim is made about plan feasibility, shortest paths,
experimental performance, scalability to the extreme tier or PULSE effectiveness.
Phase 2 will add the Dijkstra baseline only after explicit authorization.
