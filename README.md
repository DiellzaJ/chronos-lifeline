# Chronos LIFELINE

**Predictive Galactic Survival Engine** is an undergraduate Design and Analysis of Algorithms project. It models an interstellar civilization as a changing directed network and combines routing, resource forecasting, allocation, mission scheduling, infrastructure selection, and event-driven simulation. The implementation uses C# and .NET 10, with a command-line interface and an interactive Blazor web application.

The central engineering question is how to make constrained decisions over a changing galaxy while keeping the algorithms inspectable and their limits explicit. Chronos combines standard algorithms with bounded heuristics; it does not claim globally optimal mission schedules or a novel shortest-path method.

## Capabilities

- Explore and edit a directed multigraph with stable location and route IDs, including parallel routes.
- Find scalar shortest routes with Dijkstra or A*, and search bounded feasible alternatives under ship, cargo, fuel, deadline, route-capacity, and reliability constraints.
- Forecast inventory shortages under deterministic constant-rate assumptions.
- Propose resource transfers with a min-cost flow network and translate flows into candidate supply missions.
- Assign missions to ships using constrained route alternatives and bounded schedule improvement.
- Select infrastructure recommendations under a discretized budget.
- Run chronological event simulation, including dispatch, travel, arrival, route disruptions, and shortage reassessment.
- Repair affected schedule regions with PULSE (Predictive Urgency and Localized Search Engine), validating the merge and falling back to full scheduling when needed.
- Run seeded experiments and inspect raw JSON results under [`results/`](results/).

PULSE is an integration of dependency indexing, urgency ranking, localized rescheduling, and validation. Its local search is bounded and heuristic. Shortage reassessment is a separate event-triggered policy; it can create and schedule new proposals after selected events.

## Quick start

Install the .NET 10 SDK, clone the repository, and run from its root:

```sh
dotnet restore Chronos.slnx
dotnet build Chronos.slnx -c Release
dotnet test Chronos.slnx -c Release
```

### Run the web application

```sh
dotnet run -c Release --project src/Chronos.Web --launch-profile http --urls http://localhost:5080
```

Open <http://localhost:5080>. Use the navigation to explore the galaxy, edit a scenario, compare routes, inspect forecasts and allocations, schedule missions, and run simulation or integrated planning. Stop the server with `Ctrl+C` in the terminal.

### Run the CLI

```sh
dotnet run -c Release --project src/Chronos.Cli -- example
dotnet run -c Release --project src/Chronos.Cli -- route 10 20 distance
dotnet run -c Release --project src/Chronos.Cli -- route-astar 10 20 distance
dotnet run -c Release --project src/Chronos.Cli -- forecast 24
dotnet run -c Release --project src/Chronos.Cli -- allocate food 24
dotnet run -c Release --project src/Chronos.Cli -- schedule
dotnet run -c Release --project src/Chronos.Cli -- simulate 24
dotnet run -c Release --project src/Chronos.Cli -- pulse-compare
```

Validate and run the supplied blocked-route scenario:

```sh
dotnet run -c Release --project src/Chronos.Cli -- scenario-validate testdata/scenarios/route-blocked.json
dotnet run -c Release --project src/Chronos.Cli -- scenario-run testdata/scenarios/route-blocked.json --mode simulate
```

Export the deterministic scenario examples, then run the integrated rescue example:

```sh
dotnet run -c Release --project src/Chronos.Cli -- scenario-export-examples /tmp/chronos-scenarios
dotnet run -c Release --project src/Chronos.Cli -- scenario-run /tmp/chronos-scenarios/autonomous-rescue.json --mode integrated --strategy pulse-fallback --text
```

Integrated mode emits JSON by default; `--text` prints a concise report. Supported strategies are `global-baseline`, `full-improved`, and `pulse-fallback`. The CLI also provides `benchmark`, `routing-compare`, `forecast-compare`, `schedule-benchmark`, `integrated-benchmark`, `pruning-benchmark`, and `pulse-benchmark`; run a command without optional arguments to see its defaults, or inspect [`src/Chronos.Cli/Program.cs`](src/Chronos.Cli/Program.cs) for the accepted forms.

## System map

