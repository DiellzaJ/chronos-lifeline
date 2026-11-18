# Phase 4 — proactive shortage forecasting

## Scope and API

`ResourceForecaster.Forecast(inventory, atHours, policy)` forecasts one immutable
resource snapshot. `ForecastPolicy` supplies a finite nonnegative horizon, delivery
lead time, delay buffer, safety stock and optional rate stress margins. The result
contains the source snapshot/policy, effective rates, bounded stock projection,
unmet demand, waste, depletion/safety/dispatch times and explicit alert flags.

`ResourceRateAdjustments` creates new production/population-demand snapshots;
`ReactiveShortageDetector` is an independent current-deficit-only baseline. There
is no cached state. Reforecast a fresh snapshot after an observed change.

Only Phase 4 is implemented here. Forecasts do not allocate supplies, choose cargo
amounts, generate/assign missions, reserve inventory, process event queues or
simulate deliveries. Routing can later supply lead-time estimates; there is no
automatic planner integration. PULSE remains unimplemented.

## Units and assumptions

- Observation times and deadlines use absolute simulation hours; horizon, lead
  time, delay buffer and runway use durations in hours.
- Stock/capacity/unmet demand/waste use divisible resource units. Rates are units
  per hour. The assignment's daily example is converted explicitly to hours.
- Rates are constant between observation snapshots. Production and consumption
  are simultaneous continuous flows. At empty stock with production >= consumption,
  current demand can be met directly, even with zero storage. Discrete batches,
  ordering of same-time events and planned receipts are not modeled.
- Dedicated resource storage is a hard bound. A safety target above capacity is
  an invalid policy, not silently clipped by the algorithm. The CLI deliberately
  chooses `min(4, capacity)` as its illustrative policy target.
- Unavailable resource stock is inaccessible and production is unusable for the
  forecast window; demand continues. Effective stock/production are zero. Physical
  source stock is not deleted or mutated. A later available snapshot restores its
  usability. An availability warning is emitted even if demand is currently zero.
- Production loss fraction is in [0,1]; consumption increase fraction is >=0.
  These are deterministic stress assumptions, not probabilities or confidence
  intervals. With default margins both are zero. No uncertainty distribution is
  invented or fitted.

For usable initial stock S, dedicated capacity K, horizon H, nominal P/C and margins
a/b, use effective `P' = P * (1-a)` and `C' = C * (1+b)`, except inaccessible supply
uses S=P'=0. Let `n = P' - C'` and `B = S + n*H`.

```text
projected stock = clamp(B, 0, K)
projected unmet demand = max(0, -B)
projected waste = max(0, B-K)
```

Unmet demand is cumulative unsupplied **net** demand over the forecast window,
not a negative stock or a backlog automatically carried into another window. Waste
is excess net inflow above capacity. No resources are created, transported or
removed from actual state by these diagnostic quantities.

## Runway, safety and action deadlines

If n<0, `timeToStockout = S / (-n)`; otherwise there is no projected stockout under
the constant-flow assumptions. Zero stock with a net deficit has time zero and an
immediate deficit flag. Zero stock with balanced/growing flow has no projected
stockout. "Stockout" denotes the zero-stock boundary where a net deficit begins;
unmet quantity can still be zero exactly at that boundary.

For safety target Q:

```text
if S < Q: timeToSafety = 0 (target already violated)
else if n < 0: timeToSafety = (S-Q) / (-n)
else: no projected safety violation

deliveryDeadline = atHours + timeToSafety
dispatchSlack = timeToSafety - (leadTime + delayBuffer)
latestDispatch = atHours + dispatchSlack
```

Equality to the safety target triggers immediate action only when stock is
falling. Below-target growing stock gets a current reserve warning even if it
will recover naturally. An alert signals attention; it does not assert that
transporting resources is the only or necessary remedy.

Dispatch slack and latest dispatch estimates can be negative. They preserve the
fact that action was needed earlier instead of pretending a late departure is
timely. Actual event/schedule timestamps remain nonnegative in the existing domain.
If a snapshot is already below its reserve, the forecast reports a deadline of
now; it cannot recover the historical crossing time from that snapshot alone.

Runway and deadlines may extend beyond H: a long delivery lead time can require
action before the stockout enters the stock-projection horizon. Nullable timing
fields mean no such boundary under the assumed rates, not a numeric overflow.

| Alert flag | Exact condition |
|---|---|
| `ResourceUnavailable` | Source inventory is unavailable |
| `ShortageNow` | Effective stock is zero and net change is negative |
| `SafetyStockAlreadyLow` | Effective stock < safety target |
| `StockoutWithinHorizon` | Stockout duration exists and <= H |
| `SafetyThresholdWithinHorizon` | Safety duration exists and <= H |
| `DispatchDueNow` | Dispatch slack exists and <= 0 |
| `DispatchDueWithinHorizon` | Dispatch slack exists and <= H, including overdue cases |

`RequiresAttention` is true if any flag is present. Inclusive boundary comparisons
use no epsilon that would weaken storage/safety conditions. Horizon zero is valid:
it returns current effective stock, no cumulative unmet demand/waste, and any
immediate warning. No horizon excludes a currently violated condition.

## Changed production and population

`WithProduction` replaces the hourly production value while preserving stock,
capacity, consumption, importance, availability and type. `ForPopulation` is an
**opt-in** proportional model:

`newConsumption = oldConsumption * newPopulation / referencePopulation`.

It changes neither production nor stock and does not infer technology, industrial
or defense demand. Use it only for demand assumed population-linked. Equal
populations return the existing immutable inventory. A positive new population
with a zero reference population requires an explicitly supplied consumption rate;
the helper rejects the undefined ratio. New population zero gives zero linked
consumption when the reference is positive. Resource-only helpers do not mutate a
`Location`, graph or `PopulationChangedEvent` and do not apply simulation events.

