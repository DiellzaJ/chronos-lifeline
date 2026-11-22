# Phase 8 — deterministic event-driven simulation

## Scope and implementation

Phase 8 adds a finite-horizon simulation over a private copy of the supplied galaxy. It processes dynamic events, advances resource balances, obtains full fleet schedules from the Phase 6 scheduler and executes direct delivery legs. The existing optimizer is called again from scratch after every dynamic event, successful delivery and failed dispatch. This is the global-reoptimization baseline; Phase 9 localized dependency repair is not implemented.

The discrete-event queue uses `(simulation hour, event class, stable ID)` ordering. At a timestamp, already-in-flight arrivals are applied first, external events second, and not-yet-launched dispatches last. Consequently, a route or ship change at a dispatch timestamp invalidates the old proposal before launch. A completed arrival at the same timestamp as a ship incident completes before that incident.

Supported external events are route metric/availability replacement, ship destruction or permanent withdrawal after mechanical failure, resource inventory replacement, population replacement, colony discovery and mission generation. Events are validated against the initial scenario and ordered deterministically. Duplicate event IDs, duplicate generated object IDs, unknown targets and events outside the horizon fail input validation.

## State and accounting rules

- All input graph objects are immutable snapshots; simulation graph updates occur on a private copy and preserve IDs. The original graph, ships, missions and events remain unchanged.
- Between event boundaries, each available inventory evolves at its constant hourly production and consumption rates. Ending stock is clamped between zero and storage capacity; unmet demand and overflow/waste are accumulated in resource units. An unavailable inventory retains its stock and adds the interval's nominal consumption to unmet demand.
- A direct delivery dispatch checks the current source stock and destination headroom. Cargo is deducted from source at dispatch and destination headroom is reserved while in transit. Resource production cannot consume reserved inbound headroom. At arrival cargo is added once and the mission becomes `Completed`.
- A ship incident during transit removes the ship, loses the in-flight cargo and marks its mission `Failed`. A destination that can no longer receive cargo also causes mission failure, while the arriving ship remains available at its destination. Route changes do not interrupt already-launched travel; those missions retain the route selected at dispatch.
- Unstarted `Assigned` proposals are reset to `Pending` before each global rerun. `InTransit`, `Completed` and `Failed` missions keep their lifecycle state. Assignments requiring an empty repositioning leg are reported as unsupported and are not executed in this Phase 8 baseline, so the simulator never treats an empty movement as cargo transit. Initial in-transit missions are rejected because this scenario format has no initial shipment record.
- Trips still in transit at the horizon remain `InTransit`; cargo remains deducted and the inbound reservation remains held. They are not counted as completed.

## Score and telemetry

Each score component is clamped to `[0,1]`:

- **Population survival:** current total population divided by initial total population, capped at one (one when initial population is zero). This records explicit population events; shortages do not independently kill population.
- **Resource security:** mean current stock/storage ratio across modeled inventories; unavailable inventories and zero-capacity inventories contribute zero. An empty inventory set contributes one.
- **Mission completion:** completed mission utility divided by total mission utility, using the scheduler's `(priority + 1) * importance`. If total utility is zero, use the completed mission count ratio. No missions gives one.
- **Reliability:** mean modeled reliability of completed assignments; zero when missions exist but none complete, and one when there are no missions.

Default weights are 0.30 population, 0.30 resource security, 0.30 mission completion and 0.10 reliability. User-supplied finite nonnegative weights are normalized to sum to one. Total score is 100 times the weighted sum. These are transparent example weights, not calibrated or specified by the assignment. Raw shortage/waste units are summed across resource types for telemetry and are not comparable across unlike resource units.

Statistics include dynamic events, global replans, direct dispatches, completions, failures, unsupported repositioning proposals, shortage/waste units, elapsed wall time and accumulated scheduler time. Checkpoints record the post-event plan counts and graph revision. Timings are diagnostic and are not performance benchmarks.

## Correctness and complexity

Queue ordering is deterministic for a fixed scenario. Source stock is checked and deducted once at dispatch. In-transit cargo is excluded from source stock and reserves destination headroom; the reservation is released only on arrival or loss. A successful arrival adds cargo once, changes mission state once and returns the ship with remaining fuel and destination availability. Event changes are applied before the next global plan is computed. Tests exercise these lifecycle/accounting invariants, tie ordering and input snapshot isolation.

Let `Q` be the number of queue entries processed (external events plus direct dispatches and arrivals), `V` the number of locations, `I` the total number of modeled inventory entries per full scan, `P` the number of global replans and `S(M,F,G)` the measured scheduler's input-dependent work over missions `M`, ships `F` and graph `G`. Queue work is `O(Q log Q)`. Resource advancement performs up to `O(Q * I)` inventory work, plus location snapshot replacement. Replanning costs `O(P * S(M,F,G))`; it dominates in dense or difficult route scenarios. Space is `O(V + E + M + F + Q)` for the private graph, mission/ship state, queued events and itinerary records. These bounds describe this implementation, not a scale guarantee; no assignment-tier benchmark was run.

## Validation

The 10 new deterministic simulation tests cover the built-in delivery, loss during transit, arrival/event tie order, invalidation at dispatch, generated missions, resource accounting, in-flight storage reservations, population/colony changes, invalid inputs and score normalization. A graph test covers location replacement while preserving outgoing route identity. The CLI command `simulate [horizon-hours]` runs the built-in route-collapse and medicine-delivery scenario. `dotnet build -c Release --disable-build-servers` completed with 0 warnings/errors; `dotnet test -c Release --disable-build-servers` passed 210 tests. The CLI smoke run at 48 hours completed one mission; horizon zero left its dispatched cargo explicitly in transit. No quality or scalability inference is drawn from this fixture.

## Limitations and next phase

Phase 8 does not model empty repositioning execution, initial in-transit shipments, uncertain travel times, partial route failures, refueling, operating costs, population deaths from shortages, or decision repair indexes. Mechanical failure withdraws a ship for the remaining simulation because the event has no recovery time. All route changes trigger a complete scheduler rerun; this is the comparison baseline for Phase 9. Phase 9 requires a separate explicit request.