```mermaid
flowchart LR
    User[Web UI or CLI] --> Scenario[Scenario snapshot]
    Scenario --> Graph[Directed multigraph]
    Graph --> Route[Routing]
    Scenario --> Forecast[Inventory forecast]
    Forecast --> Flow[Resource allocation]
    Flow --> Proposals[Supply mission proposals]
    Route --> Schedule[Mission scheduler]
    Proposals --> Schedule
    Scenario --> Schedule
    Schedule --> Simulation[Chronological simulation]
    Simulation --> Events[Dynamic events]
    Events --> PULSE[PULSE localized repair]
    Events --> Reassess[Shortage reassessment]
    PULSE --> Simulation
    Reassess --> Forecast
    Schedule --> Infrastructure[Infrastructure recommendations]
    Simulation --> Results[Diagnostics and outcomes]
```

The web session works on a scenario workspace with baseline and working snapshots. The CLI can load JSON scenarios or use deterministic demonstrations. The algorithm assemblies do not depend on the web presentation layer.

## Repository layout

| Path | Responsibility |
|---|---|
| [`src/Chronos.Core`](src/Chronos.Core) | Validated domain types, scenario graph, and deterministic example data. |
| [`src/Chronos.Algorithms`](src/Chronos.Algorithms) | Routing, forecasting, allocation, scheduling, infrastructure, and simulation. |
| [`src/Chronos.Pulse`](src/Chronos.Pulse) | Dependency-aware schedule repair and simulation strategy adapter. |
| [`src/Chronos.Evaluation`](src/Chronos.Evaluation) | Scenario snapshots, autonomous orchestration, and experiment generation. |
| [`src/Chronos.Cli`](src/Chronos.Cli) | CLI commands and text/JSON output. |
| [`src/Chronos.Web`](src/Chronos.Web) | Interactive Blazor application. |
| [`tests/Chronos.Tests`](tests/Chronos.Tests) | Unit, algorithm, integration, and regression tests. |
| [`testdata/scenarios`](testdata/scenarios) | Deterministic scenario JSON fixtures. |
| [`results`](results) | Raw experiment outputs with run configuration and measurements. |

## Technical report

### 1. Problem model and assumptions

Let a galaxy be a directed multigraph `G = (V,E)`. Each location has a stable integer ID, type, coordinates, population and inventory state. Each route has a stable ID, ordered endpoints, distance, nominal travel hours, fuel cost, risk exposure, capacity, reliability, and availability. Parallel edges are allowed, and a route from `u` to `v` does not imply a route from `v` to `u`.

The graph stores sparse IDs in dictionaries and each vertex stores its outgoing route IDs. For `V` locations and `E` routes, graph storage is `O(V+E)`; scanning the choices leaving a vertex is proportional to its out-degree. Updating an existing route or location is expected `O(1)` dictionary work plus local validation and increments the graph revision. The graph implementation is in [`GalaxyGraph.cs`](src/Chronos.Core/Graph/GalaxyGraph.cs).

The model uses simulation hours, nonnegative resource and fuel units, nonnegative route distance, and reliability/probability values in `[0,1]`. Risk exposure is an additive route metric; it is not interpreted as a failure probability. The route reliability of a path is ship reliability multiplied by route reliabilities under a multiplicative independent-component assumption. Travel duration is the greater of nominal hours and `distance / ship speed`, except that wormholes use their nominal duration. Fuel is charged per traversal.

The graph supports locations, routes, spacecraft, missions, inventories, infrastructure proposals, and typed events. The chronological simulation currently models deterministic travel and does not sample failures from reliability. Scenario input validation is implemented in the domain and JSON loading paths.

### 2. Objective functions and calculations

#### Scalar route objective

For a path `p`, the scalar route score is a weighted sum of normalized additive metrics:

```text
score(p) = wD * distance(p)/sD
         + wT * travelHours(p)/sT
         + wF * fuel(p)/sF
         + wR * riskExposure(p)/sR
```

Weights and scales come from the request. Dijkstra and A* require nonnegative edge contributions for the selected objective. The route implementations are [`DijkstraRouter.cs`](src/Chronos.Algorithms/Routing/DijkstraRouter.cs) and [`AStarRouter.cs`](src/Chronos.Algorithms/Routing/AStarRouter.cs).

#### Constrained route alternatives

The constrained router rejects infeasible extensions: unavailable or over-capacity routes, incompatible ship capabilities, insufficient fuel, cargo that exceeds ship or route capacity, invalid ship/mission state, missed deadlines, or paths below the minimum success-probability threshold. A label carries additive route metrics and accumulated reliability. At a vertex, label `a` dominates `b` when `a` is no worse in every minimized metric and reliability is at least as high, with at least one strict improvement. Dominated labels can be discarded without removing a better feasible continuation under these monotone constraints. The search is explicitly capped, so truncation means the returned set may be incomplete.

#### Inventory projection

