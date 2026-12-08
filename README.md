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

Joint fleet assignment, route choice and mission ordering create a combinatorial scheduling problem (vehicle-routing and job-shop variants are NP-hard in general). The implementation decomposes the task into bounded constrained route searches and deterministic greedy/local order search rather than attempting exhaustive joint optimization. Infrastructure selection is a 0/1 knapsack model, also NP-hard in general; its budget-indexed DP is pseudopolynomial in the discretized budget `U`, so explicit state and transition limits are part of the algorithm design.

### 2. Objective functions and calculations

#### Single-metric and weighted route objectives

Dijkstra and A* each minimize one selected nonnegative additive metric: distance, travel time, or fuel consumption. The constrained alternative search also computes a weighted route score across additive metrics. For a path `p`, that score is:

```text
score(p) = wD * distance(p)/sD
         + wT * travelHours(p)/sT
         + wF * fuel(p)/sF
         + wR * riskExposure(p)/sR
```

Weights and scales are supplied by the `RouteObjective`; the default mission-scheduling objective uses `(wD,wT,wF,wR)=(0,1,0.25,0.25)` and `(sD,sT,sF,sR)=(1,24,100,1)`. Reliability is handled as a hard feasibility threshold in constrained search rather than as an additive score term. The scalar routing implementations are [`DijkstraRouter.cs`](src/Chronos.Algorithms/Routing/DijkstraRouter.cs) and [`AStarRouter.cs`](src/Chronos.Algorithms/Routing/AStarRouter.cs), while [`ConstrainedRouter.cs`](src/Chronos.Algorithms/Routing/ConstrainedRouter.cs) performs bounded multi-label search using the weighted score and feasibility dimensions.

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

For one resource, let `f_e` be integer-quantum flow on an eligible directed route `e`, `x_v` be supply exported from location `v`, `r_v` be the quantity received, and `z_v` be modeled shortage. Let `S_v` be available surplus, `D_v` requested quantity, `C_e` route capacity, `R_v` receipt capacity after storage limits, `c_e` the integer transport cost, and `π_v` the shortage penalty. The reduced network represents:

```text
minimize    Σ_e c_e f_e + Σ_v π_v z_v
subject to  0 ≤ f_e ≤ C_e; 0 ≤ x_v ≤ S_v
            0 ≤ r_v ≤ R_v; 0 ≤ z_v ≤ D_v
            x_v + Σ_(e into v) f_e = r_v + Σ_(e out of v) f_e
            r_v + z_v = D_v
            f_e, x_v, r_v, z_v are integer quanta
```

In the implementation, `c_e` is the conservatively rounded per-quantum sum of distance ticks and configured risk-exposure ticks; routes with zero reliability are excluded, while positive reliability is not separately priced. Shortage penalties are also rounded to cost ticks. Thus the implemented objective includes transportation, configured route risk exposure, and shortage penalties, but no separate waste term from the assignment’s illustrative objective. The equations describe the compact single-resource flow model. Its solution is advisory: scheduling must still find spacecraft and a feasible mission plan, and only the later simulation physically deducts and delivers cargo.

#### Mission scheduling

The scheduler orders jobs deterministically by priority, deadline, importance, then ID. For each mission it checks inventory reservations, destination storage, ship capability, cargo and route capacities, fuel, reliability, deadline, and the ship's timeline. It considers bounded constrained-route alternatives and chooses by configured route score, arrival, and ship ID. The improved mode tries a bounded set of mission-order relocations and keeps a candidate when total utility improves, then assignment count, then deterministic tie-break criteria. Utility is `(priority + 1) * importance`. This is a heuristic with bounded local search, not a global optimizer. See [`MissionScheduler.cs`](src/Chronos.Algorithms/Scheduling/MissionScheduler.cs).

A broader scheduling model can be written with `y_ms ∈ {0,1}` indicating that ship `s` is assigned to mission `m`. A complete integer formulation would include route/path and departure-time variables as well as:

```text
Σ_s y_ms ≤ 1                                        for every mission m
cargo_m * y_ms ≤ cargoCapacity_s                   for every pair (m,s)
start_ms ≥ availableAt_s                            whenever y_ms = 1
requiredCapabilities_m ⊆ capabilities_s             whenever y_ms = 1
arrival_ms ≤ deadline_m                             whenever y_ms = 1
fuel(positioning_ms) + fuel(delivery_ms) ≤ currentFuel_s whenever y_ms = 1
Σ_(m from v, type q) cargo_m * Σ_s y_ms ≤ stock_(v,q)
Σ_(m to v, type q) cargo_m * Σ_s y_ms ≤ freeStorage_(v,q)
ship assignments have non-overlapping time and location-consistent legs
y_ms = 1 implies path_ms uses directed, available routes; cargo_m ≤ capacity_e for every used route e
y_ms = 1 implies shipReliability_s * Π_(e in positioning_ms ∪ delivery_ms) routeReliability_e ≥ minimumReliability_m
```

The implementation does not solve this mixed-integer model. It greedily chooses at most one assignment while visiting each mission in a candidate order, updates each ship’s location, availability time and remaining fuel, and reserves source stock and destination storage for the current schedule. The constrained route search enforces directed connectivity, current route availability, per-route cargo capacity, fuel, deadline and minimum path reliability. Missions are not duplicated within a constructed schedule. Multiple ships are not jointly reserved against a shared route’s aggregate traffic capacity over overlapping time intervals; the route capacity check is per mission. Therefore the returned assignments are checked feasible under the implemented model, while completeness and optimality are not guaranteed.

#### Infrastructure selection

Infrastructure value is an additive policy score: projected resource production benefit over the post-construction horizon plus weighted population, technology and strategic-value terms. A 0/1 dynamic program selects projects under a discretized budget. Costs are rounded up to cost quanta and the budget is rounded down, so the discretization does not exceed the stated budget. The result is a recommendation; the simulation does not construct the selected projects. A greedy benefit/cost baseline is also available. See [`InfrastructurePlanner.cs`](src/Chronos.Algorithms/Infrastructure/InfrastructurePlanner.cs).

