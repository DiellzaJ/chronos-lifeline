# Phase 12 UX Feedback and Interaction Audit

## Scope and findings

This pass improves interaction feedback and result explanations in the existing Chronos.Web application. It does not replace the routing, forecasting, allocation, scheduling, infrastructure, simulation, or PULSE algorithms.

The reported “buttons do nothing” experience was mostly a feedback problem: operations completed, but the screen did not clearly say that they were running or finished, where the result appeared, or which scenario revision was used. Some behaviors needed actual correction:

- Route Lab comparison previously changed the selected algorithm and replaced the main result with A*. The updated comparison runs Dijkstra and A* on one captured snapshot, preserves the selected algorithm, keeps the two results separately visible, and allows choosing which path to highlight.
- Forecast resource selection previously allowed resources absent from the selected location. The options now come from its modeled inventories.
- Allocation could report “all demand satisfied” for an empty-demand input because the algorithm’s satisfaction flag is vacuously true. The view now distinguishes no modeled demand from actual satisfied demand.
- The Galaxy Explorer Labels toggle claimed to hide labels, while the graph still rendered them. Manual browser reproduction showed that an empty Cytoscape `label` style was ignored. Labels now use the graph renderer’s `text-opacity` style, which hides both node and route text without changing graph data.
- Scheduler `NoFeasibleRoute` is a broad algorithm category. The view explains its scope and does not claim cargo or fuel was the unique cause unless the backend provides that evidence.

## Changes

- Added a shared accessible action-feedback component with running, success, warning, and failure states; scenario/revision, inputs, measured algorithm time when present, and completion time are shown where available.
- Added clear completion summaries to route search/comparison, forecasting, allocation, scheduling, infrastructure planning, simulation, PULSE preview, scenario edits/import/export, example loading, and demo reset.
- Route Lab comparison now shows both algorithms, same-snapshot revision, equal-cost status, counters, measured times, A* heuristic details, and selected-path radio controls. Path playback is explicitly described as highlighting prefixes of the final path, not replaying search internals.
- Scenario Studio now shows applied field changes with previous/new values and revision, distinguishes unapplied form edits, identifies no-op changes, and explains in-memory session persistence.
- Logistics result views show inventory-derived forecast resource options, allocation outcome categories/flow/receipts, scheduler assignment details and reliability percentages, broad failure explanations, and proposal-versus-execution boundaries.
- Galaxy filters are identified as display-only; graph actions expose status feedback; labels now hide the SVG node and edge text using `text-opacity`.
- Added focused regression tests for scoped Route Lab preference, modeled resource choices, empty allocation demand, and cautious scheduler failure wording.

### Route Lab algorithm selector follow-up

- Root cause: the dropdown bound to a `bool`, while the result panel inferred implementation identity from `RouteSearchResult.Heuristic`. A* reports a zero heuristic for some valid cases, so the UI could label A* as Dijkstra; the native selector also had no stable string value to bind and display reliably.
- The selector now uses `dijkstra` / `astar` values mapped to an enum persisted in the scoped `ScenarioSession`. `RouteLabRun` dispatches through the existing scenario adapter to the selected router and carries the chosen implementation identity alongside the result. Comparison rows are rendered as actual table cells.
- A* zero-heuristic explanations retain the backend enum and say that priorities behave like Dijkstra's for that case. Starting a new run or comparison clears earlier output first, so an earlier result cannot remain presented as the current run.

## Browser checks performed

Tests used a separate Chrome tab on a local QA server at `http://localhost:5088`; the other app tab on port 5080 was left untouched.

| Flow | Observed result |
|---|---|
| Route blocked initial route search | Dijkstra from Sol to Frontier returned cost 5, location path Sol → Haven → Frontier, routes 10 and 11, and visible successful-operation feedback. |
| Dijkstra/A* comparison | Both rows were shown on revision 0, both returned cost 5, the selected algorithm stayed Dijkstra, and the A* row retained `ZeroUnsafeGeometry` with its explanation. |
| Scenario Studio route edit | Availability dropdown displayed Available/Blocked correctly. Applying Blocked showed “Available → Blocked” and revision 1. |
| Cross-page route state | Sidebar navigation retained revision 1. Route Lab then returned cost 8 through Route 12. The graph showed the blocked edge in red/dashed styling. |
| Galaxy Labels | Reproduced the bug: Labels Off left “Haven” and route labels visible. After the renderer fix and reload, Labels Off hid both node names and route IDs while leaving nodes and edges visible; the status said graph data was unchanged. |
| Example load / reset | Loading Route blocked prompted for confirmation, reset the baseline and working scenario to revision 0, and showed a success status. |
| Algorithm selection and distance | On the Route blocked fixture, selected Dijkstra and ran: feedback and result both said Dijkstra, cost 5. Selected A* and ran: both said A*, cost 5; the detail retained `ZeroUnsafeGeometry` and its zero-heuristic explanation. |
| Fuel Consumption | Selected Fuel consumption and ran Dijkstra, then A*: each reported its selected implementation and returned cost 4 through Route 12. A* reported `ZeroNoDistanceWeight`; the comparison exposed that heuristic status. |
| Compare and highlight | Clicked Compare with A* selected: the selection remained A*, feedback said both implementations ran independently, and the valid table exposed one Dijkstra row and one A* row with ten cells each. Selected each highlight radio and confirmed the main result identity changed to the chosen algorithm. |
| Clear stale results and navigation | Changing algorithm/objective cleared the prior result. Selected A* and navigated to Overview and back; the selector remained A* in the same browser circuit. |

The browser session and UI automation path were available, so no HTTP-only inference was used for these findings. This was a focused manual regression pass, not exhaustive execution of every button in every page. The following flows remain unverified manually in this pass: every graph control (Fit/Reset/search/filter/node/edge/path selection), the full stock-30 forecast sequence, allocation flow and empty-demand UI, all cargo-capacity edits, event-to-simulation separation, infrastructure planner, chronological simulation, PULSE fallbacks, and persistence behavior after an explicit page refresh. Their code paths are covered only to the extent stated by automated tests below; no browser pass is claimed for them.

## Automated verification

- `dotnet restore Chronos.slnx` — succeeded; all projects were up to date.
- `dotnet build Chronos.slnx -c Release --disable-build-servers` — succeeded, 0 warnings and 0 errors.
- `dotnet test Chronos.slnx -c Release --disable-build-servers` — succeeded, 260 passed, 0 failed, 0 skipped.

## Limitations

- Scenario edits remain scoped to an active Blazor circuit and are not persisted to disk. Export JSON is the explicit save mechanism; refresh or circuit loss may reset the working state.
- Algorithm timings are single-call measurements for the displayed run. They are not comparative performance evidence.
- Scheduler `NoFeasibleRoute` remains a grouped backend outcome; the UI avoids inventing a more specific cause.
- The manual browser coverage above is intentionally limited and does not imply exhaustive accessibility or cross-browser verification.
