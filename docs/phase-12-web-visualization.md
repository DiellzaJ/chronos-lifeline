# Phase 12 — Web visualization and presentation interface

## Scope

Phase 12 adds a local, interactive presentation layer over Phases 1–11. It does not replace or duplicate the algorithms. `Chronos.Web` is a .NET 10 ASP.NET Core Blazor Web App using Interactive Server rendering, with local copies of Cytoscape.js 3.33.1 and Chart.js 4.5.0. No database or authentication service is required for the local academic demo.

## Architecture and state

`Chronos.Web` references Core, Algorithms, Evaluation and PULSE. The UI calls the Phase 11 `ScenarioExecutionService` and `ScenarioJson` through `ChronosWebService`, which is an adapter/orchestrator only. The CLI and algorithm projects remain separate and usable without the web application.

`ScenarioSession` and `ChronosWebService` are registered as scoped services. In Interactive Server mode, each Blazor circuit receives its own `ScenarioSession` and `ScenarioWorkspace`, with separate baseline and working snapshots. An edit delegates to existing validated workspace operations. Accepted edits increment workspace revision and update the header; rejected edits show an error. Reset requires a confirmation prompt, and baseline promotion is explicit. Loading a sample starts a fresh session workspace on that sample.

The common shell links to Overview, Galaxy Explorer, Route Lab, Scenario Studio, Resources & Logistics, Simulation Center, PULSE Lab and Demo Guide. The Overview counts locations, routes (active/blocked), ships, missions, infrastructure options and events from the active snapshot.

## Screens and algorithm behavior

- **Galaxy Explorer** uses Cytoscape.js for pan/zoom, fit/reset, stable-ID directed edges (including parallel routes), selection, name filtering, active/blocked filtering, label toggling and highlighting connected locations. Node and route inspectors show domain values and units. The starting layout uses stable ID order instead of relying on fixture X/Y coordinates.
- **Browser graph bound:** at most 300 ID-sorted locations and 1,500 routes are projected into Cytoscape. A truncation notice shows rendered versus full graph counts. This cap affects display only; algorithm calls still receive the full snapshot.
- **Route Lab** executes the existing Dijkstra or A* API only after a button click. It shows reachability, objective cost and unit, location and route-ID paths, search counters, elapsed time, and A* heuristic details. Path playback reveals segments of the returned final path; it does not fabricate an internal search trace. The Dijkstra/A* comparison invokes both algorithms on the same working snapshot and objective. A single elapsed time is not a benchmark.
- **Scenario Studio** edits current route availability/metrics, location population/strategic importance, selected initial resource inventory, spacecraft cargo/fuel values and mission cargo/deadline/priority. It can add or remove scheduled route-change events, change examples, reset/promote workspace state, import the existing validated scenario JSON v1, and export it. Immediate route edits and future scheduled route events have distinct labels and behavior. Its baseline comparison reruns distance Dijkstra separately on both snapshots and shows the returned paths and costs.
- Scenario Studio can also create locations (all `Location` fields plus optional initial inventory) and directed routes (all `RouteMetrics`). It suggests the first unused positive ID and validates manual IDs/endpoints transactionally through `ScenarioWorkspace` and `GalaxyGraph`. Parallel edges are supported; reverse travel needs a separately-created route. Successful additions notify the scoped session, and the already-complete JSON v1 topology arrays include them on export/import.
- **Resources & Logistics** calls existing forecasting, allocation, scheduling and infrastructure APIs. Forecast outputs show the real no-delivery projection and alert fields. There is no intermediate forecast time series in the current result contract, so no forecast curve is synthesized. Allocation appears as an unexecuted proposal; scheduling shows assignments and unscheduled reasons; infrastructure shows the DP plan, cost and benefit values as recommendations.
- **Simulation Center** runs `SimulationEngine` only on explicit request. It displays real score/statistics, mission states and checkpoints. Chart.js plots only the checkpoint counts actually returned (`AssignedMissions` and `UnscheduledMissions`) at event simulation hours; it does not interpolate population or resources. The UI states that the simulator performs global scheduler reruns and direct cargo-delivery legs, and represents a completed run rather than a live process.
- **PULSE Lab** calls `ScenarioExecutionService.PulsePreview` and displays the actual post-event plan and `PulseRepairDiagnostics`. The separately shown initial-state schedule is explicitly not called the precise pre-trigger plan when earlier events exist; PULSE constructs its own pre-trigger state internally. Preview does not advance mission lifecycle or inventories. `SimulationEngine` remains unchanged and does not call PULSE.
- **Demo Guide** includes a Reset Demo action and deterministic walkthrough. For the route illustration, the baseline example returns Sol (1) → Haven (2) → Frontier (3) using routes 10 and 11 for distance 5. Disabling route 10 as an immediate working-copy edit makes the actual distance query choose direct route 12 for distance 8. The fixture’s scheduled route event remains a separate future simulation input.

## Presentation and interop

`GraphCanvas` owns a small JS module reference and .NET callback object; disposal destroys the Cytoscape instance. The graph update keeps selected IDs where possible. The graph module styles direction with target arrows and blocked edges with dashed red lines. `CheckpointChart` owns one Chart.js instance per component and destroys it on replacement/disposal. Cytoscape and Chart.js assets are served locally; the UI does not require a CDN at runtime.

## Running

From the repository root with .NET 10 installed:

```sh
dotnet restore
dotnet run -c Release --project src/Chronos.Web --launch-profile http --urls http://localhost:5080
```

Open `http://localhost:5080`. Stop the process with Ctrl+C. For a fixed smoke-test address use `--urls http://127.0.0.1:5087`. Keep `--launch-profile http` for local source runs: it sets the Development environment and loads the development static-web-assets manifest. Running the source project with `--no-launch-profile` switches to Production; in the tested `dotnet run` setup that caused generated scoped CSS, component JavaScript and Blazor framework JavaScript requests to return 500. These files are build/static-web assets and should not be copied into `wwwroot`.

