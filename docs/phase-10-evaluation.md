# Phase 10 — reproducible evaluation and final limits

## Scope

Phase 10 adds deterministic assignment-sized data generation, route and scheduling benchmark commands, repeated PULSE comparison, versioned route-query JSON, machine-readable reports, and a deterministic strategy recommender. It does not claim to implement a globally optimal civilization optimizer. Existing algorithm reports remain the detailed source for each subsystem's correctness and costs.

## Reproduction environment and method

Observed 2026-11-28 on macOS 26.6.2, arm64, .NET SDK 10.0.401 and runtime .NET 10.0.12. CPU model could not be retrieved in the sandbox. Route comparisons use seed 42, two warmups and seven measured repetitions per method, run sequentially without forced garbage collection. Graph construction is outside the per-query timers. Each timer includes the public routing call; therefore A* timings include its graph-wide geometric-heuristic validation. Managed allocation is a calling-thread allocation delta. The .NET process peak-working-set API returned zero, and the sandboxed `/usr/bin/time -l` could not query `kern.clockrate`; no peak-memory number is reported. These runs are one machine, one seed and one generated topology, not a general workload distribution.

## Assignment-tier route results

Typical generated graphs are directed forward graphs with a guaranteed chain and fixed-seed shortcut edges. Location x-coordinates increase with IDs; every route's distance is at least its coordinate displacement, so the Euclidean distance heuristic is admissible and consistent. The query is location 1 to the last location, minimizing distance. Both methods returned exactly equal cost in every tier.

| Tier | Locations / routes / missions | Dijkstra median ms [min,max] | A* median ms [min,max] | Dijkstra / A* median allocated bytes | Settled nodes Dijkstra / A* | Examined edges Dijkstra / A* |
|---|---:|---:|---:|---:|---:|---:|
| Small | 100 / 500 / 50 | 0.142 [0.133, 0.162] | 0.097 [0.082, 0.099] | 27,480 / 16,416 | 100 / 11 | 500 / 42 |
| Medium | 1,000 / 10,000 / 500 | 2.539 [2.513, 2.629] | 1.435 [1.419, 5.240] | 310,064 / 244,248 | 1,000 / 174 | 10,000 / 1,751 |
| Large | 10,000 / 100,000 / 5,000 | 38.522 [13.713, 41.017] | 6.412 [6.271, 10.285] | 2,797,952 / 1,076,520 | 10,000 / 80 | 100,000 / 770 |
| Extreme | 100,000 / 1,000,000 / 50,000 | 209.343 [175.542, 221.101] | 20.333 [19.682, 58.855] | 31,450,944 / 9,655,552 | 100,000 / 1,218 | 1,000,000 / 12,170 |

The large and extreme timings show noticeable run-to-run variability. The edge/node counts explain the generated workload's search reduction; they do not prove A* wins on arbitrary geometry. A* still performs an O(V+E) validation scan for this query implementation. Dijkstra has no such preprocessing, and the selector therefore avoids recommending A* for small, uncertain, or under-budget cases.

## Worst-case and ablation observations

`benchmark small 7 42 --case equalbound` creates a graph where every route distance equals its Euclidean lower bound. All reachable labels have the same A* priority, so the deterministic ID tie-break explores the full reachable graph. Dijkstra and A* both settled 100 nodes, examined 500 edges and returned cost 99. Dijkstra median was **0.095 ms** (0.089–0.110) with **24,440** managed bytes; A* was **0.189 ms** (0.183–0.203) with **36,064** bytes. This is an observed case where heuristic validation adds overhead without reducing the search.

The Phase 3 dominance-pruning ablation remains the controlled small exact comparison: pruning retained the same two frontier routes while generating 5 labels / allocating 3,856 bytes versus 21 / 8,224 with pruning disabled. A one-label cap lost a feasible frontier choice. The [Phase 3 report](phase-3-constrained-routing.md) records the fixture and repetitions. This Phase 10 work did not repeat that ablation at million-edge scale.

## Scheduler and dynamic-repair comparisons

On the small generated tier (seed 42, 100 locations, 500 routes, 50 missions, 10 spacecraft), one warmup and seven runs compared first-feasible scheduling with the improved scheduler limited to four order-relocation reconstructions:

| Method | Median ms [min,max] | Median managed bytes | Assigned utility | Assigned missions | Route score |
|---|---:|---:|---:|---:|---:|
| First-feasible | 24.923 [23.876, 28.216] | 7,278,936 | 3,202 | 11 | 20.117 |
| Bounded improvement | 74.966 [31.332, 181.343] | 50,568,704 | 3,268 | 12 | 20.388 |

On this fixture the bounded improvement added one assignment and 66 utility points, while taking more median time and allocation. Route score is a secondary objective after utility and therefore increased; no global improvement guarantee follows. The configuration's four attempts and the dataset generation rules must be considered when interpreting it.

`pulse-benchmark 7` uses two warmups and seven repetitions on the fixed two-mission Phase 9 route-change fixture:

| Method | Median ms [min,max] | Median managed bytes | Utility / assignments / route score |
|---|---:|---:|---:|
| Blind first-feasible | 0.0092 [0.0083, 0.0108] | 12,528 | 14 / 2 / 0.1633 |
| Full improved scheduler | 0.0422 [0.0406, 0.0437] | 59,856 | 14 / 2 / 0.1633 |
| PULSE localized repair | 0.0215 [0.0179, 0.0435] | 24,504 | 14 / 2 / 0.1633 |

PULSE seeded one mission, repaired one, and preserved one independent assignment. It used less median time and managed allocation than full reoptimization on this tiny fixture, but more than blind first-feasible. Solution metrics were equal. The fixture is too small to infer how dependency-index construction behaves at larger mission counts; PULSE is also not yet wired into `SimulationEngine`.

Phase 4's [forecast/no-forecast case](phase-4-shortage-forecasting.md) established a warning at hour 0 and dispatch due at hour 5 before the reactive empty-stock boundary at hour 15. It measures analytical lead time, not a delivered-resource or survival improvement. No end-to-end forecast strategy runtime comparison was run in Phase 10.

## Strategy selection policy

`AdaptiveStrategySelector` returns a deterministic recommendation from counts, affected fraction, urgency hours, uncertainty in [0,1], previous-plan/event availability and an integer work budget. For route queries it recommends A* only from 10,000 locations and 50,000 routes upward, below 0.20 uncertainty, with budget at least V+E; otherwise it recommends Dijkstra. For mission planning it recommends PULSE when an event and previous plan are present, affected work is no more than 20% and at most 64 missions, and budget covers 16 work units per affected mission. Otherwise it recommends bounded improvement when mission count is at most 10,000, urgency exceeds one hour and budget covers four units per mission; remaining cases use first-feasible.

These thresholds are transparent policy parameters motivated by current test/fixture evidence. They are not trained thresholds, online performance predictors or guarantees. The API recommends a method; it does not silently replace existing public algorithm calls.

## JSON and complexity

`generate <tier> <path> [seed]` writes version 1 JSON by streaming entities to a `Utf8JsonWriter`. `route-json <input> [dijkstra|astar]` reads that schema (or a compatible route-query document) and emits a machine-readable result containing input counts, query, path, cost, graph revision and search telemetry. The schema currently focuses on graph, resource, spacecraft and mission data for a route query; it does not serialize infrastructure or polymorphic dynamic events, and loading materializes DTOs before constructing the graph.

For V locations, E routes, M missions and S spacecraft, generation takes expected O(V+E+M+S) time and space, excluding the graph's own keyed lookup factors. JSON save takes O(V+E+M+S) time and O(1) additional entity storage while writing in deterministic insertion order. JSON load uses O(V+E+M+S) temporary DTO storage in addition to the constructed graph. Benchmark summaries retain O(r) scalar samples for r repetitions rather than retaining every route path. The strategy recommendation itself is O(1) time and space.

## Reproduce

```sh
dotnet build -c Release --disable-build-servers
dotnet test -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Cli -- benchmark small 7 42
dotnet run -c Release --no-build --project src/Chronos.Cli -- benchmark medium 7 42
dotnet run -c Release --no-build --project src/Chronos.Cli -- benchmark large 7 42
dotnet run -c Release --no-build --project src/Chronos.Cli -- benchmark extreme 7 42
dotnet run -c Release --no-build --project src/Chronos.Cli -- benchmark small 7 42 --case equalbound
dotnet run -c Release --no-build --project src/Chronos.Cli -- schedule-benchmark small 7 42 4
dotnet run -c Release --no-build --project src/Chronos.Cli -- pulse-benchmark 7
dotnet run -c Release --no-build --project src/Chronos.Cli -- generate small /tmp/chronos-small.json 42
dotnet run -c Release --no-build --project src/Chronos.Cli -- route-json /tmp/chronos-small.json astar
dotnet run -c Release --no-build --project src/Chronos.Cli -- benchmark small 3 42 --json
```

Final Phase 10 verification used `dotnet build -c Release --disable-build-servers` (0 warnings/errors) and `dotnet test -c Release --disable-build-servers` (232 passed, 0 failed/skipped). JSON generation/loading, JSON machine output, benchmark JSON and strategy selection were smoke-run. The exact run outputs are summarized above; query timings are not portable promises.

## Remaining limits

- No CPU model or peak resident memory measurement was available in this sandbox. Managed allocations are not a replacement for peak memory.
- Only the route benchmark was run at all four tiers. Mission scheduling and PULSE timing comparisons use the disclosed small fixtures.
- Generated graphs are forward DAGs with a guaranteed chain and no wormholes, route outages, events, uncertainty variation or disconnected location in the typical profile. EqualBound is an adversarial heuristic tie case, not a representative galaxy.
- The JSON command evaluates routing; it is not yet a complete hidden competition runner for allocation, infrastructure, simulation and PULSE decisions.
- No whole-civilization score comparison, hidden dataset, broad input distribution, adaptive-policy calibration, or extreme-tier scheduling result is claimed.