Observed example at the same instant, stock 60/capacity 100:

| Snapshot | Production/hour | Consumption/hour | Runway hours |
|---|---:|---:|---:|
| Original | 10 | 12 | 30 |
| Production reduced 60% | 4 | 12 | 7.5 |
| Population 100 -> 200, proportional demand | 10 | 24 | 60/14 = 4.2857142857142856 |

These are independent changed snapshots, not three stages of a hidden simulation.

## Correctness and cost model

With fixed rates, n has a constant sign. If n>=0, stock rises until capacity and
all subsequent excess becomes waste; it never hits a lower boundary. If n<0,
stock falls until zero and subsequent net demand is unmet; it never reaches the
upper boundary. Thus a single clamped linear balance gives the continuous-flow
result exactly in real arithmetic. For all valid inputs:

`S + n*H = projectedStock + waste - unmetDemand`, with stock in [0,K] and nonnegative
unmet demand/waste. This is a forecast-accounting identity, not actual inventory
movement. Solving the falling linear stock function for zero and Q gives the
runway/deadline formulas; subtracting lead/buffer identifies when dispatch is due.

Forecasting and each rate adjustment take **O(1) best/worst time and O(1) auxiliary
and result space** per resource under the fixed-width numeric model. No graph
search, simulation stepping, horizon-sized array or dictionary is used. Scanning
R already-modeled inventories takes O(R) time; retaining all results takes O(R)
space. The CLI additionally sorts locations for presentation; this is separate
from the constant-time forecast calculation. No increasing-size runtime or peak
memory performance claim is made in Phase 4.

All public numeric inputs must be finite/nonnegative with the limits above.
Non-finite computed rate, projection, runway, combined lead time or timestamp
throws `OverflowException`; it is not confused with no future shortage. This is
conservative: a far-future runway or raw pre-clamp balance may exceed `double`
range even when a finite-horizon bounded stock could otherwise be described.
Rounding/underflow and loss of absolute-time precision remain `double` limitations.
Relative dispatch slack is computed directly to avoid unnecessary subtraction of
large absolute timestamps. There is no exact-real or statistical guarantee.

## Deterministic no-forecast comparison

`ReactiveShortageDetector` reads only the current nominal inventory: available
stock must be zero with consumption > production, or inaccessible inventory must
have positive demand. It neither forecasts nor considers future lead times. The
comparison uses zero rate margins in both models, so stress assumptions do not
manufacture an early-warning advantage.

Reproduce with `forecast-compare`. Initial stock=30, capacity=100, production=1/hour,
consumption=3/hour, horizon=24 hours, safety target=4, lead=6, delay buffer=2. The
initial forecast gives **stockout at hour 15**, **delivery by hour 13**, **dispatch
by hour 5**. Independently supplied snapshots produce:

| Observed hour | Current stock | Predictive attention | Dispatch due now | Reactive shortage now |
|---:|---:|---|---|---|
| 0 | 30 | true | false | false |
| 5 | 20 | true | true | false |
| 10 | 10 | true | true | false |
| 15 | 0 | true | true | true |

The predictive warning is available at observation zero; actionable dispatch is
due ten hours before the reactive empty-stock boundary. These are deterministic
analytical/CLI observations. No delivery was executed, and no survival, mission
success or end-to-end quality improvement is claimed. The full forecast/no-forecast
plan comparison remains future simulation/evaluation work.

## Verification and commands

Final observed checks on .NET SDK **10.0.401**, macOS ARM64:

| Command/check | Result |
|---|---|
| `dotnet build -c Release --disable-build-servers` | Passed, 0 warnings/errors |
| `dotnet test -c Release --disable-build-servers` | Passed, 142 tests, 0 failed/skipped |
| Phase 4 targeted tests | 26 passed, including 300 seeded accounting cases |
| Release CLI checks against built DLL | Forecast defaults/custom/zero horizon, repeatability, comparison rows, changed rates, invalid input/overflow and prior commands passed |

The independent oracle steps hourly net inflow/deficit and accounts separately
for retained stock, waste and unmet demand on **300 cases**, seeds **104729, 1729,
42**. Integer inputs permit exact accounting comparisons and cover all seven
resource types, zero capacities/rates, availability and horizon boundaries.
Other tests cover safety equality, overdue action, warnings outside the depletion
horizon, stress margins, snapshot changes, population edge cases and numeric
overflow. The first oracle run contained a wrong alert expectation (future warning
versus current shortage); it was corrected before all tests passed.

```sh
dotnet build -c Release --disable-build-servers
dotnet test -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Cli -- forecast
dotnet run -c Release --no-build --project src/Chronos.Cli -- forecast 24
dotnet run -c Release --no-build --project src/Chronos.Cli -- forecast-compare
```

The built DLL can also be run directly with `dotnet
src/Chronos.Cli/bin/Release/net10.0/Chronos.Cli.dll forecast-compare`; that entry
point was used by the CLI smoke checks. `forecast` defaults to 48 hours and scans
the example's **five modeled inventories** with lead=6, buffer=2 and safety target
min(4, capacity). At 48 hours it reports two inventories requiring attention. Missing
resource entries are unmodeled, not certified healthy or infinite supply.
Numbers use invariant culture. Invalid commands/horizons exit 1, numeric forecast
overflow exits 3, and normal forecasts (including warnings) exit 0.

At Phase 4 completion, Phase 5 was unimplemented and required a new explicit
request. The subsequent request authorized it; see `phase-5-resource-allocation.md`
for its separate implementation and validation.