## Tests and verification

Graph creation regression coverage is in `ScenarioWorkspaceGraphEditingTests`: atomic baseline/working behavior, invalid IDs/endpoints, revision and run invalidation, directed parallel active/blocked routes, isolated locations, both existing routers, and JSON v1 round-trip. The following manual browser regression was also exercised against the running Release app on port 5088:

1. Load `route-blocked` in Scenario Studio (revision 0), create `Test Colony` as location 4, and observe the success message and revision 1.
2. Create available directed Route 1 from Frontier (3) to Test Colony (4) with distance/time/fuel 1, capacity 20 and reliability 0.95; observe the `3 → 4` success message and revision 2.
3. Navigate in the same tab to Route Lab. The destination selector contains Test Colony. Dijkstra returns Sol → Haven → Frontier → Test Colony, route IDs 10, 11, 1, cost 6. Select A* and rerun; it reports A* and the same path/cost. The UI notes the zero-heuristic fallback when unsafe geometry is detected.
4. Navigate to Galaxy Explorer. Search for Test Colony and use Fit; the new location is visible on the graph. The header still reports revision 2.

This browser walk is manual and is not represented as an automated browser test. The existing test project has no browser automation dependency; automated regression coverage is at the workspace/domain/router/JSON level above.

Web-specific automated tests cover independent scoped sessions, a bounded graph projection with parallel directed route identity, real adapter routing, baseline-versus-working route results, scenario JSON round-trip and PULSE preview orchestration. The prior 241 tests remain intact.

### Parallel directed routes

The graph renderer now gives every parallel route in an unordered endpoint group its own stable, route-ID-ordered Cytoscape `unbundled-bezier` lane. Reverse-direction routes use the same canonical endpoint grouping but preserve their own source/target and target arrow. Route IDs are highlighted individually, so a shortest-path result containing Route 1 does not also color parallel Route 5; blocked routes retain red dashed styling. Each route label carries its ID and distance, follows the edge curve and receives a bounded lane offset. Nodes and routes use separate prefixed Cytoscape element IDs while preserving their model IDs for callbacks.

For the reported scenario, the automated routing regression asserts Dijkstra returns route IDs `1, 11` with cost `5`. The graph projection regression asserts Routes 1 and 5 have separate stable curve distances and labels, Route 1 is highlighted alone, blocked highlighting remains red/dashed, and reverse edges occupy distinct physical lanes. In a real Chrome session during this fix, I also clicked the two separate rendered lanes and observed independent `Selected route 1` and `Selected route 5` feedback; Route Lab reported the expected Route 1 + 11 cost 5. The latest lane-label offset adjustment was covered by the projection regression, but a fresh full browser walk after that small adjustment could not be completed because the available Chrome window became stale (navigation changed the URL/title while leaving old page content displayed). The final browser evidence should therefore be read as manual interaction verification before that label-only adjustment, not as a complete fresh post-adjustment QA pass.

Final verification for this phase:

```sh
dotnet restore
dotnet build Chronos.slnx -c Release --disable-build-servers
dotnet test Chronos.slnx -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Web --launch-profile http --urls http://127.0.0.1:5087
```

The Release build completed with 0 warnings and 0 errors. The suite passed 247 tests, with 0 failures and 0 skipped. Under the documented HTTP launch profile, local requests returned status 200 for `/`, `/galaxy`, `Chronos.Web.2c2gmhcmz2.styles.css`, `Components/Layout/ReconnectModal.razor.js`, `_framework/blazor.web.js`, and the app CSS. Automated browser interaction was unavailable in this environment because computer-use permissions were not granted; the UI workflows below are manual verification steps and are not claimed as browser-tested.

## Manual presentation walkthrough

1. Open Overview and inspect actual sample counts and the selected scenario.
2. In Galaxy Explorer, select Sol, Haven, Frontier and routes 10–12; toggle blocked edges and labels.
3. In Route Lab, run Dijkstra from location 1 to 3 using Distance; inspect path IDs 10, 11 and cost 5. Compare A* and Dijkstra, then use path playback.
4. In Scenario Studio, select Route 10 and set Availability to Blocked. Run the baseline/working comparison; the working result should be route 12 at cost 8. Reset working copy to restore baseline.
5. Export JSON v1, then import it and observe validated replacement. Keep scheduled event management separate from immediate route edits.
6. In Resources & Logistics, run a forecast, allocation proposal, mission schedule and infrastructure plan; distinguish proposal from execution.
7. Run Simulation Center and inspect actual event checkpoints and mission outcomes.
8. In PULSE Lab, select a scheduled event and run the separate preview.
9. Use Demo Guide → Reset Demo to return to the deterministic baseline.

## Limitations

- The graph is a bounded display projection, not a full-scale renderer. The first stable-ID window is shown; there is no neighborhood pagination/expansion yet.
- The direct inventory editor exposes the resource types present at the selected location. The event editor can add route-change events and remove listed event types. All Phase 11 typed events remain importable/exportable using the full v1 scenario JSON.
- The base forecast result is a scalar projection; no time-series visualization is available. Chart.js is limited to discrete simulation checkpoint counts.
- Scenario and solver state is held in server memory per browser circuit and is lost when that circuit ends. This demo has no auth or persistence and should not be exposed as a multi-user public service.
- The simulator’s own Phase 8 modeling limits remain: global scheduler re-planning and direct delivery legs only. PULSE remains independent.
- The UI adds no benchmark workload or performance claim. Large scheduling, simulation and PULSE tasks run synchronously when explicitly requested; no browser-side cancellation or background job queue is implemented.
