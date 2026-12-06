# Phase 12 scenario synchronization QA

## Findings

`ScenarioSession` and its `ScenarioWorkspace` are registered as scoped services. Each interactive Blazor circuit receives one session, and page components inject that same session. Normal sidebar navigation stays in the circuit, so Overview, Galaxy Explorer, Route Lab, Scenario Studio, Logistics and Simulation read the current `Session.Working` snapshot. The app does not use a process-wide singleton for scenario state.

A full browser reload establishes a new circuit and a new scoped session. It restores the default fixture instead of the previous unsaved working copy. State is therefore per circuit, not persisted per browser tab across refresh or reconnect. This follow-up does not add browser storage; export a custom scenario before a reload if the working edits must be retained.

## Reproduction and fix

In Chrome on the pre-fix app, the `route-blocked` fixture showed Route 10 as active at revision 0. Scenario Studio's Availability select appeared blank. After attempting to block Route 10 and applying the edit, the UI reported revision 1. Navigating to Overview retained revision 1, while the page still showed 3 active routes and 0 blocked routes. The navigation did not reset the circuit; the bool select failed to show a matching selected option, and the workspace treated an unchanged candidate as a successful mutation.

Scenario Studio now uses explicit `available`/`blocked` select values, converted to/from the route's bool. The workspace compares validated snapshots by all modeled values. Real changes advance revision; content-identical updates and resets leave revision, dirty state and last run unchanged. UI feedback distinguishes a no-op from an applied edit.

The new regression tests verify that the availability choices map both ways, unchanged edits and resets do not advance revision, changed route values appear in the graph projection and route algorithm adapter, inventory edits affect forecast projections, and scheduled future route events leave the initial graph unchanged while remaining visible to simulation.

## Browser verification limits

The pre-fix defect was reproduced with real Chrome interactions. For post-fix verification, the Release web app was started on a separate port (5088) so the existing user app on 5080 would not be stopped. The first test server run used Production mode and reproduced the known static web asset errors. Restarting it in Development mode cleared those static-asset exceptions, but Chrome showed a blank page with no accessible application content. Therefore the complete post-fix sequence (block Route 10, verify Overview/Galaxy/Route Lab, reset, and refresh) was **not** claimed as a browser pass. The same limitation prevented direct browser checks of capacity, inventory and event controls. These scenarios are covered by deterministic code-level regression tests, not browser automation.

No Playwright/browser automation project exists in the repository, and no new browser testing dependency was added. Build and automated test results are recorded in the task summary; they are not a substitute for the unfinished browser walk.