For `n` eligible projects, let `x_i ∈ {0,1}` indicate selection, `b_i` be the modeled benefit, `c_i` the actual construction cost, `q` the budget quantum, and `B` the available budget. The implemented discretized 0/1 model is:

```text
maximize    Σ_i b_i x_i
subject to  Σ_i ceil(c_i / q) x_i ≤ floor(B / q)
            x_i ∈ {0,1}
```

The benefit used in this model is `b_i = Σ_r (Δproduction_ir * remainingHours_i * productionWeight_r) + populationImpact_i * populationWeight + technologyImpact_i * technologyWeight + strategicValue_i * strategicWeight`, where `r` ranges over resource types and `remainingHours_i = max(0, planningHorizon - constructionTime_i)`.

Because each selected cost is rounded upward and the total budget downward, every accepted discretized plan remains within the actual credit budget. This can exclude combinations that would fit before rounding; it cannot authorize spending above the stated budget. The DP is exact only for its additive benefit values and quantized costs, not for interactions among projects or the full civilization objective.

#### Simulation score

The implemented score is a normalized quality index, not the assignment’s possible competition expression `αQ − βT − γM − δR`. Let `P_surv`, `R_sec`, `M_complete`, and `L_reliab` be population survival, resource security, mission completion, and completed-mission reliability. The source defaults are configurable weights `wP=0.30`, `wR=0.30`, `wM=0.30`, and `wL=0.10` (the constructor normalizes non-unit sums):

```text
index = 100 * clamp(wP*P_surv + wR*R_sec
                  + wM*M_complete + wL*L_reliab, 0, 1)
```

Survival is final divided by initial population, clamped to `[0,1]` (one if initial population is zero). Resource security is the mean across inventories of stock divided by storage capacity, clamped to `[0,1]`; unavailable or zero-capacity inventory contributes zero (one if no inventories exist). Mission completion is completed utility divided by total utility, where mission utility is `(priority+1)*importance`; if total utility is zero it falls back to completion fraction, and a scenario with no missions receives one. Reliability is the mean reliability of completed missions; it is zero if there are missions but none complete, and one if there are no missions. These are the exact component definitions in [`SimulationEngine.cs`](src/Chronos.Algorithms/Simulation/SimulationEngine.cs), with default weights in [`SimulationScenario.cs`](src/Chronos.Algorithms/Simulation/SimulationScenario.cs). The index has no direct runtime, memory, fuel, risk, construction, waste, growth, territory or shortage penalty. It is not the competition score: the assignment says exact coefficients and evaluation procedure may be supplied later. No coefficients are invented here.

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
  initialize bestBenefit[b] = 0 and bestPath[b] = null for every b in [0, budgetUnits]
  # Each state is the best benefit achievable using at most b budget units.
  for option i:
    for capacity b descending from budgetUnits to cost(i):
      candidate = bestBenefit[b-cost(i)] + benefit(i)
      if candidate > bestBenefit[b]:
        bestBenefit[b] = candidate
        bestPath[b] = PathNode(bestPath[b-cost(i)], i)
  follow Previous from bestPath[budgetUnits] to recover selected options
  return recommendations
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

### Correctness Arguments and Invariants

These arguments state the conditions under which each implemented method is correct. They complement, but are not replaced by, the automated tests linked below.

