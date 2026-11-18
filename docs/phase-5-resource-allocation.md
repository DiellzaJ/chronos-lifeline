# Phase 5 — minimum-cost resource allocation

## Scope and interfaces

`MinCostFlowSolver` implements successive shortest augmenting paths with reverse
residual edges and integer potentials. It solves a compact `FlowProblem` with
nonnegative original costs, integer capacities and an explicit requested flow.
Original arc indices are stable IDs. Self-loops, parallel and antiparallel arcs
are supported. No external optimizer or new package is used.

`AllocationNetworkBuilder.Build(graph, resource, policy, atHours, candidateRouteIds)`
constructs a reduced **single-resource** transport network from current inventory
snapshots and Phase 4 forecasts. Omitted candidate IDs select all galaxy routes;
an explicit subset is marked restricted. `ResourceAllocator.Allocate(network)`
returns conserved export, receipt, shortage and aggregate route-flow proposals.
Inputs are immutable snapshots; no stock or reservations are changed.

This is a transport relaxation, not a ship-feasible civilization plan. It does
not assign spacecraft, check voyage fuel/availability/cargo/deadline combinations,
reserve capacity across plans, apply deliveries or implement a simulator. Those
checks must be reconciled by Phase 6 before execution. PULSE remains unimplemented.

## Quantities, costs and approximation

The solver uses **`long` integer quantity quanta and cost ticks** with checked
arithmetic. This avoids floating residual capacities, epsilon-based conservation
or silently negative remaining stock. A caller-selected positive `QuantityQuantum`
maps one flow unit to resource units (default 1). Existing domain rates/stock remain
`double`; there is no domain-model rewrite or claim of exact continuous optimization.

Supply, route allowances, demand and receiving headroom are rounded **down** to
whole quanta. Conversion checks the reconstructed quantity against the original
bound and conservatively reduces a count if rounding would exceed it. Receiving
counts also check the resulting stock against capacity. Counts are restricted to
2^53-1 for exact integer-to-double representation. Large quantities can require a
coarser quantum; unsupported ranges throw rather than wrap or report infeasibility.

Demand's sub-quantum remainder is retained as `UnrepresentedQuantity` and included
in `UnmetQuantity`. It is not silently reported as supplied. The integer objective
does not price this unrepresented remainder. In ideal arithmetic flooring loses
less than a quantum at each bound; binary rounding can make it more conservative.
There is no general approximation ratio for quantization or restricted candidates.

For each physical route, cost per quantum is

`ceil(q * (distance * distancePrice + riskExposure * riskPrice))` ticks.

Prices are finite nonnegative ticks per resource unit per distance/exposure unit.
They are an explicit **linear allocation-cost model**, not actual ship operating
cost or voyage fuel. Demand penalty is `ceil(basePenalty * inventoryImportance)`
ticks per unmet quantum. Importance is a nonnegative dimensionless multiplier.
Penalty zero is permitted; expensive transport can deliberately be declined in
favor of a shortage penalty. No uncalibrated global survival score is claimed.

All evaluated arithmetic is checked. Path distances, potentials, capacities,
products and total costs must fit their numeric representations. Even an unused
very expensive branch can trigger an overflow, conservatively failing the query.
`long.MaxValue` is a valid cost, not the unreachable sentinel: separate reachability
bits distinguish unknown distances. Negative original costs are rejected; negative
reverse residual costs are internal and necessary for rerouting.

## Supply and demand construction

For a modeled resource inventory, let S be current stock, Q safety stock and F its
no-delivery forecast at the policy horizon. Construction uses the policy's explicit
production/consumption margins as in Phase 4:

```text
available export quantity = max(0, min(S-Q, F.projectedStock-Q))
required receipt quantity = F.unmetDemand + max(0, Q-F.projectedStock)
receiving headroom = capacity - current stock
```

Unavailable inventories export and receive zero, while their continuing modeled
demand can remain explicitly unmet. Missing resource entries are unmodeled, not
certified healthy. Safety targets must fit each modeled inventory's capacity.

The export formula protects both present reserves and declining-stock horizon
reserves. Positive future production is **not booked as exportable current stock**.
Receipt allowance is at most both quantized demand and current headroom. It does
not manufacture storage by assuming future consumption has already occurred.
Consequently, a large horizon need may remain partly unmet even when later timed
deliveries could serve it; scheduling can revisit that conservative restriction.

Route allowance is the floored cargo capacity of an available, positive-reliability
route. It is conservatively shared as a **single-batch allowance** across all
flows on that route. This does not redefine Phase 1's physical per-traversal limit
as a per-hour congestion model. Multiple journeys might carry more over time, but
this batch never oversubscribes its allowance. Route fuel, timing and reliability
products still need voyage-level reconciliation.

## Reduced network and artificial shortage arcs

