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
| G | Cytoscape did not consistently apply the availability data selectors, so an edge shown as active in the inspector could render in the blocked style. | The graph now assigns explicit `active` / `blocked` classes from each edge's availability during projection updates. A fresh browser load visually confirmed active routes render teal and solid. |
| H | Scenario Studio defaulted the new route-change event ID to an existing ID, so the first Schedule click could fail validation. | The editor now selects the first unused positive event ID. The browser showed ID 2 with event 1 present; scheduling succeeded and advanced the next default to 3. |

## Automated verification

- Added a regression test that confirms two snapshots can share `GraphRevision` while the projection reflects the changed route availability.
- Added a regression check that the session scenario-change signal fires for edits and custom import, and that import establishes the same baseline and working scenario with a clean workspace.
- Existing Phase 12 tests continue to cover independent browser sessions, bounded/directed graph projections and parallel route IDs, route execution and baseline comparison, full JSON v1 round trip, and PULSE adapter output.
- Release build succeeded with 0 warnings and 0 errors. The full automated suite passed: 248/248 tests.
- Manual browser walkthrough was performed in Chrome against an isolated fresh tab on `localhost:5088`. This covered every app page and the primary actions listed below; the original `localhost:5080` session was not used for scenario edits.

## Manual interactive control inventory

The following records the manual browser walkthrough. Primary page actions and state-changing controls were clicked; the walkthrough was not an automated exhaustive test of every invalid-input combination.

| Screen | Controls to exercise | Expected behavior |
|---|---|---|
| Shared shell / Overview | Opened all navigation destinations; selected scenario, confirmed/reset demo, followed page links, inspected summary | Each page opened with styled shell and expected route/title. Reset returned the test circuit to baseline. |
| Galaxy Explorer | Fit, reset view, labels toggle, location search, route filter, selected route and inspected details | Graph rendered with CSS; selected Route 10 showed Active. Fresh graph displayed all active routes as teal solid edges. Filter menu opened and selection worked. |
| Route Lab | Ran default route, compared Dijkstra/A*, played next path segment, changed objective | Found cost 5, path 1→2→3 via routes 10 and 11. Comparison agreed. Changing objective cleared stale result/comparison/highlights. |
| Scenario Studio | Edited/applied route, location, inventory, spacecraft, mission and horizon; baseline comparison; event removal and scheduling; JSON export/import; reset | Mutations reported revisions; comparison rendered; event removal worked. Default event ID skipped the existing ID 1, scheduled event 2 successfully, then advanced to 3. Export downloaded JSON v1 and importing it replaced baseline and working state with a clean revision 0. Reset was exercised on the separate demo circuit. |
| Resources & Logistics | Ran forecast, allocation, mission scheduling and infrastructure planning | Food forecast reported stock 50, projected 98 and unmet 0. Allocation completed; scheduler assigned one mission; infrastructure planner reserved/used 40 for the hydroponics proposal. |
| Simulation Center | Ran simulation | Rendered two events, one completed mission, checkpoints and outcome rows. |
| PULSE Lab | Inspected initial schedule and ran preview | Preview reported localized repair, one affected mission, no fallback, and changed its assignment to route 12. PULSE remained a separate preview from Simulation Center. |
| Demo Guide | Opened guide and clicked Reset Demo | Guide loaded and reset returned the isolated demo scenario to baseline. |
| JSON import/export | Exported and re-imported valid JSON v1 in Chrome | Browser download appeared as `chronos-scenario.json`; import confirmation was shown and successful. Malformed JSON was not manually entered. |

## Known limits

- Browser coverage is manual, not automated. Invalid JSON and exhaustive boundary/validation combinations were not exercised interactively; those validation paths are covered by automated tests where applicable.
- The graph screenshot verified active edge styling; the blocked style is assigned by the opposite explicit class but was not separately verified with a blocked edge in the final fresh tab.
- Scenario Studio's event editor intentionally adds route-change events and removes listed events; it preserves all supported event types through JSON import/export.
