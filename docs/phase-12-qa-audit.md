# Phase 12 full web QA audit

Date: 2026-12-06
Scope: Phase 12 web application behavior and defects A–G in the QA request. No feature work outside the Phase 12 interface was included.

## Findings and corrections

| ID | Finding | Correction |
|---|---|---|
| A | Distinct immutable snapshots can have the same `GraphRevision` after a route update rebuilds the graph. A graph component keyed only by that number can retain stale elements. | `GraphCanvas` now updates when its `ScenarioSnapshot` reference changes. The bounded projection is also computed during parameter setting so its truncation notice renders with the current data. |
| B | Route Lab retained a result, comparison and highlighted path when a query parameter changed. | Origin, destination, algorithm and metric changes clear all derived output. Scenario loads/edits also invalidate results, reset endpoints to valid current IDs and redraw. |
| C | Scenario Studio initialized editors after first render, used a 32-bit population field, and offered a fixed resource list. Selecting one entity also reset other editor drafts. | Editors initialize before the first render, population uses `long`, inventory choices follow resources at the chosen location, and each selector reloads only its own fields. Empty route/location/resource cases show explanatory states. |
| D | Logistics and Simulation could display results from old inputs or snapshots. | Logistics input changes clear derived plans and scenario changes clear every cached plan. Simulation results clear on scenario changes. |
| E | JSON import replaced only the working snapshot, leaving an unrelated baseline and unsafe ID comparisons. | Import creates a new clean workspace with the imported scenario as both baseline and working snapshot. The user is told that both snapshots will be replaced. Comparisons offer only common location IDs and validate endpoints before querying. |
| F | PULSE kept a preview while the selected trigger event changed. | Trigger selection clears initial and preview outputs. Scenario changes also clear outputs and select a valid current event. |
| G | Active edges relied on the generic style while blocked edges had a special style. | Available edges now have an explicit teal solid style; blocked edges remain red and dashed. The graph projection carries the actual boolean availability value. |

## Automated verification

- Added a regression test that confirms two snapshots can share `GraphRevision` while the projection reflects the changed route availability.
- Added a regression check that the session scenario-change signal fires for edits and custom import, and that import establishes the same baseline and working scenario with a clean workspace.
- Existing Phase 12 tests continue to cover independent browser sessions, bounded/directed graph projections and parallel route IDs, route execution and baseline comparison, full JSON v1 round trip, and PULSE adapter output.
- Automated browser click-through was unavailable in this environment because browser-control permission was not granted and no local Playwright/Chromium runner was installed. No browser interaction is claimed as executed.

## Manual interactive control inventory

The following is the review inventory for a human browser walkthrough; it is not a claim that these clicks were performed in this environment.

| Screen | Controls to exercise | Expected behavior |
|---|---|---|
| Shared shell | Overview, Galaxy Explorer, Route Lab, Scenario Studio, Resources & Logistics, Simulation Center, PULSE Lab, Demo Guide navigation | Each route opens; title and active page match. Header reflects the active scenario/session. |
| Overview | Scenario selector, reset/dirty confirmation if shown, summary cards and page links | Selecting a scenario updates counts; changing scenario clears stale page computations. |
| Galaxy Explorer | Search, show blocked, reset view, fit, labels, select location, select route | Search filters visible nodes/edges; blocked toggle hides only unavailable routes; buttons affect view; selection reports stable IDs. |
| Route Lab | Origin, destination, Dijkstra/A*, objective, Run Algorithm, Compare, next path segment, graph controls | Any query edit removes prior result/comparison/highlights. Run uses the selected query. Compare reruns both algorithms on one snapshot. Playback cycles path edges. |
| Scenario Studio | Example selector/load, route selector and metric inputs/apply, location selector/population/importance/apply, event fields/add/remove, comparison endpoints/run, resource location/type/stock/capacity/rates/apply, ship and mission selectors/editors/apply, horizon/apply, reset, promote, import, export | Editors show loaded values on first render and after entity selection. Validation errors are visible. Reset/promote confirmations describe their scope. Import confirmation explains it replaces both baseline and working snapshots. Export downloads complete JSON v1. |
| Resources & Logistics | Four tabs; forecast selectors and numeric fields/run; resource/horizon allocation/run; scheduler run; infrastructure budget/run | Editing an input clears the corresponding displayed output. Each Run action recomputes on the current scenario. Scenario edits clear cached results. Proposals remain non-mutating. |
| Simulation Center | Run Simulation | Result corresponds to current scenario and is cleared as soon as scenario changes. Checkpoint chart appears only when computed checkpoints exist. |
| PULSE Lab | Event selector, inspect initial schedule, run preview | Changing event clears both outputs. Preview corresponds to the selected current event. Scenario edits clear outputs. The page explains the preview boundary and keeps PULSE separate from Simulation Center. |
| JSON import/export | Valid JSON, malformed JSON, imported IDs that differ from built-in examples | Valid import starts a custom baseline/working pair; malformed input reports an error without replacing the session. Export can be read back as complete JSON v1. |

## Known limits

- This pass does not add end-to-end browser automation. The inventory above is ready for the local browser walkthrough.
- JavaScript graph rendering and browser download/confirm behavior are covered by code inspection plus .NET projection/session tests, but still need a permitted real-browser walkthrough.
- Scenario Studio's event editor intentionally adds route-change events and removes listed events; it preserves all supported event types through JSON import/export.
