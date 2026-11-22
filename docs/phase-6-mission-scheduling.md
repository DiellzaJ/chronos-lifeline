# Phase 6 — fleet and mission scheduling

## Scope and result

`MissionScheduler.Schedule` takes a graph snapshot, spacecraft and missions and
returns two plans: a first-feasible greedy baseline and an improved greedy plan
with bounded deterministic mission-order repair. The scheduler is pure: it does
not change graph, spacecraft, mission or inventory objects, and does not execute
deliveries. Missions in `Pending` or `Assigned` state are candidates; other states
are returned as `NotAwaitingExecution`.

The schedule result records each ship, optional empty positioning leg, cargo leg,
departure and arrival times, route totals, reliability and reserved resource amount.
Unscheduled missions carry an explicit reason. The graph revision is attached so
callers can recognize that a proposal was planned against a particular snapshot.

## Deterministic greedy construction

Pending missions are considered by priority descending, deadline ascending,
importance descending, then mission ID ascending. For each mission, eligible ships
are visited in ship-ID order. Capability, inventory, route, cargo, fuel, availability,
deadline and reliability conditions are hard constraints.

The **baseline** chooses the first ship with a feasible route, using that ship's
best route returned by the constrained router. The main greedy pass examines
feasible ship/route combinations and selects the least dimensionless route score;
ties use earlier arrival and then lower spacecraft ID. The default objective is
time/24 hours + 0.25*fuel/100 units + 0.25*risk exposure. These are illustrative
preferences, not calibrated civilization-wide values. The route search's configured
label and output caps still apply; a feasible returned route remains valid when the
search is truncated, while no route from a truncated search is reported as
`SearchInconclusive` rather than proven infeasible.

If the ship is not at the mission origin, it first travels empty using the same
constrained routing implementation with a zero-cargo override. The cargo leg then
starts at the positioning arrival time with reduced fuel. Ship reliability is
counted once, multiplied by reliability of both route legs. The minimum reliability
option is enforced against this combined value. Ships do not refuel or perform
overlapping missions; after a delivery they remain at its destination with the
remaining fuel and arrival time.

## Resource and capacity reservations

Every cargo mission needs a modeled, available inventory of its cargo type at its
origin and destination. The planner reserves outgoing cargo against the origin's
current stock and incoming cargo against destination storage headroom, including
reservations from previously planned missions. It does not book future production,
count inbound cargo as stock for another mission, or release storage for modeled
consumption during the schedule horizon. These choices are conservative snapshot
rules; Phase 8 simulation may replace them with time-dependent inventory accounting.

Each mission's full cargo must fit the ship and every route on both legs. Route
capacity is the existing per-traversal maximum, not a shared throughput rate. Since
the graph model has no time-slot congestion semantics, separate traversals are not
summed into one global route reservation. The scheduler does not reserve spacecraft
or inventory outside its returned proposal, so plans must be revalidated before
execution or combined with other plans.

## Bounded local improvement

After the best-fit greedy schedule, the planner repeatedly tries deterministic
single-mission relocations in the candidate order, rebuilding the schedule and
rechecking every hard constraint. It stops when a complete neighbor pass finds no
strict improvement or `MaxImprovementAttempts` candidate reconstructions have been
evaluated (default 64). Plan quality is compared lexicographically by:

1. greater total mission utility, `sum((priority + 1) * importance)`;
2. more scheduled missions;
3. lower total route score;
4. lexicographically smaller mission-to-ship IDs for deterministic ties.

This repair can change which missions receive scarce inventory and can improve
assignment quality, but it is a bounded local heuristic with no global optimality
or approximation guarantee. The CLI reports attempts and accepted moves. A zero
budget disables this phase of the search.

## Correctness and complexity

For every accepted mission, `ConstrainedRouter` supplies a path satisfying its
route availability, per-route cargo capacity, remaining fuel, ship availability,
deadline, capabilities and reliability constraints. Ship state is advanced only
after an accepted assignment, so assignments for each ship are sequential. The
inventory ledger checks current stock and storage before acceptance, then reserves
the mission amount. Therefore the proposal cannot overdraw modeled source stock,
overfill modeled destination storage, exceed a ship's fuel, overlap a ship's
availability, or bypass an unavailable route. These invariants are checked by
tests on small fixtures. They do not certify execution against a later graph or
inventory revision.

Let M be candidate missions, S spacecraft, A local-improvement reconstructions,
and C the cost of one bounded constrained-routing call (including its configured
label limits). A schedule reconstruction tries up to S ships per mission and, for
positioning, considers up to the configured route-output cap before delivery
searches. With route-output cap R, a conservative bound is
**O((A+2) * M * S * (R+1) * C)**, plus O(M log M) ordering and expected O(M+S)
reservation/state storage. The bound includes one baseline, one best-fit pass and
at most A local reconstruction attempts. It is an algorithmic bound in configured
search budgets, not a measured wall-clock or extreme-scale guarantee. Output path
storage is proportional to the total route IDs retained in assignments.

## Validation

The Phase 6 suite adds 13 deterministic scheduler tests to the previous 173 tests.
They cover the built-in example, empty repositioning including a zero-capacity
route, combined fuel/deadline and reliability, sequential ship state, shared source
stock and destination storage, first-feasible versus best-fit assignment, bounded
order repair, unavailable/missing inventories, hard capacity failures, duplicate
IDs, truncated route alternatives, stable output and non-mutation.

`dotnet build -c Release --disable-build-servers` succeeded with 0 warnings and
errors. `dotnet test -c Release --disable-build-servers` passed **186 tests**, with
0 failures and 0 skipped. The `schedule` CLI smoke check assigned example mission
1 to ship 1, departing at hour 0 and arriving at hour 15 with 25 fuel consumed and
combined reliability 0.9603. The baseline and improved fixture both schedule one
mission; this does not demonstrate a quality gain. No performance/scaling benchmark
is claimed.

## Limitations and next phase

The proposal uses static inventory snapshots and does not apply resource changes,
mission lifecycle transitions, uncertainty distributions, operating-cost scoring,
time-slot route congestion or event-driven invalidation. Local improvement only
relocates mission order and can miss beneficial swaps or assignments outside the
bounded neighborhood. At Phase 6 completion, Phase 7 infrastructure optimization
was unimplemented; the subsequent request authorized it. See
`phase-7-infrastructure-optimization.md` for the separate implementation.
