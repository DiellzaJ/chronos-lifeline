# Phase 11 — Interactive simulation and custom scenarios

## Scope and architecture

Phase 11 adds a console workspace over the existing Phase 1–10 domain and algorithm APIs. It does not add a new optimizer. `Chronos.Evaluation.Scenarios` contains validated snapshots, workspace transactions, the full scenario JSON codec, deterministic examples and thin algorithm adapters. `Chronos.Cli` owns terminal parsing, output and file commands. Dependencies remain one-way: CLI → Evaluation/Algorithms/Core/PULSE.

`ScenarioSnapshot` copies the directed graph and stores immutable entity arrays in stable-ID order. It includes locations/resources, routes, ships, missions, infrastructure options, dynamic events, a simulation horizon, scheduling configuration, scoring weights, name and optional seed. Events remain scheduled future input; changing current initial inventory and adding a later `ResourceChangedEvent` have different meanings.

`ScenarioWorkspace` holds a baseline and a working snapshot, workspace revision, dirty flag and optional last-run object. An edit builds and validates a candidate before replacing `Working`; duplicate IDs, invalid models, bad references and out-of-horizon events fail with a message and leave the prior reference/revision unchanged. `reset` restores the baseline; `clone-baseline` adopts the current working values as the new baseline. Each accepted edit clones the graph and arrays, so the straightforward rollback-safe edit cost is O(V+E+S+M+I+X) time and memory for V locations, E routes, S spacecraft, M missions, I infrastructure choices and X events. This copy cost is paid on edits, not each algorithm query.

The deterministic entity lists are cached in each snapshot. Listing and filtering scans O(n) entities and retains/prints at most the selected page; lookup by ID uses the graph's expected O(1) hash lookup or an O(n) list search for ships/missions/options. Snapshot construction uses O(V+E+S+M+I+X) additional space. Hash-based lookup is expected time; it is not a worst-case constant-time guarantee.

## Full scenario JSON v1

The full format is separate from the Phase 10 route-query JSON. Top-level fields are:

| Field | Meaning |
|---|---|
| `formatVersion` | Required value `1`. |
| `name`, `seed` | Scenario label and optional reproducibility seed. |
| `horizonHours` | Finite, nonnegative simulation end time in simulation hours. |
| `locations` | Stable location attributes and resource inventory snapshots. |
| `routes` | Directed edge endpoints, wormhole identity and route metrics. |
| `spacecraft`, `missions` | Validated entities and stable references. Initial in-transit missions remain unsupported by the Phase 8 simulator. |
| `infrastructure` | Construction choices and signed per-resource production changes. These are proposals, not applied facilities. |
| `events` | Scheduled events with one of six explicit `type` values. |
| `scheduling` | Route objective scales/weights, search bounds, reliability minimum and improvement-attempt bound. |
| `scoring` | The four normalized illustrative simulation weights. |

Event discriminator strings are `routeChanged`, `shipIncident`, `resourceChanged`, `populationChanged`, `colonyDiscovered`, and `missionGenerated`. The route event contains both `reason` and a complete `newMetrics` object. Colony events can add locations for later events, and mission-generated events must reference locations known at their event time. JSON export sorts entity arrays, inventory entries, effects and events deterministically; serializing, parsing and serializing the same v1 snapshot produces identical bytes in the regression test. Existing `generate` and `route-json` commands and schemas are unchanged.

`import-route-dataset <input.json> <output.json>` adapts legacy route-query JSON. It uses the input's graph, ships and missions, sets a documented default horizon of 168 hours, and supplies empty infrastructure and event collections. These are explicit defaults, not facts inferred from the legacy file.

The current codec materializes a validated snapshot and a DTO document. Import/export therefore use O(V+E+S+M+I+X) transient memory in addition to the baseline and working snapshots. It is not a streaming extreme-scale protocol.

## Interactive commands

```sh
dotnet run -c Release --no-build --project src/Chronos.Cli -- interactive
```

The workspace starts from the tiny deterministic example. Type `help` for the complete grammar. Common commands:

```text
summary
list routes 0 20
show location 10
route-availability 100 false
route-set 100 15 10 25 0.1 500 0.97 false
location-population 20 120
resource-set 20 Food 12 100 1 3
ship-set 1 40 75 0 Medical
mission-set 1 10 20 Medicine 10 24 5 Medical
infrastructure-set 1 90 48 0 0 3
event-route 8 12 100 false
run route 10 20 distance
run schedule
compare route 10 20 distance
save /tmp/scenario.json
reset
```