- **Dijkstra.** Route costs for the selected metric are nonnegative. When a current minimum queue label for vertex `u` is removed, its label is the shortest distance from the source: if a shorter path existed, its first unsettled vertex would have a predecessor already settled at a no-greater distance, and relaxing that edge would have inserted a no-greater queue key. Thus `u` cannot be improved after settlement. Lazy duplicate entries are discarded by comparing the popped key to the current label; the destination is returned only when its current minimum label is popped. See [`DijkstraTests.cs`](tests/Chronos.Tests/DijkstraTests.cs) and [`DijkstraOracleTests.cs`](tests/Chronos.Tests/DijkstraOracleTests.cs).
- **A*.** For the geometric heuristic, `h(target)=0` and every currently available directed edge `(u,v)` is checked for `h(u) ≤ w(u,v)+h(v)`. This consistency condition implies admissibility for nonnegative costs. Ordering by `g+h` and returning the target when its current best entry is popped therefore returns a shortest path. If any edge or geometry invalidates the condition, the implementation uses `h=0`, which is consistent and reduces to Dijkstra’s priority ordering. Non-distance objectives use zero heuristic. See [`AStarTests.cs`](tests/Chronos.Tests/AStarTests.cs).
- **Minimum-cost flow.** Each augmentation adds the same bottleneck amount to forward-path flow and subtracts it from reverse residual capacity, preserving node flow conservation and all capacity bounds. A reverse residual edge records the ability to cancel a previous choice. Initial arc costs are nonnegative; after each shortest path, the potential update preserves nonnegative reduced costs on reachable residual edges. Dijkstra therefore finds a minimum reduced-cost augmenting path at each step. Under the finite integer-capacity, nonnegative-cost assumptions, successive shortest augmenting paths produce a minimum-cost flow for the amount sent. If the augmentation cap is reached, the result explicitly reports a limit instead of asserting that the requested amount was sent. See [`MinCostFlowTests.cs`](tests/Chronos.Tests/MinCostFlowTests.cs), [`MinCostFlowOracleTests.cs`](tests/Chronos.Tests/MinCostFlowOracleTests.cs), and [`ResourceAllocationOracleTests.cs`](tests/Chronos.Tests/ResourceAllocationOracleTests.cs).
- **Infrastructure DP.** After processing the first `i` eligible projects, state `dp[b]` stores the greatest benefit found using at most `b` discretized budget units. Iterating capacities downward ensures a project contributes at most once. The recurrence compares excluding project `i` with adding its benefit to the state at `b-cost_i`; following stored predecessor nodes reconstructs that selected set. Hence the result maximizes the additive benefit among feasible subsets in the discretized model. It does not prove optimality for unmodeled project interactions or non-quantized costs. See [`InfrastructurePlannerTests.cs`](tests/Chronos.Tests/InfrastructurePlannerTests.cs).
- **Mission scheduling.** During one build, every active mission is visited once and can receive at most one assignment. A selected ship’s location, availability time and fuel are advanced along its accepted positioning and delivery legs. Before assignment, reserved source stock and destination storage are checked and then updated, so later missions cannot reuse that reserved quantity. Each route alternative has already passed directed route, availability, per-route capacity, fuel, deadline and reliability checks. These invariants support feasibility under the scheduler’s modeled constraints; ordering and bounded relocation do not establish an optimal schedule. Shared temporal route-capacity reservations are not modeled. See [`MissionSchedulerTests.cs`](tests/Chronos.Tests/MissionSchedulerTests.cs).
- **PULSE.** Preserving an assignment is justified only when the trigger’s modeled dependencies are indexed, the affected dependency closure finishes within its caps, and no active mission is new, changed or previously unscheduled. The dependency index connects scheduled work through route, ship, location and inventory keys; closure expansion includes shared ship and inventory dependencies. PULSE then validates the entire merged plan, including route metrics and availability, ship timelines, fuel, cargo, deadlines, reliability, stock and storage. Any unsupported/new work, cap breach or failed validation invokes full improved scheduling. A valid local repair is feasible under these checks, but it is neither complete nor globally optimal. See [`PulseReplanner.cs`](src/Chronos.Pulse/Pulse/PulseReplanner.cs) and [`PulseReplannerTests.cs`](tests/Chronos.Tests/PulseReplannerTests.cs).
- **Simulation.** Queue entries are processed by `(time, kind, ID)`, providing deterministic chronology and tie order. Dispatch rechecks current mission, source stock, destination storage and fuel; only then does it deduct cargo and place the shipment in the in-flight map. Arrival removes that shipment and adds its cargo once if the destination remains valid and has capacity. In-flight reservations reduce usable inventory storage during time advancement; shortage reassessment treats assigned-plan deliveries and in-flight deliveries as commitments, with in-flight missions in a separate state so they are not counted twice. A generation number invalidates stale dispatch records after replanning. Reliability is reported but not sampled as a stochastic failure. See [`SimulationEngineTests.cs`](tests/Chronos.Tests/SimulationEngineTests.cs), [`SimulationStrategyTests.cs`](tests/Chronos.Tests/SimulationStrategyTests.cs), and [`EventShortageReassessmentTests.cs`](tests/Chronos.Tests/EventShortageReassessmentTests.cs).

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

The repair preserves unaffected assignments only when the event dependencies are represented, active missions match the prior plan, and the bounded dependency closure completes. It validates the whole merged assignment set and falls back to full improved scheduling for new, changed or previously unscheduled missions, cap exhaustion, or any validation failure. In integrated simulation, a PULSE result that leaves a formerly assigned mission unscheduled also triggers full fallback. Shortage reassessment is a separate post-event policy for resource changes and colony discoveries. It reforecasts current inventories, accounts for assigned and in-transit deliveries, proposes supply missions, and submits them to scheduling. See [`PulseReplanner.cs`](src/Chronos.Pulse/Pulse/PulseReplanner.cs) and [`EventShortageReassessmentPolicy.cs`](src/Chronos.Evaluation/Planning/EventShortageReassessmentPolicy.cs).

### 5. Complexity and resource bounds

Use `V` for locations and `E` for routes; `K` for the per-location Pareto-label cap; `G` for generated route labels; `B` for total outgoing-edge entries examined across expanded labels; `P` for returned paths and `L` for maximum path length. A constrained-search call also has configured generated-label and expansion caps (defaults 100,000 and 50,000). For flow, `N` and `m_f` are compact network vertices and original arcs, and `F` is augmentations performed (capped by the configured maximum). For scheduling, `J` is missions, `S` ships, `R` is maximum returned routes per constrained query, `T` is order-relocation attempts, `C_route` is the cost of one configured bounded constrained-route query, and `C_sched(j,s)` is the cost of a full scheduler call for `j` missions and `s` ships. For infrastructure, `n` is eligible projects, `U` is discretized budget units, and `P_dp` is retained reconstruction path nodes. For simulation, `Q` is the total number of priority-queue records enqueued (including stale dispatch records), `D` dynamic events, `I` inventories, `F_max` the maximum in-flight shipments, `R_p` scheduler replans, and `C_plan` the cost of the chosen replanning strategy call. For reassessment, `H` is its configured trigger cap, `Z` resource types, and `C_reassess` the complete cost of processing one trigger. For PULSE, `A_p` is previous assignments, `D_p` dependency memberships, `a` affected assignments, and `L_p` total route IDs across paths examined by validation.

The table gives structural bounds using a binary-heap comparison model and expected `O(1)` integer-key dictionary operations. That dictionary assumption is an implementation lookup model; it is not an average-case result over randomly sampled graphs. No representative input distribution is defined, so an average-case algorithmic complexity is not established. The experiments below are practical measurements for disclosed deterministic workloads, not average-case proofs.