The model avoids an all-suppliers-by-all-demands shortest-path matrix. It keeps
selected physical routes with positive quantum capacity, computes forward
reachability from positive supplies and reverse reachability from positive receipt
allowances, and retains only their intersection. Every eligible source-to-demand
path stays in this corridor union. Dead-end removal is lossless relative to the
selected route set; caller candidate restrictions can exclude good paths.

Sparse galaxy IDs map to compact flow indices. Super-source/sink are vertices
0/1 in a separate namespace. Each demand has a private terminal:

```text
super-source -> galaxy supplier: export allowance, cost 0
galaxy u -> galaxy v: shared route allowance, route cost
galaxy destination -> demand terminal: receipt/headroom allowance, cost 0
super-source -> demand terminal: requested amount, shortage penalty
demand terminal -> super-sink: requested amount, cost 0
```

The required total flow is the sum of quantized requests. Shortage arcs are
**accounting flow, not fabricated resources**: they never inject original forward
flow into a galaxy location. Only actual supplier injections and physical receipt
arcs count toward resource exports/receipts. All demand terminals remain even if
physically unreachable, so the objective can report a real shortage rather than
pretend the request disappeared during reduction.

For physical route flows x and actual receipts r, the modeled objective is

`sum(routeCost[e] * x[e]) + sum(penalty[d] * (requested[d] - r[d]))`.

Capacity constraints, physical-node conservation, stock/export limits, receipt
headroom and demand quotas are hard. Over-receipt and destination overflow waste
are prohibited rather than traded against cost. **Time-dependent source production
overflow, relocating excess to warehouses and broader waste costs are not optimized
by this relaxation.** They remain outstanding assignment integration work for
later planning/scoring/evaluation, not a completed global waste-minimization claim.

The returned physical flows are aggregate route quantities, not decomposed
origin/destination missions. Independent resource calls also do not reserve shared
route/fleet budgets against one another. They must not be executed or combined
without the later reservation/scheduling layer and fresh-state validation.

## Successive shortest augmenting paths

Each original arc has a forward residual edge and a reverse edge with negated cost;
paired indices differ by XOR 1. Initially reverse capacity is zero and potential
is zero, valid because all usable original costs are nonnegative.

```text
while sent < required:
    stop explicitly if the augmentation limit is reached
    Dijkstra on positive residual capacities and reduced costs c+p[u]-p[v]
    if sink is unreachable: return a conserved partial flow
    update p[v] += distance[v] for every reached v
    find the bottleneck on the predecessor path, bounded by remaining request
    push that many units; increase paired reverse capacities
    accumulate original signed path cost and flow using checked arithmetic
return requested-flow completion
```

Dijkstra runs to exhaustion before potential updates; stopping at the sink without
handling unsettled potentials could break the invariant. It uses a standard .NET
priority queue, lazy stale entries, strict improvements and vertex-ID ties. The
core relaxation, reverse-edge maintenance and augmentation logic are written here.

For each reachable positive residual edge, Dijkstra's triangle inequality ensures
updated reduced cost is nonnegative. Predecessor-path edges become tight, so newly
enabled reverse edges have zero reduced cost. Reverse edges only connect previously
reachable path vertices; an unreachable region cannot become newly reachable by
that augmentation. Potentials telescope to the same constant on all source/sink
paths, so reduced-cost and original-cost shortest paths agree.

Starting from zero flow with no negative-cost cycle, shortest-path augmentation
preserves minimum cost for the current sent amount. The bottleneck preserves all
capacities and conservation. If no augmenting path remains, the residual reachability
cut establishes maximum attainable flow up to the requested amount. Thus a complete
uncapped run minimizes cost **for this integer network**, not the entire galaxy
with fleet/timing/continuous quantities. The exhaustive tests check this claim.

Core termination distinguishes `RequiredFlowSent`, `Unreachable`, and
`AugmentationLimit`. Allocation shortage arcs make full modeled flow possible even
without any physical exports; optimization completion therefore does **not** mean
real demand was supplied. `AllDemandSatisfied` checks original quantity shortfalls,
including unrepresented fractions. If capped, remaining terminal demand is recorded
as `UnoptimizedUnits` and conservatively penalized as unmet; `OptimizationCompleted`
stays false. This is a feasible shortage completion, not a claim of unavoidable
shortage or optimal cost.

The adapter independently verifies physical-node conservation, total exports equal
actual receipts, all source/route/storage bounds, and the cost identity between
core flow plus unfinished-demand penalties and the returned proposal. Quantized
unit counts are the exact conservation ledger; converted double display quantities
can exhibit grouping roundoff. All input inventories/routes remain unchanged.

## Complexity and limits