For an inventory with starting stock `S`, horizon `H`, production rate `P`, consumption rate `C`, production loss fraction `l`, and consumption increase fraction `g`, the deterministic projection is:

```text
effectiveProduction = P * (1 - l)
effectiveConsumption = C * (1 + g)
netRate = effectiveProduction - effectiveConsumption
rawEndingStock = S + netRate * H
endingStock = clamp(rawEndingStock, 0, storageCapacity)
unmetDemand = max(0, -rawEndingStock)
overflow = max(0, rawEndingStock - storageCapacity)
```

If `netRate < 0`, estimated stockout time is `S / -netRate`. If the inventory is unavailable, forecast production and starting stock are treated as zero. Stress values are deterministic assumptions, not probabilities; they affect forecasts and allocation assumptions, not the simulation's actual rates. Each inventory projection takes `O(1)` time and space. See [`ResourceForecaster.cs`](src/Chronos.Algorithms/Forecasting/ResourceForecaster.cs).

#### Resource allocation

For a single resource, the allocator builds a flow network from available supply, demand, and directed transport capacity. Quantities use integer quanta: supply, demand, and route capacity are rounded down conservatively; route costs are converted to integer cost ticks. Residual reverse edges allow earlier flow choices to be revised. Shortage arcs carry a penalty so the network can represent unmet demand. The successive-shortest-augmenting-path implementation uses reduced costs and node potentials; flow conservation is checked. This computes an allocation proposal, not physical transfers. It does not mutate inventories or enforce fleet availability; later mission scheduling applies those constraints. See [`ResourceAllocator.cs`](src/Chronos.Algorithms/Allocation/ResourceAllocator.cs) and [`MinCostFlowSolver.cs`](src/Chronos.Algorithms/Flow/MinCostFlowSolver.cs).

#### Mission scheduling

The scheduler orders jobs deterministically by priority, deadline, importance, then ID. For each mission it checks inventory reservations, destination storage, ship capability, cargo and route capacities, fuel, reliability, deadline, and the ship's timeline. It considers bounded constrained-route alternatives and chooses by configured route score, arrival, and ship ID. The improved mode tries a bounded set of mission-order relocations and keeps a candidate when total utility improves, then assignment count, then deterministic tie-break criteria. Utility is `(priority + 1) * importance`. This is a heuristic with bounded local search, not a global optimizer. See [`MissionScheduler.cs`](src/Chronos.Algorithms/Scheduling/MissionScheduler.cs).

#### Infrastructure selection

Infrastructure value is an additive policy score: projected resource production benefit over the post-construction horizon plus weighted population, technology and strategic-value terms. A 0/1 dynamic program selects projects under a discretized budget. Costs are rounded up to cost quanta and the budget is rounded down, so the discretization does not exceed the stated budget. The result is a recommendation; the simulation does not construct the selected projects. A greedy benefit/cost baseline is also available. See [`InfrastructurePlanner.cs`](src/Chronos.Algorithms/Infrastructure/InfrastructurePlanner.cs).

#### Simulation score

The implemented score is a normalized quality index, not the illustrative assignment expression `αQ − βT − γM − δR`. Its default configurable weights are 0.30 survival, 0.30 resource security, 0.30 mission completion, and 0.10 completed-mission reliability:

```text
index = 100 * clamp(0.30*survival + 0.30*resourceSecurity
                  + 0.30*missionCompletion + 0.10*reliability, 0, 1)
```

Survival is final/initial population, clamped to `[0,1]`. Resource security averages each inventory's stock divided by storage capacity, clamped to `[0,1]`; unavailable or zero-capacity inventory contributes zero. Mission completion is completed mission utility divided by total utility, using `(priority+1)*importance`; if total utility is zero it falls back to completion count, and a scenario with no missions receives one. Reliability is the average reliability of completed missions; it is zero if missions exist but none complete, and one if no missions exist. The index has no direct runtime, memory, fuel, risk, construction, waste, growth, territory or shortage penalty. Therefore a reduction in shortages does not guarantee an increase in this index. See [`SimulationScenario.cs`](src/Chronos.Algorithms/Simulation/SimulationScenario.cs).

### 3. Algorithms and pseudocode

Pseudocode uses `Adj(u)` for outgoing edges and assumes validation and configured work caps described above.

#### Dijkstra and A*