| Component | Best-case time | Average-case evidence | Worst-case time | Auxiliary space | Qualification |
|---|---|---|---|---|---|
| Graph representation | `O(1)` expected lookup/update for an existing ID; appending a new adjacency entry is amortized `O(1)` after validation | Not established over a graph distribution | Dictionary collision behavior can degrade lookup; graph construction is `O(V+E)` under expected lookup | `O(V+E)` | Sparse stable IDs; parallel directed routes. Graph and entity storage is excluded from the algorithm rows unless cloned. |
| Dijkstra | `O(1)` when source equals destination, under expected lookups | Not established; topology-dependent | `O(V + E log(E+1))` | `O(V+E)` | Lazy heap can contain `O(E)` entries; each stale entry is discarded. Nonnegative selected edge costs. |
| A* | `O(V+E)` for a distance query because the geometric heuristic is validated across graph vertices and routes, even if the path search then stops immediately; zero-heuristic objectives can be `O(1)` for source=destination | Not established; topology and heuristic-dependent | `O(V+E log(E+1))`, including validation | `O(V+E)` | Consistent heuristic or zero fallback; consistent A* has Dijkstra-like worst-case search. |
| Constrained Pareto routing | `O(1)` for an immediately invalid request with no geometric validation | Not established; depends on feasible frontier width and graph | `O(V+E + B*K + G log(G+1) + K² + P*L)` under expected dictionary operations | `O(V+G + P*L)` including returned paths | `B` reflects repeated adjacency scans for multiple labels. Caps bound search but may truncate and lose feasible alternatives. Uncapped Pareto frontiers can grow exponentially. |
| Constant-rate forecast | `Θ(1)` per inventory | `Θ(1)` per inventory | `Θ(1)` per inventory | `O(1)` per inventory | Arithmetic count is constant; no stochastic projection. |
| Successive shortest augmenting path | `O(N+m_f)` setup when requested flow is zero | Not established; network and capacities determine augmentations | `O(N+m_f + F*(N + m_f log(m_f+1)))` | `O(N+m_f)` | Each search scans residual edges with a lazy heap; reverse edges are included in the constant factor. Costs/capacities are integer and initial costs nonnegative. `F` is capped. |
| Mission scheduler | `O(S log(S+1) + J log(J+1))` for input validation/order when route searches immediately return no work | Not established; candidate routes and mission interactions dominate | Coarse `O((T+2) * J*S*(R+1)*C_route + (T+2)*(J log(J+1)+S log(S+1)))` | `O(S+J+V+G)` plus returned paths | At most two initial builds plus `T` relocation-candidate builds; each ship/mission pair considers up to one positioning query and `R` delivery queries. `C_route` includes route-search caps. This is a conservative high-level bound, not a measured average. |
| Infrastructure 0/1 DP | `O(n log(n+1)+U)` including sorting, benefit preparation and state-array initialization; no eligible options attain this bound | Not established; cost distribution determines the number of DP transitions | `O(n log(n+1)+nU)` | `O(n+U+P_dp)` | Transition estimate, budget-unit and reconstruction-node caps reject excess work. Exact only on the discretized additive model. |
| Chronological simulation | `O(V+E+I+J+C_plan)` with no queued records, including graph clone and initial plan | Not established; depends on event, dispatch and replan sequence | `O(V+E+I+J + Q log(Q+1) + Q*(V+I+F_max) + R_p*(C_plan+S+J log(J+1)+D))` | `O(V+E+I+J+S+Q+F_max)` | Inventory state is advanced by scanning modeled locations/inventories between queue records. `D` accounts for the current linear event-ID lookup at each event-triggered replan; `C_plan` covers the selected scheduler/PULSE strategy call. Simulation has no global runtime cap. |
| Event shortage reassessment | No reassessment work if no eligible event occurs; a trigger can return in `O(1)` when horizon, mission allowance or fleet is empty | Not established; depends on locations, resources, routes, commitments and generated proposals | `O(H*C_reassess)` | `O(V+E+I+J+S)` per trigger, plus flow/schedule workspaces | `C_reassess` includes repeated inventory/commitment scans, one allocation-network build and flow solve per resource, flow decomposition, and a capped scheduling preview. Trigger and generated-mission caps bound frequency/output, but no tighter end-to-end bound is asserted. |
| PULSE repair | No previous plan takes the full scheduler fallback; otherwise work includes the graph snapshot/validation setup | Not established; dependency overlap determines closure size | `O(V+E+J + A_p log(A_p+1) + D_p log(A_p+1) + L_p + C_sched(a,S))`; fallback uses `C_sched(J,S)` instead | `O(V+E+A_p+D_p+J+S)` | Index sorting and ordered closure traversal are included. Affected/expansion caps force global fallback; validation examines merged work. `C_sched` uses the scheduler bound above. |

The `log` factors describe binary-heap operations. The lazy priority queues in Dijkstra, A*, and flow can contain multiple entries per vertex; the routing bounds account for up to edge/label-generated entries, rather than assuming a decrease-key heap. Expected dictionary lookup cost can inflate to linear under pathological hash collisions; the structural table does not disguise that as an average-case algorithm guarantee. End-to-end autonomous planning composes forecasting, allocation, scheduling, simulation, and infrastructure planning; it inherits the costs of each invoked stage and does not have one separately measured asymptotic bound. Work caps can cause rejection, fallback or incomplete search rather than an optimal solution.

### 6. Experimental evaluation

#### Method and reproducibility

The checked-in JSON under [`results/`](results/) is the measurement source of truth. Benchmark records include tier, seeds, warmups, repetitions, runtime, managed allocations and algorithm counters. Measurements are deterministic seeded workloads and describe those workloads only; they are not confidence intervals or general guarantees. Process peak working set was unavailable: `Process.PeakWorkingSet64` returned no usable value, and a macOS `/usr/bin/time -l` attempt failed before reporting maximum resident size (`sysctl kern.clockrate: Operation not permitted`). Managed allocated bytes are not peak memory.