For compact N vertices/M original arcs, residual storage has 2M edges. One lazy
Dijkstra plus potential update costs O(N + M log(M+1)); arrays are reused and reset
per search. With A augmentations, total time is
**O(N+M + A*(N + M log(M+1)))** and space **O(N+M)**, including output. Each push
sends at least one integer unit, so A is at most requested flow F, subject to the
explicit cap (default 100,000). This is a pseudo-polynomial SSP bound, not a strongly
polynomial or extreme-scale performance guarantee. A bottleneck push can send many
units at once. Zero-request/empty searches still initialize/copy O(N+M) state.
No graph-input distribution is given for an average-case runtime claim.

For V galaxy vertices and C selected routes, forecast scanning and forward/reverse
reachability take O(V+C) expected time. Deterministic ID sorting adds
O(V log(V+1) + C log(C+1)); space is O(V+C). Conservative numeric rounding corrections
add their own decrement iterations (usually near a boundary); they are independent
of path-search enumeration. Hash costs assume normal expected behavior; pathological
collisions can add linear factors. The reduced network has N=O(V), M=O(V+C).

The augmentation budget does not cap builder preprocessing, one adjacency scan,
wall-clock time or peak resident memory. Diagnostics record augmentations, shortest
path searches, settled nodes, examined residual entries, relaxations, reverse edges
used, peak queue entries and solver elapsed time. Elapsed time excludes network
construction. No timed scaling/peak-memory experiment is claimed in this phase.

## Observed verification and independent baselines

Final checks on SDK **10.0.401**, macOS ARM64:

| Command/check | Observed result |
|---|---|
| `dotnet build -c Release --disable-build-servers` | Passed, 0 warnings/errors |
| `dotnet test -c Release --disable-build-servers` | Passed, 173 tests, 0 failed/skipped |
| New Phase 5 cases | 31, including all earlier 142 cases in the full suite |
| Release CLI smoke checks | Default/all resource names, reproducibility, zero horizon, fractional and storage-limited demand, invalid inputs/overflow and earlier commands passed |

Two independent exhaustive oracles each use seeds **104729, 1729, 42**, 30 cases per
seed: **90 arbitrary tiny directed flow networks** enumerate every integral arc
flow and compare maximum sent amount then minimum cost; **90 transportation tables**
enumerate all four lane allocations with shortage penalties and compare objective
values. Tests independently verify capacity/conservation. Other cases cover zero
flow/capacity/cost, parallel arcs, self-loops, reverse rerouting, scarcity/importance,
risk prices, zero penalties, reserves, unavailable inventories/routes, receiving
storage, quantization, sparse maximal IDs, snapshots, numeric overflow and caps.

An independent test-only greedy baseline sorts four lanes by cost and never repairs
an earlier choice. With supplies/demands (1,1), capacities one each and lane costs
`[[0,1],[1,100]]`, it takes the free first lane and then the cost-100 lane: total
**100**. Residual rerouting assigns the two cross lanes for cost **2**, fully supplying
both demands. These are observed tiny-case correctness/quality results, not general
performance comparisons or proof that min-cost flow always beats every heuristic.

## CLI example

```sh
dotnet build -c Release --disable-build-servers
dotnet test -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Cli -- allocate
dotnet run -c Release --no-build --project src/Chronos.Cli -- allocate food 24 0.25
dotnet run -c Release --no-build --project src/Chronos.Cli -- allocate medicine 40
```

`allocate [resource] [horizon-hours] [quantity-quantum]` defaults to food/24/1 on
the existing example galaxy. Resource names are food, water, energy, fuel, medicine,
rare-minerals and construction-materials. Safety stock/margins are zero, distance
price=1, risk price=10 and base shortage penalty=100. All are illustrative policy
choices, not university-supplied weights. Numeric input/output is invariant-culture.
The same entry point was tested directly via `dotnet
src/Chronos.Cli/bin/Release/net10.0/Chronos.Cli.dll allocate`.

Observed default output: two modeled inventories, 4 candidate/3 eligible/2 retained
routes, 5 flow vertices/6 arcs. It proposes **18 food units** from Helios (10) to
Dawn (20) on route 100. Donor remaining stock is **482**, recipient resulting stock
**48**, transportation/risk cost **288 ticks**, shortage cost **0**. One augmentation
settles 5 flow nodes and examines 12 residual entries. Source-stock and graph
snapshots are not changed. The retained reverse galaxy route has zero assigned flow.

`allocate medicine 24` reports the sub-quantum need (about 0.4) as unmet, even though
the zero-unit flow optimization completes. `allocate medicine 40` proposes two
medicine units at cost 32. A 1,000-hour food request is storage-limited: receipts
are capped at 70 units and 1,900 required units remain unmet. Horizon zero makes
no future demand and performs no allocation. Exit 0 means optimization completed
(shortage can remain); 1 invalid input, 3 numeric range failure, 4 limited search.

At Phase 5 completion, Phase 6 fleet/mission scheduling remained unimplemented and
required a new explicit request. The subsequent request authorized Phase 6; see
`phase-6-mission-scheduling.md` for its separate implementation and validation.