```text
DIJKSTRA(source, target, objective):
  dist[source] = 0; push (0, source)
  while queue not empty:
    (d,u) = pop minimum; if d != dist[u]: continue
    if u == target: return reconstruct(predecessor, target)
    for edge (u,v) in Adj(u):
      nd = d + objective(edge)
      if nd < dist[v]: dist[v] = nd; predecessor[v] = edge; push(nd,v)
  return unreachable

A_STAR(source, target, objective):
  validate geometric lower-bound consistency against every usable edge
  h = validated heuristic, or zero if unsafe/disabled
  run the same relaxation loop ordered by g[u] + h(u)
  return path when target is removed with its current best priority
```

A*'s heuristic validation costs `O(V+E)`. With a zero heuristic it is still the A* implementation, but priorities equal Dijkstra's `g` priorities, so its search behavior is Dijkstra-like.

#### Bounded Pareto route search

```text
CONSTRAINED_ROUTES(request):
  initialize source label with zero metrics and ship reliability
  while active label queue not empty and work caps not reached:
    label = remove next label
    for edge in Adj(label.vertex):
      candidate = extend(label, edge)
      if candidate violates any hard constraint: continue
      if an active label at destination dominates candidate: continue
      deactivate labels dominated by candidate
      insert candidate into bounded frontier and queue
  return feasible destination labels and truncation diagnostics
```

This exposes the core pruning rule. Frontier and generated-label limits protect runtime and memory, but a truncated result is not a proof that all alternatives were found.

#### Forecast and min-cost flow

```text
FORECAST(inventory, H, stress):
  compute effective rates and rawEndingStock
  clamp ending stock to [0, storage]; calculate unmet demand, overflow, stockout
  return forecast and assumptions

ALLOCATE(resource, forecasts, graph, quantum):
  build supply/demand nodes and eligible directed capacity arcs
  add shortage arcs; conservatively quantize capacities and costs
  initialize feasible reduced-cost potentials
  while augmenting path exists and work remains:
    Dijkstra over residual arcs using reduced costs
    update potentials for reached nodes
    augment by bottleneck capacity; update forward and reverse residual arcs
  decompose source-to-demand flow into transfer proposals and shortage
```

#### Scheduling and infrastructure dynamic programming

```text
SCHEDULE(missions, ships, mode):
  order missions by deterministic priority/deadline/importance key
  for mission in order:
    enumerate capable ships and bounded feasible route alternatives
    choose best feasible ship/path; reserve inventory and ship timeline
  if mode is bounded-improvement:
    try at most configured relocation attempts
    keep only candidates better by utility, assigned count, then tie-break key
  return assignments and unscheduled reasons

INFRASTRUCTURE(options, budgetUnits):
  dp[0] = 0; all other states unreachable
  for option i:
    for budget b descending:
      dp[b] = max(dp[b], dp[b-cost(i)] + benefit(i))
  backtrack best value within budget; return recommendations
```

The DP is exact for the discretized additive values and 0/1 selection model, not for unmodeled interactions among projects.

#### Chronological simulation and autonomous workflow

```text
SIMULATE(state, horizon, strategy):
  enqueue scenario events, planned dispatches, and arrivals by (time, kind, ID)
  while next item is within horizon:
    advance inventory rates to item time
    apply event or dispatch/arrival transition
    if relevant event: replan affected schedule with strategy
    if resource-change or colony-discovery event: reassess shortages separately
  advance inventories to horizon; calculate outcomes and score components

AUTONOMOUS(scenario, strategy):
  forecast -> allocate -> decompose transfers -> propose supply missions
  schedule original and proposed missions -> simulate actual dispatches/events
  produce infrastructure recommendations and diagnostics
```

The simulation is deterministic: travel is deterministic and reliability is not sampled as a random failure. A dispatch is recorded only after cargo and fuel checks and deduction. Positioning-leg plans are not dispatched by the current baseline simulator.

### 4. PULSE: localized schedule repair

PULSE responds to an event by mapping mission dependencies to routes, ships, locations and resource inventory pairs. It seeds the affected missions from the event, then expands a conservative dependency closure so shared ship timelines and inventory reservations are included. It ranks affected work by a regret proxy based on mission utility and urgency. The urgency weights are policy constants, not learned probabilities or exact counterfactual regret. Unaffected assignments are retained where possible. The changed region is rescheduled, then the merged schedule is revalidated for route availability/capacity, ship capability/location/fuel/timing, mission deadlines/reliability, inventory/storage, and ship timeline conflicts.