Phase 13 routing files use .NET 10.0.12 on macOS 26.6.2, 100 locations, 500 routes and 50 missions, two warmups and five repetitions per seed. Scheduling uses one warmup, five repetitions, two seeds and four order-relocation attempts. Pruning uses one warmup and five repetitions on seed 42. Integrated simulation uses one warmup and three repetitions for each combination of seeds 42/43 and travel multipliers 1/1.5. PULSE standalone comparison uses two warmups and five repetitions on a small fixture. Phase 14 scheduling and controlled PULSE results were generated with .NET 10.0.12 on macOS 26.6.2 ARM64, seeds 42 and 43, one warmup and three measured repetitions; the CPU model and installed RAM were unavailable. Their JSON records platform architecture and runtime. Older four-tier routing figures below come from the archived Phase 10 report, generated with .NET SDK 10.0.401/runtime 10.0.12 on macOS 26.6.2 ARM64, seed 42, two warmups and seven repetitions; CPU model was unavailable. Each tier’s generated dataset also contains the mission count shown in the table, although the benchmark measures a route query rather than processing those missions. Its generator uses a forward DAG with a guaranteed chain and random shortcuts, with edge distance lower-bounding Euclidean displacement. The query is location 1 to the last location using distance cost; Dijkstra and A* returned equal cost in all tiers. See the [archived Phase 10 evaluation](https://github.com/DiellzaJ/chronos-lifeline/blob/c2bcfc062de2e985444e517709ead00ef78ecd2c/docs/phase-10-evaluation.md).

#### Routing scalability (archived four-tier measurements)

| Tier | Locations / routes / missions | Dijkstra median (ms) | A* median (ms) |
|---|---:|---:|---:|
| Small | 100 / 500 / 50 | 0.142 | 0.097 |
| Medium | 1,000 / 10,000 / 500 | 2.539 | 1.435 |
| Large | 10,000 / 100,000 / 5,000 | 38.522 | 6.412 |
| Extreme | 100,000 / 1,000,000 / 50,000 | 209.343 | 20.333 |

| Tier | Managed allocated bytes (Dijkstra / A*) | Settled nodes (Dijkstra / A*) | Examined edges (Dijkstra / A*) |
|---|---:|---:|---:|
| Small | 27,480 / 16,416 | 100 / 11 | 500 / 42 |
| Medium | 310,064 / 244,248 | 1,000 / 174 | 10,000 / 1,751 |
| Large | 2,797,952 / 1,076,520 | 10,000 / 80 | 100,000 / 770 |
| Extreme | 31,450,944 / 9,655,552 | 100,000 / 1,218 | 1,000,000 / 12,170 |

![Routing median time across the archived four-tier generated workload](assets/figures/routing-scalability.svg)

*Figure 1. Archived Phase 10 median runtime. Coordinates use log10 location and log10 milliseconds; exact values are listed in the table and archival report.*

These measurements show a substantial reduction in explored work for this geometric DAG workload. They do not establish that A* is faster on arbitrary graphs. On the archived equal-bound adversarial case (100 locations, 500 routes), both settled 100 vertices and examined 500 edges; Dijkstra took 0.095 ms / 24,440 allocated bytes and A* took 0.189 ms / 36,064 bytes because heuristic validation added work without reducing search.

The current small-tier Phase 13 seeds independently produced equal costs. For seed 42, Dijkstra took median 0.1435 ms, allocated 27,480 bytes and settled 100 vertices / examined 500 edges; A* took 0.1041 ms, allocated 16,416 bytes and settled 11 / examined 42. For seed 43 the corresponding medians were 0.1452 ms, 27,536 bytes, 100 / 500 and 0.1320 ms, 23,480 bytes, 32 / 156. Raw files: [`phase13-routing-small-seed-42.json`](results/phase13-routing-small-seed-42.json), [`phase13-routing-small-seed-43.json`](results/phase13-routing-small-seed-43.json).

#### Scheduling quality and runtime

| Seed | Method | Median runtime ms | Median managed bytes | Utility | Assigned | Route score |
|---|---|---:|---:|---:|---:|---:|
| 42 | First feasible | 25.6245 | 7,278,936 | 3,202 | 11 | 20.116969 |
| 42 | Bounded improvement | 113.5902 | 50,568,704 | 3,268 | 12 | 20.388018 |
| 43 | First feasible | 28.6350 | 8,783,816 | 5,158 | 12 | 31.878686 |
| 43 | Bounded improvement | 49.3430 | 70,781,328 | 5,374 | 12 | 31.327444 |

![Scheduling runtime and utility for two generated seeds](assets/figures/scheduling-runtime-quality.svg)

*Figure 2. Bars use the left runtime axis; utility markers use the right axis. Runtime labels are rounded to two decimals; plotted positions use the raw medians in the table.*

The bounded improvement raised reported utility on both seeds, while runtime and allocation costs varied by seed. These are heuristic outcomes on two small generated cases, not proof of optimality or a stable speed/quality tradeoff. Raw files: [`phase13-scheduling-small-seed-42.json`](results/phase13-scheduling-small-seed-42.json), [`phase13-scheduling-small-seed-43.json`](results/phase13-scheduling-small-seed-43.json).

#### Mission scheduling scalability check

The Phase 14 rerun used the same generated Small tier (100 locations, 500 routes, 50 missions, 10 ships), one warmup, three measured repetitions and four order-relocation attempts. Each raw record reports the requested mission count, actual assignments, mission-accounting validation, runtime range, managed allocation, runtime and OS. Across seeds 42 and 43, first-feasible assigned 11 and 12 missions; bounded improvement assigned 12 on both. The bounded method had higher utility in both cases and also higher runtime and managed allocation. These results reproduce the Phase 13 workload size with a validation flag; they do not establish performance growth with mission count.

| Seed | Method | Median ms (min–max) | Median managed bytes | Utility | Assigned / requested | Route score | Accounting valid |
|---:|---|---:|---:|---:|---:|---:|:---:|
| 42 | First feasible | 25.4537 (25.1430–28.5515) | 7,278,936 | 3,202 | 11 / 50 | 20.116969 | Yes |
| 42 | Bounded improvement | 175.3942 (74.9378–192.6313) | 50,566,400 | 3,268 | 12 / 50 | 20.388018 | Yes |
| 43 | First feasible | 28.1688 (27.7905–28.6952) | 8,783,816 | 5,158 | 12 / 50 | 31.878686 | Yes |
| 43 | Bounded improvement | 189.0146 (47.2218–230.1564) | 70,779,656 | 5,374 | 12 / 50 | 31.327444 | Yes |

Commands:

```sh
dotnet run -c Release --no-build --project src/Chronos.Cli -- schedule-benchmark small 3 42 4
dotnet run -c Release --no-build --project src/Chronos.Cli -- schedule-benchmark small 3 43 4
```

A Medium tier run (1,000 locations, 10,000 routes, 500 missions, seed 42, four improvement attempts) was manually stopped after 60 seconds before a complete measurement was emitted. Its status and the absence of metrics are recorded in [`phase14-scheduling-medium-seed-42-timeout.json`](results/phase14-scheduling-medium-seed-42-timeout.json). Large and Extreme scheduling runs were not attempted; the scheduling benchmark runner and CLI now reject workloads above 500 missions before running scheduling, based on the observed Medium-tier timeout. Raw completed Small-tier runs: [`phase14-scheduling-small-seed-42.json`](results/phase14-scheduling-small-seed-42.json), [`phase14-scheduling-small-seed-43.json`](results/phase14-scheduling-small-seed-43.json).

#### Pareto pruning ablation

| Dominance pruning | Median runtime ms | Median managed bytes | Generated labels | Expanded labels | Feasible results | Truncated | Best score |
|---|---:|---:|---:|---:|---:|---|---:|
| Enabled | 0.7031 | 107,728 | 368 | 353 | 3 | Yes | 105.030279 |
| Disabled | 1.7593 | 863,664 | 6,958 | 1,373 | 3 | Yes | 105.030279 |

![Constrained-route pruning ablation](assets/figures/pruning-ablation.svg)

*Figure 3. Each panel has an independent linear scale; values above bars are median milliseconds, thousands of managed bytes, and generated labels, respectively.*

On this one workload, dominance pruning reduced generated labels and managed allocation, with the same best score among returned results. Both searches were truncated, so this does not demonstrate complete-frontier equivalence. Raw file: [`phase13-pruning-small-seed-42.json`](results/phase13-pruning-small-seed-42.json).

#### Reactive versus forecast-driven rescue

The integrated experiment uses a small 100-location / 500-route / 50-mission generated scenario, with Food inventory changes at locations 1 and 2, a route closure at hour 0.01, one budget-100 infrastructure option and a 24-hour horizon. For each mode, the table reports the median across four already-computed row medians (two seeds by two deterministic travel multipliers); each row median is based on three repetitions. This is a median of row medians, not a pooled median over the twelve individual timings. The comparison uses the global baseline strategy. Benchmark JSON stores the aggregate quality index but not its four component values per run; component definitions and weights are reported from source, while component-level benchmark data are unavailable.

| Mode | Median runtime ms | Median managed bytes | Predicted shortages | Proposed / scheduled / completed supply missions | Ending shortages | Quality index |
|---|---:|---:|---:|---:|---:|---:|
| Reactive | 0.3119 | 314,328 | 0 | 0 / 0 / 0 | 12 | 84.8500 |
| Forecast-driven | 0.6494 | 625,340 | 1 | 1 / 1 / 1 | 0 | 83.7624 |

![Reactive and forecast-driven integrated outcome](assets/figures/reactive-proactive.svg)

*Figure 4. Shortages and completed rescue missions are plotted on separate panel scales; the quality-index values are printed below the panels.*

The forecast-driven run completed the proposed rescue and eliminated the modeled shortages in this fixture, at higher median runtime and managed allocation. Its quality index was lower. This is consistent with the implemented score: there is no direct shortage penalty, so a shortage reduction does not mathematically guarantee a higher composite index. The experiment is small and deterministic, and does not establish a general advantage for either mode. In the separate `PulseWithFallback` strategy data, all eight scenario rows report one fallback and zero localized repairs; standalone PULSE measurements are separate. Raw file: [`phase13-integrated-small-seeds-42-43.json`](results/phase13-integrated-small-seeds-42-43.json).

#### Standalone PULSE fixture

On the checked-in small PULSE comparison fixture, first-feasible scheduling had median 0.0113 ms / 12,528 managed bytes; full improved scheduling 0.0476 ms / 59,856 bytes; and PULSE 0.0216 ms / 24,504 bytes. Each returned utility 14, two assignments and route score 0.163333. PULSE localized a one-mission repair, preserving one unaffected assignment. This fixture demonstrates the intended control flow, not a general speedup claim. Raw file: [`phase13-pulse-benchmark.json`](results/phase13-pulse-benchmark.json).

#### Controlled PULSE scalability and event impact

The new controlled workload contains 100 requested and 100 initially assigned missions, 100 spacecraft, 202 locations, and 182 directed routes. Each mission has distinct ship and inventory dependencies; affected missions share one route and have an active parallel backup. The benchmark runs one warmup and three measured comparisons for each deterministic seed (42 and 43). Every comparison uses the same post-event graph for Full Improved and PULSE; the event blocks a real route used by the prior plan. Direct route impacts and dependency closures were 1 and 1 missions (localized), 10 and 10 (moderate), and 80 and 80 (broad). PULSE localized the first two cases and exceeded its configured 25-mission affected-set cap in the broad case, invoking global fallback on all three measured repetitions.

| Seed | Event case | Full median ms / managed bytes | PULSE median ms / managed bytes | Preserved / repaired | Utility (full / PULSE) | Assigned missions / route score (full / PULSE) | PULSE behavior |
|---:|---|---:|---:|---:|---:|---|---|
| 42 | Localized (1%) | 5.7035 / 9,168,808 | 0.2472 / 327,856 | 99 / 1 | 1,341 / 1,341 | 100 / 100; 4.2917 / 4.2917 | Localized, 3/3 runs |
| 42 | Moderate (10%) | 7.7227 / 10,628,136 | 0.5590 / 640,560 | 90 / 10 | 1,341 / 1,341 | 100 / 100; 5.4167 / 5.4167 | Localized, 3/3 runs |
| 42 | Broad (80%) | 19.1568 / 89,078,272 | 20.1497 / 89,358,568 | 20 / 80 | 1,341 / 1,341 | 100 / 100; 14.1667 / 14.1667 | Global fallback, 3/3 runs |
| 43 | Localized (1%) | 5.8677 / 9,176,320 | 0.2582 / 327,856 | 99 / 1 | 1,350 / 1,350 | 100 / 100; 4.2917 / 4.2917 | Localized, 3/3 runs |
| 43 | Moderate (10%) | 8.0981 / 10,657,008 | 0.6037 / 650,080 | 90 / 10 | 1,350 / 1,350 | 100 / 100; 5.4167 / 5.4167 | Localized, 3/3 runs |
| 43 | Broad (80%) | 16.3984 / 82,350,768 | 17.6831 / 82,631,064 | 20 / 80 | 1,350 / 1,350 | 100 / 100; 14.1667 / 14.1667 | Global fallback, 3/3 runs |

The new reproducible command is `dotnet run -c Release --project src/Chronos.Cli -- pulse-scalability-benchmark 100 3 42 120 --json results/pulse-scalability-controlled-100-seed-42.json` (replace seed with 43 for the second file). Here `120` is a soft per-case seconds threshold checked between complete synchronous comparisons; there is no built-in hard algorithm interruption.

![PULSE runtime and managed allocations across controlled event sizes](assets/figures/pulse-scalability.svg)

*Figure 5. Log-scale grouped bars show Full Improved and PULSE results for each seed and event impact. Managed allocations are shown in MiB and are not peak memory.*

Both localized cases preserved every unaffected assignment, repaired each affected mission, retained all 100 assignments and matched full replanning on utility and route score. The localized/mode speed differences are specific to this sparse-dependency fixture; they are not estimates for arbitrary route, resource or ship disruptions. The broad case is reported as fallback, not as localized performance: its time was similar to Full Improved (slightly lower in seed 42 and higher in seed 43), with slightly higher managed allocation and unchanged quality. The two-seed sample is too small to infer a general advantage. Raw JSON: [`pulse-scalability-controlled-100-seed-42.json`](results/pulse-scalability-controlled-100-seed-42.json), [`pulse-scalability-controlled-100-seed-43.json`](results/pulse-scalability-controlled-100-seed-43.json). The benchmark has an explicit maximum of 500 missions and a soft timeout checked between synchronous comparisons; it does not forcibly interrupt a long-running algorithm call.

### 7. Correctness evidence and limits

The automated .NET suite covers domain validation and edge cases, graph direction and mutation, routing against small reference cases, allocation conservation, scheduling constraints, event ordering, cargo lifecycle, PULSE validation and fallback, scenario serialization round trips, and integrated orchestration. JavaScript tests cover graph layout behavior. The tests establish behavior for their fixtures; they do not prove performance on arbitrary galaxy structures.

The current visual graph projection caps rendering at 300 locations and 1,500 routes for browser responsiveness. The algorithms operate on the scenario graph, not only the visible projection. Constrained routing, scheduler improvement, PULSE repair, event reassessment, and dynamic simulation all have configured bounds or supported-case limits that can omit possibilities. The simulator uses deterministic travel, does not sample reliability failures, and currently does not dispatch plans requiring a separate ship-positioning leg. Shortage reassessment runs only after resource-change and colony-discovery events and has explicit trigger and generated-mission caps. Infrastructure output remains advisory.

Further limitations include deterministic constant-rate forecasting, fixed integer discretization in allocation and infrastructure selection, policy-based urgency and benefit weights, a composite score that lacks direct shortage/runtime/memory penalties, and no captured peak working-set measurements. The larger routing experiment is a generated geometric DAG rather than a representative arbitrary dynamic graph; whole-system experiments are small tier only. No result here establishes general optimality, practical galaxy-wide simulation speed, or real-world survival prediction.

### 8. Assignment coverage

This checklist maps requirements from the [original assignment specification](https://github.com/DiellzaJ/chronos-lifeline/blob/c2bcfc062de2e985444e517709ead00ef78ecd2c/docs/assignment-spec.txt) to current code and evidence. **Full** means a working implementation and supporting tests/evaluation were found for the modeled requirement. **Partial** marks a material scope or measurement limitation. **Unsupported** marks an unimplemented or unsubstantiated requirement.

| Requirement | README section | Supporting implementation / evidence | Status |
|---|---|---|---|
| Dynamic galaxy graph and civilization entities | Problem model; System map | [`GalaxyGraph.cs`](src/Chronos.Core/Graph/GalaxyGraph.cs), domain models in [`Chronos.Core`](src/Chronos.Core) | Full |
| Route selection with multiple criteria and constraints | Objectives; Algorithms | [`Routing`](src/Chronos.Algorithms/Routing), route tests in [`Chronos.Tests`](tests/Chronos.Tests) | Full |
| At least three algorithmic approaches | Algorithms; Complexity | Routing, min-cost flow, DP, bounded Pareto search, scheduling heuristics | Full |
| Resource shortage forecasting and allocation | Objective functions; Experiments | [`Forecasting`](src/Chronos.Algorithms/Forecasting), [`Allocation`](src/Chronos.Algorithms/Allocation), conservation tests | Full |
| Predict shortages and proactively plan supply | Forecast; Autonomous workflow | [`AutonomousOperationsService.cs`](src/Chronos.Evaluation/Planning/AutonomousOperationsService.cs), [`EventShortageReassessmentPolicy.cs`](src/Chronos.Evaluation/Planning/EventShortageReassessmentPolicy.cs), integrated rescue results | Partial: deterministic proactive proposals and a small rescue fixture exist; broad prevention/scalability evidence is not available |
| Mission/spacecraft scheduling with hard constraints | Objective functions; Correctness evidence | [`Scheduling`](src/Chronos.Algorithms/Scheduling), scheduler constraint tests | Full |
| Infrastructure optimization under budget | Objective functions; Complexity | [`Infrastructure`](src/Chronos.Algorithms/Infrastructure), DP and greedy comparison | Full for the implemented additive discretized model |
| Dynamic events and replanning | PULSE; Simulation | [`Simulation`](src/Chronos.Algorithms/Simulation), [`Chronos.Pulse`](src/Chronos.Pulse), event integration tests | Full for modeled event types and bounded replanning |
| Original/significantly modified contribution | PULSE | Dependency closure, regret proxy, localized repair, validation and fallback; small fixture in [`phase13-pulse-benchmark.json`](results/phase13-pulse-benchmark.json) | Partial: integration contribution; no claim of a new general optimization algorithm |
| Advanced algorithm/meta-optimization layer | Strategy recommendation | [`AdaptiveStrategySelector.cs`](src/Chronos.Evaluation/Selection/AdaptiveStrategySelector.cs) | Partial: deterministic rules recommend routing/scheduling methods from size, urgency, uncertainty and work budget; the recommendations are not an online optimizer or fully autonomous hybrid controller |
| Formal model, correctness, pseudocode, complexity analysis | Sections 1–5 | This README and corresponding source/tests | Full for implemented methods; heuristic guarantees stated explicitly |
| Experiments on increasing dataset sizes | Routing scalability | Archived four-tier route benchmark and Phase 13 small-tier raw results | Partial: routing has four tiers; integrated scheduling/simulation have only small-tier results |
| Search-space reduction evaluation | Pareto pruning ablation | [`phase13-pruning-small-seed-42.json`](results/phase13-pruning-small-seed-42.json) | Partial: single seed, both modes truncated |
| Worst-case behavior and failure cases | Complexity; Routing scalability | Lazy-heap bounds, constrained-search truncation, archived equal-bound A* case | Partial: adversarial route case measured; subsystem-wide worst-case experiments were not run |
| Runtime and memory/performance statistics | Experimental evaluation | Raw benchmark JSON in [`results`](results); managed allocation measured | Partial: peak process memory unavailable; no machine CPU model in archived run |
| Uncertainty in routes and travel | Constrained routing; Simulation | Reliability thresholds in [`ConstrainedRouter.cs`](src/Chronos.Algorithms/Routing/ConstrainedRouter.cs); deterministic stress scenarios in [`TravelTimeStressScenario.cs`](src/Chronos.Evaluation/Scenarios/TravelTimeStressScenario.cs) | Partial: reliability is a feasibility constraint, but travel-time multipliers are deterministic stress cases and failure/time uncertainty is not sampled |
| Computational time and memory budgets | Complexity; Experiments | Explicit label, augmentation, DP-transition, dependency, reassessment and mission-generation caps | Partial: subsystem work limits exist; no unified wall-clock or peak-memory budget is enforced |
| Experiment using illustrative `αQ − βT − γM − δR` score | Simulation score | Current implemented four-component normalized score in [`SimulationScenario.cs`](src/Chronos.Algorithms/Simulation/SimulationScenario.cs) | Unsupported as written: assignment coefficients/evaluation procedure are unspecified, and the suggested formula is not implemented |
| Complete technical report and results in repository README | This document and linked raw results/figures | README, [`assets/figures`](assets/figures), [`results`](results) | Full |

### 9. Conclusion

Chronos LIFELINE provides a modular, deterministic implementation of core graph and resource-planning methods, connects them in an event-driven simulation, and measures selected workloads with seeded experiments. Its strongest quantitative evidence is for routing on a generated geometric DAG. Pareto pruning, scheduling improvement, PULSE, and integrated rescue behavior have smaller fixture-level evidence and explicit limitations. The system is suitable for demonstrating algorithm design, constraints, data flow, and the trade-offs of bounded search; its current measurements should not be generalized beyond their documented workloads.

## Selected source and result index

- Routing: [`DijkstraRouter.cs`](src/Chronos.Algorithms/Routing/DijkstraRouter.cs), [`AStarRouter.cs`](src/Chronos.Algorithms/Routing/AStarRouter.cs), [`ConstrainedRouter.cs`](src/Chronos.Algorithms/Routing/ConstrainedRouter.cs).
- Forecasting and allocation: [`ResourceForecaster.cs`](src/Chronos.Algorithms/Forecasting/ResourceForecaster.cs), [`ResourceAllocator.cs`](src/Chronos.Algorithms/Allocation/ResourceAllocator.cs), [`MinCostFlowSolver.cs`](src/Chronos.Algorithms/Flow/MinCostFlowSolver.cs).
- Scheduling and simulation: [`MissionScheduler.cs`](src/Chronos.Algorithms/Scheduling/MissionScheduler.cs), [`SimulationEngine.cs`](src/Chronos.Algorithms/Simulation/SimulationEngine.cs), [`SimulationScenario.cs`](src/Chronos.Algorithms/Simulation/SimulationScenario.cs).
- Infrastructure and autonomous workflow: [`InfrastructurePlanner.cs`](src/Chronos.Algorithms/Infrastructure/InfrastructurePlanner.cs), [`AutonomousOperationsService.cs`](src/Chronos.Evaluation/Planning/AutonomousOperationsService.cs).
- Raw results: [`routing seed 42`](results/phase13-routing-small-seed-42.json), [`routing seed 43`](results/phase13-routing-small-seed-43.json), [`scheduling seed 42`](results/phase13-scheduling-small-seed-42.json), [`scheduling seed 43`](results/phase13-scheduling-small-seed-43.json), [`pruning`](results/phase13-pruning-small-seed-42.json), [`PULSE`](results/phase13-pulse-benchmark.json), [`integrated runs`](results/phase13-integrated-small-seeds-42-43.json).