Numbers use invariant-culture syntax in commands and JSON. Time values are simulation hours; production/consumption/effect rates are resource units per hour; route probabilities must lie in [0,1]. `list` accepts an offset, page size and optional case-insensitive text filter. Expensive solvers only run after the explicit `run` or `compare` command. `back`, `exit`, or EOF leaves the loop.

Supported edit command groups cover location population/importance/resources; route metrics/availability; ship cargo/fuel/availability/capabilities; mission endpoints/cargo/deadline/priority/capabilities; infrastructure cost/build time/effects; horizon; and add/remove commands for each supported dynamic event type. The full JSON format exposes every model field even when a short command uses a clear default for secondary payload fields.

## Running and comparing algorithms

```sh
dotnet run -c Release --no-build --project src/Chronos.Cli -- scenario-validate testdata/scenarios/food-shortage.json
dotnet run -c Release --no-build --project src/Chronos.Cli -- scenario-run testdata/scenarios/route-blocked.json --mode route 1 3 time
dotnet run -c Release --no-build --project src/Chronos.Cli -- scenario-run testdata/scenarios/food-shortage.json --mode simulate
dotnet run -c Release --no-build --project src/Chronos.Cli -- pulse-preview testdata/scenarios/route-blocked.json 1
```

`scenario-run` accepts `route`, `forecast`, `allocate`, `schedule`, `infrastructure`, and `simulate`. It calls the existing Phase 2–8 methods on the loaded snapshot. Allocations and infrastructure selections are proposals. Forecasts are advisory. Schedule output includes unscheduled reasons. Simulation reports event checkpoints, lifecycle totals and the illustrative score; it still performs full scheduler reruns and executes direct cargo-delivery legs only.

`compare` prints input differences before outputs. Route, forecast, allocation, scheduling, infrastructure and simulation comparisons rerun the selected method on both baseline and working snapshots. The CLI warns when relevant horizon/scoring/scheduling settings differ. It does not label a result as improved merely because one scalar changed. A comparison run is not a repeated benchmark.

PULSE is intentionally separate: the preview builds a plan on the pre-trigger snapshot at the selected event time (and applies earlier supported events to that snapshot), applies the triggering event to cloned graph/entity state, then calls the actual post-event `PulseReplanner`. It reports its diagnostics, plan metrics, elapsed time and calling-thread managed allocated bytes. The preview does not advance stock, consume resources, move ships or complete missions between events. `SimulationEngine` does not call PULSE.

## Deterministic example inputs

Four hand-sized files are in `testdata/scenarios/`:

- `route-blocked.json` — a route-availability event.
- `food-shortage.json` — a scheduled low-stock replacement event.
- `insufficient-ship-cargo.json` — mission cargo exceeds the available ship capacity.
- `emergency-mission.json` — a generated mission event.

Regenerate them using `scenario-export-examples <directory>`. They demonstrate model and CLI behavior; they are not benchmarks or representative topology distributions.

## Verification and limitations

Phase 11 tests cover edit/reset and rejected-edit rollback, all six event JSON variants and deterministic serialization, unknown/missing JSON data, real Dijkstra output after a route edit, a mission made infeasible by reducing ship capacity, a cargo-over-capacity example with adequate stock/storage, independent PULSE repair/preservation, and a scripted interactive edit/run/compare/page/EOF session. Final Release verification used `dotnet build -c Release --disable-build-servers` (0 warnings/errors) and `dotnet test -c Release --disable-build-servers` (241 passed, 0 failed/skipped). CLI smoke checks exercised scenario validation, route, forecast, allocation, scheduling, infrastructure, simulation, PULSE preview, legacy route-json, and route-dataset import. These are functional checks; no benchmark claim is drawn from them.

Limitations retained from prior phases include direct-delivery-only simulation execution, global scheduler reruns after events, illustrative scoring weights, heuristic scheduling, advisory forecasts, allocation/facility proposals that are not executed, and no extreme-tier full simulation/PULSE evidence. Workspace edit rollback currently clones all entity collections; it is intentionally simple rather than a persistent data structure. PULSE preview is a static plan demonstration rather than a chronological simulator or simulator integration. No performance guarantee is inferred from the tiny fixtures.