```mermaid
flowchart TD
    Event[Simulation event applied] --> Seed[Find directly dependent missions]
    Seed --> Closure[Expand route, ship, location and inventory dependencies]
    Closure --> Rank[Rank affected missions by utility and urgency proxy]
    Rank --> Limit{Dependency and work caps satisfied?}
    Limit -->|No| Full[Full improved scheduling fallback]
    Limit -->|Yes| Local[Reschedule affected region]
    Local --> Merge[Merge with preserved assignments]
    Merge --> Validate{Merged plan passes constraints?}
    Validate -->|No| Full
    Validate -->|Yes| Apply[Apply validated local repair]
    Full --> Apply
```

The repair preserves unaffected assignments and is correct with respect to the modeled dependency closure and post-merge validation; it does not establish global schedule optimality. New, unrepresented or changed missions, cap exhaustion or failed validation trigger full improved scheduling. In integrated simulation, a PULSE result that leaves a formerly assigned mission unscheduled also triggers full fallback. Shortage reassessment is a separate post-event policy for resource changes and colony discoveries. It reforecasts current inventories, accounts for assigned and in-transit deliveries, proposes supply missions, and submits them to scheduling. See [`PulseReplanner.cs`](src/Chronos.Pulse) and [`ShortageReassessmentPolicy.cs`](src/Chronos.Evaluation).

### 5. Complexity and resource bounds

Let `V` be locations, `E` routes, `K` the per-location label cap, `G` generated labels, `B` scanned outgoing adjacency entries across expanded labels, `P` returned paths, `L` maximum predecessor-chain length, `N/M` flow vertices/arcs, `A` augmentations, `n` infrastructure options, `U` discretized budget units, `Q` queued simulation events/dispatches/arrivals, `I` inventories, and `R` schedule replans.

| Component | Time | Additional space | Qualification |
|---|---:|---:|---|
| Graph storage | — | `O(V+E)` | Sparse numeric IDs; parallel directed edges. |
| Dijkstra | Expected `O(V + E log(E+1))` | `O(V+E)` | Lazy heap; expected dictionary lookup. |
| A* | `O(V+E)` validation plus search; worst case Dijkstra-like | `O(V+E)` | Heuristic is checked for consistency; zero fallback is allowed. |
| Constrained Pareto routing | Expected `O(V+E + B*K + G log(G+1) + K² + P*L)` | `O(V+G)` plus output paths | Bounded; adjacency can be rescanned by multiple labels. Without caps Pareto frontier can be exponential. |
| Forecast | `O(1)` per inventory | `O(1)` per inventory | Constant-rate projection. |
| Successive shortest augmenting path | `O(N+M + A*(N + M log(M+1)))` | `O(N+M)` | Heap-based reduced-cost shortest paths; integer quantization and augmentation limits apply. |
| Scheduler | Coarse bound `O((T+1)*Missions*Ships*Qroute)` | `O(V+E+Missions+Ships+frontier)` | `T` is bounded relocation attempts; `Qroute` inherits configured constrained-search caps. |
| Infrastructure DP | `O(nU)` | `O(U+P)` | Budget discretization; configured transition and path-node limits. |
| Simulation | `O(Q log Q + Q*(V+I) + R*C_schedule)` | `O(Q+V+E+I)` | Inventory advancement scans modeled state; `C_schedule` is one invoked scheduling cost. |
| PULSE | Index build `O(assignments+dependencies)`; closure bounded by dependency memberships and affected set | `O(assignments+dependencies)` | Local rescheduling inherits scheduler caps; fallback inherits full scheduler cost. |

Heap logarithms use the binary-heap comparison model; dictionary operations are expected-time. The scheduler row is intentionally coarse: the detailed cost of each route candidate depends on bounded label-search work. Caps bound attempts and labels, but a capped heuristic can omit feasible alternatives.

### 6. Experimental evaluation

#### Method and reproducibility

The checked-in JSON under [`results/`](results/) is the measurement source of truth. Benchmark records include tier, seeds, warmups, repetitions, runtime, managed allocations and algorithm counters. Measurements are deterministic seeded workloads and describe those workloads only; they are not confidence intervals or general guarantees. The process peak working set was not captured. Managed allocated bytes are not peak memory.

Phase 13 routing files use .NET 10.0.12 on macOS 26.6.2, 100 locations, 500 routes and 50 missions, two warmups and five repetitions per seed. Scheduling uses one warmup, five repetitions, two seeds and four order-relocation attempts. Pruning uses one warmup and five repetitions on seed 42. Integrated simulation uses one warmup and three repetitions for each combination of seeds 42/43 and travel multipliers 1/1.5. PULSE standalone comparison uses two warmups and five repetitions on a small fixture. Older four-tier routing figures below come from the archived Phase 10 report, generated with .NET SDK 10.0.401/runtime 10.0.12 on macOS 26.6.2 ARM64, seed 42, two warmups and seven repetitions; CPU model was unavailable. Its generator uses a forward DAG with a guaranteed chain and random shortcuts, with edge distance lower-bounding Euclidean displacement. See the [archived Phase 10 evaluation](https://github.com/DiellzaJ/chronos-lifeline/blob/c2bcfc062de2e985444e517709ead00ef78ecd2c/docs/phase-10-evaluation.md).

#### Routing scalability (archived four-tier measurements)

| Tier | Locations / routes | Dijkstra median ms | A* median ms | Dijkstra settled / edges | A* settled / edges |
|---|---:|---:|---:|---:|---:|
| Small | 100 / 500 | 0.142 | 0.097 | 100 / 500 | 11 / 42 |
| Medium | 1,000 / 10,000 | 2.539 | 1.435 | 1,000 / 10,000 | 174 / 1,751 |
| Large | 10,000 / 100,000 | 38.522 | 6.412 | 10,000 / 100,000 | 80 / 770 |
| Extreme | 100,000 / 1,000,000 | 209.343 | 20.333 | 100,000 / 1,000,000 | 1,218 / 12,170 |

![Routing median time across the archived four-tier generated workload](assets/figures/routing-scalability.svg)

These measurements show a substantial reduction in explored work for this geometric DAG workload. They do not establish that A* is faster on arbitrary graphs. On the archived equal-bound adversarial case (100 locations, 500 routes), both settled 100 vertices and examined 500 edges; Dijkstra took 0.095 ms / 24,440 allocated bytes and A* took 0.189 ms / 36,064 bytes because heuristic validation added work without reducing search.

The current small-tier Phase 13 seeds independently produced equal costs. For seed 42, Dijkstra took median 0.1435 ms, allocated 27,480 bytes and settled 100 vertices / examined 500 edges; A* took 0.1041 ms, allocated 16,416 bytes and settled 11 / examined 42. For seed 43 the corresponding medians were 0.1452 ms, 27,536 bytes, 100 / 500 and 0.1320 ms, 23,480 bytes, 32 / 156. Raw files: [`phase13-routing-small-seed-42.json`](results/phase13-routing-small-seed-42.json), [`phase13-routing-small-seed-43.json`](results/phase13-routing-small-seed-43.json).

#### Scheduling quality and runtime

| Seed | Method | Median runtime ms | Median managed bytes | Utility | Assigned | Route score |
|---|---|---:|---:|---:|---:|---:|
| 42 | First feasible | 25.6245 | 7,278,936 | 3,202 | 11 | 20.116969 |
| 42 | Bounded improvement | 113.5902 | 50,568,704 | 3,268 | 12 | 20.388018 |
| 43 | First feasible | 28.6350 | 8,783,816 | 5,158 | 12 | — |
| 43 | Bounded improvement | 49.3430 | 70,781,328 | 5,374 | 12 | — |

![Scheduling runtime and utility for two generated seeds](assets/figures/scheduling-runtime-quality.svg)

The bounded improvement raised reported utility on both seeds, while runtime and allocation costs varied by seed. These are heuristic outcomes on two small generated cases, not proof of optimality or a stable speed/quality tradeoff. Raw files: [`phase13-scheduling-small-seed-42.json`](results/phase13-scheduling-small-seed-42.json), [`phase13-scheduling-small-seed-43.json`](results/phase13-scheduling-small-seed-43.json).

#### Pareto pruning ablation

| Dominance pruning | Median runtime ms | Median managed bytes | Generated labels | Expanded labels | Feasible results | Truncated | Best score |
|---|---:|---:|---:|---:|---:|---|---:|
| Enabled | 0.7031 | 107,728 | 368 | 353 | 3 | Yes | 105.030279 |
| Disabled | 1.7593 | 863,664 | 6,958 | 1,373 | 3 | Yes | 105.030279 |

![Constrained-route pruning ablation](assets/figures/pruning-ablation.svg)

On this one workload, dominance pruning reduced generated labels and managed allocation, with the same best score among returned results. Both searches were truncated, so this does not demonstrate complete-frontier equivalence. Raw file: [`phase13-pruning-small-seed-42.json`](results/phase13-pruning-small-seed-42.json).

#### Reactive versus forecast-driven rescue

The integrated experiment uses a small 100-location / 500-route / 50-mission generated scenario, with Food inventory changes at locations 1 and 2, a route closure at hour 0.01, one budget-100 infrastructure option and a 24-hour horizon. The table aggregates the median of four measured row medians (two seeds by two deterministic travel multipliers); each row median is based on three repetitions. It compares the global baseline strategy.

| Mode | Median runtime ms | Median managed bytes | Predicted shortages | Proposed / scheduled / completed supply missions | Ending shortages | Quality index |
|---|---:|---:|---:|---:|---:|---:|
| Reactive | 0.3119 | 314,328 | 0 | 0 / 0 / 0 | 12 | 84.8500 |
| Forecast-driven | 0.6494 | 625,340 | 1 | 1 / 1 / 1 | 0 | 83.7624 |

![Reactive and forecast-driven integrated outcome](assets/figures/reactive-proactive.svg)

The forecast-driven run completed the proposed rescue and eliminated the modeled shortages in this fixture, at higher median runtime and managed allocation. Its quality index was lower. This is consistent with the implemented score: there is no direct shortage penalty, so a shortage reduction does not mathematically guarantee a higher composite index. The experiment is small and deterministic, and does not establish a general advantage for either mode. The integrated PULSE strategy rows fell back once and recorded zero localized repairs; standalone PULSE measurements are separate. Raw file: [`phase13-integrated-small-seeds-42-43.json`](results/phase13-integrated-small-seeds-42-43.json).

#### Standalone PULSE fixture

On the checked-in small PULSE comparison fixture, first-feasible scheduling had median 0.0113 ms / 12,528 managed bytes; full improved scheduling 0.0476 ms / 59,856 bytes; and PULSE 0.0216 ms / 24,504 bytes. Each returned utility 14, two assignments and route score 0.163333. PULSE localized a one-mission repair, preserving one unaffected assignment. This fixture demonstrates the intended control flow, not a general speedup claim. Raw file: [`phase13-pulse-benchmark.json`](results/phase13-pulse-benchmark.json).

### 7. Correctness evidence and limits

The automated .NET suite covers domain validation and edge cases, graph direction and mutation, routing against small reference cases, allocation conservation, scheduling constraints, event ordering, cargo lifecycle, PULSE validation and fallback, scenario serialization round trips, and integrated orchestration. JavaScript tests cover graph layout behavior. The tests establish behavior for their fixtures; they do not prove performance on arbitrary galaxy structures.

The current visual graph projection caps rendering at 300 locations and 1,500 routes for browser responsiveness. The algorithms operate on the scenario graph, not only the visible projection. Constrained routing, scheduler improvement, PULSE repair, event reassessment, and dynamic simulation all have configured bounds or supported-case limits that can omit possibilities. The simulator uses deterministic travel, does not sample reliability failures, and currently does not dispatch plans requiring a separate ship-positioning leg. Shortage reassessment runs only after resource-change and colony-discovery events and has explicit trigger and generated-mission caps. Infrastructure output remains advisory.

Further limitations include deterministic constant-rate forecasting, fixed integer discretization in allocation and infrastructure selection, policy-based urgency and benefit weights, a composite score that lacks direct shortage/runtime/memory penalties, and no captured peak working-set measurements. The larger routing experiment is a generated geometric DAG rather than a representative arbitrary dynamic graph; whole-system experiments are small tier only. No result here establishes general optimality, practical galaxy-wide simulation speed, or real-world survival prediction.

### 8. Assignment coverage

This checklist maps the original assignment's visible requirements to current code and evidence. **Full** means a working implementation and supporting tests/evaluation were found for the modeled requirement. **Partial** marks a material scope or measurement limitation. **Unsupported** marks an unimplemented or unsubstantiated requirement.

| Requirement | README section | Supporting implementation / evidence | Status |
|---|---|---|---|
| Dynamic galaxy graph and civilization entities | Problem model; System map | [`GalaxyGraph.cs`](src/Chronos.Core/Graph/GalaxyGraph.cs), domain models in [`Chronos.Core`](src/Chronos.Core) | Full |
| Route selection with multiple criteria and constraints | Objectives; Algorithms | [`Routing`](src/Chronos.Algorithms/Routing), route tests in [`Chronos.Tests`](tests/Chronos.Tests) | Full |
| At least three algorithmic approaches | Algorithms; Complexity | Routing, min-cost flow, DP, bounded Pareto search, scheduling heuristics | Full |
| Resource shortage forecasting and allocation | Objective functions; Experiments | [`Forecasting`](src/Chronos.Algorithms/Forecasting), [`Allocation`](src/Chronos.Algorithms/Allocation), conservation tests | Full |
| Mission/spacecraft scheduling with hard constraints | Objective functions; Correctness evidence | [`Scheduling`](src/Chronos.Algorithms/Scheduling), scheduler constraint tests | Full |
| Infrastructure optimization under budget | Objective functions; Complexity | [`Infrastructure`](src/Chronos.Algorithms/Infrastructure), DP and greedy comparison | Full for the implemented additive discretized model |
| Dynamic events and replanning | PULSE; Simulation | [`Simulation`](src/Chronos.Algorithms/Simulation), [`Chronos.Pulse`](src/Chronos.Pulse), event integration tests | Full for modeled event types and bounded replanning |
| Original/significantly modified contribution | PULSE | Dependency closure, regret proxy, localized repair, validation and fallback; small fixture in [`phase13-pulse-benchmark.json`](results/phase13-pulse-benchmark.json) | Partial: integration contribution; no claim of a new general optimization algorithm |
| Formal model, correctness, pseudocode, complexity analysis | Sections 1–5 | This README and corresponding source/tests | Full for implemented methods; heuristic guarantees stated explicitly |
| Experiments on increasing dataset sizes | Routing scalability | Archived four-tier route benchmark and Phase 13 small-tier raw results | Partial: routing has four tiers; integrated scheduling/simulation have only small-tier results |
| Search-space reduction evaluation | Pareto pruning ablation | [`phase13-pruning-small-seed-42.json`](results/phase13-pruning-small-seed-42.json) | Partial: single seed, both modes truncated |
| Runtime and memory/performance statistics | Experimental evaluation | Raw benchmark JSON in [`results`](results); managed allocation measured | Partial: peak process memory unavailable; no machine CPU model in archived run |
| Experiment using illustrative `αQ − βT − γM − δR` score | Simulation score | Current implemented four-component normalized score in [`SimulationScenario.cs`](src/Chronos.Algorithms/Simulation/SimulationScenario.cs) | Unsupported as written: assignment coefficients/measurement protocol are unspecified and this formula is not implemented |
| Complete technical report and results in repository README | This document and linked raw results/figures | README, [`assets/figures`](assets/figures), [`results`](results) | Full |

### 9. Conclusion

Chronos LIFELINE provides a modular, deterministic implementation of core graph and resource-planning methods, connects them in an event-driven simulation, and measures selected workloads with seeded experiments. Its strongest quantitative evidence is for routing on a generated geometric DAG. Pareto pruning, scheduling improvement, PULSE, and integrated rescue behavior have smaller fixture-level evidence and explicit limitations. The system is suitable for demonstrating algorithm design, constraints, data flow, and the trade-offs of bounded search; its current measurements should not be generalized beyond their documented workloads.

## Selected source and result index

- Routing: [`DijkstraRouter.cs`](src/Chronos.Algorithms/Routing/DijkstraRouter.cs), [`AStarRouter.cs`](src/Chronos.Algorithms/Routing/AStarRouter.cs), [`ConstrainedRouter.cs`](src/Chronos.Algorithms/Routing/ConstrainedRouter.cs).
- Forecasting and allocation: [`ResourceForecaster.cs`](src/Chronos.Algorithms/Forecasting/ResourceForecaster.cs), [`ResourceAllocator.cs`](src/Chronos.Algorithms/Allocation/ResourceAllocator.cs), [`MinCostFlowSolver.cs`](src/Chronos.Algorithms/Flow/MinCostFlowSolver.cs).
- Scheduling and simulation: [`MissionScheduler.cs`](src/Chronos.Algorithms/Scheduling/MissionScheduler.cs), [`SimulationEngine.cs`](src/Chronos.Algorithms/Simulation/SimulationEngine.cs), [`SimulationScenario.cs`](src/Chronos.Algorithms/Simulation/SimulationScenario.cs).
- Infrastructure and autonomous workflow: [`InfrastructurePlanner.cs`](src/Chronos.Algorithms/Infrastructure/InfrastructurePlanner.cs), [`AutonomousOperationsRunner.cs`](src/Chronos.Evaluation).
- Raw results: [`routing seed 42`](results/phase13-routing-small-seed-42.json), [`routing seed 43`](results/phase13-routing-small-seed-43.json), [`scheduling seed 42`](results/phase13-scheduling-small-seed-42.json), [`scheduling seed 43`](results/phase13-scheduling-small-seed-43.json), [`pruning`](results/phase13-pruning-small-seed-42.json), [`PULSE`](results/phase13-pulse-benchmark.json), [`integrated runs`](results/phase13-integrated-small-seeds-42-43.json).
