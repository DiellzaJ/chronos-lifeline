# Phase 7 — budgeted infrastructure selection

## Scope

`InfrastructurePlanner.Plan` selects an independent subset of infrastructure
options under a hard credit budget and a construction-completion horizon. It returns
both a 0/1 dynamic-programming plan and a deterministic greedy benefit-per-cost
baseline. Results include selected IDs/options, benefit, actual cost, quantized
budget reservation, completion hours, excluded-option reasons and DP counters.
The planner checks that each option references a graph location, records the graph
revision, and does not apply construction effects or mutate graph/domain snapshots.

Construction choices are assumed independent: no prerequisites, shared workers,
resource input limits, site conflicts, cash-flow timing or interactions between
facilities are modeled. All chosen options can begin at hour zero; each completion
time is its supplied `ConstructionTimeHours`.

## Configurable benefit model

The assignment does not specify a common unit for production, population, technology
and strategic value. `InfrastructureBenefitPolicy` therefore requires at least one
nonzero, finite, nonnegative value weight. For option i, planning horizon H, build
time T_i, resource production-rate change ΔP_i,r, and configured weights, its score
is:

```text
benefit(i) = Σr ΔP_i,r * weight(r) * max(0, H - T_i)
           + populationImpact_i * populationWeight
           + technologyImpact_i * technologyWeight
           + strategicValue_i * strategicWeight
```

Production weights are benefit points per resource-unit-hour. Population and
technology effects are valued once when construction completes; strategic value is
also a one-time score. Signed production, population and technology changes can
reduce an option's score. Options completing after H are excluded; completion
exactly at H is allowed, with zero post-completion production benefit. Options with
zero or negative benefit are not selected unless future model constraints require
them; there are no such requirements in this phase.

These are explicit planning preferences, not a calibrated civilization-wide score.
Callers can vary the horizon and weights. Missing resource weights value that
resource's production changes at zero.

## Conservative budget discretization

Credits are converted using a caller-supplied positive quantum q:

```text
budgetUnits = floor(budgetCredits / q)
optionUnits = ceil(constructionCost / q)
```

The implementation checks reconstructed bounds to correct floating-point
rounding at boundaries. Each chosen option consumes its integer `optionUnits`; the
sum cannot exceed `budgetUnits`. Thus the reported reservation ceiling is at most
the requested budget, and selected actual construction costs are checked again
before returning a plan. A coarser q is more conservative and may discard a feasible
combination or lower its benefit. DP optimality is only for this quantized budget
and configured additive benefit model, not exact continuous credits or the full
colony-development problem.

## 0/1 dynamic programming and baseline

Options are processed by stable infrastructure ID. For each budget capacity b,
`dp[b]` stores the best score using processed options. The usual 0/1 recurrence is
evaluated in descending budget order:

```text
dp[b] = max(dp[b], dp[b - optionUnits] + optionBenefit)
```

Descending order prevents reusing one option within its own iteration. Equal scores
keep the prior state, producing stable deterministic tie behavior. Immutable
backpointer nodes reconstruct the selected set without retaining a full score
matrix. Zero-cost positive-benefit options are considered once per budget state.

The baseline sorts positive-benefit options by descending benefit per quantized
budget unit, with zero-cost items first, then benefit, cost units and ID. It takes
each item that fits the remaining units. This is a useful comparison heuristic,
not a guaranteed approximation for this multi-effect model.

The DP result is exact for the quantized 0/1 problem: each option is either absent
or included once; the recurrence considers both choices for every prior capacity;
induction over sorted options yields the maximum additive score for every capacity.
Both algorithms hard-check the integer and actual credit totals before returning.

## Complexity and resource limits

Let n be eligible options and B the discretized budget units. Benefit preparation
costs O(K), where K is the total number of resource-effect entries. Sorting adds
O(n log n). DP time is O(nB), and the value/backpointer arrays use O(B) state
storage plus O(P) immutable path nodes, where P is the number of improving DP
updates (worst-case O(nB)). Greedy selection takes O(n log n) time and O(n) space.

Defaults cap B at 100,000 units, the transition estimate at 5,000,000, and path
nodes at 2,000,000. The state-array maximum is 1,000,000 units. If a configured
transition or path-node budget is exceeded, the call fails explicitly and returns
no partial DP plan; callers can increase the bound or coarsen q. These are
algorithmic work limits, not measured wall-clock guarantees.

## Validation and observed result

The new tests cover a DP-versus-greedy counterexample (benefit 6 versus 5), zero
budget/free options, unaffordable costs, conservative rounding, stable ties,
construction horizon boundaries, signed effects, large configured budgets,
explicit state limits, immutability and 90 exhaustive seeded tiny subset instances
(seeds 104729, 1729 and 42; 30 cases each). No benchmark or scale improvement is
claimed.

On the built-in example with budget 200 credits, q=10, H=120 hours, food/energy
production weights 0.1 points per resource-unit-hour, population weight 0.001,
technology weight 1 and strategic weight 1, both DP and greedy select the Dawn
farm. Its modeled benefit is 31.8 points, cost 100 credits, reserved ceiling 100,
and completion time 48 hours. The two algorithms tie on this fixture.

Final commands and results:

```sh
dotnet build -c Release --disable-build-servers
dotnet test -c Release --disable-build-servers
dotnet run -c Release --no-build --project src/Chronos.Cli -- infrastructure
```

Release build: 0 warnings/errors. Full test suite: **199 passed**, 0 failed/skipped.
The CLI fixture is a correctness demonstration, not a quality or runtime benchmark.

## Limitations and next phase

The score omits energy requirements as a hard constraint, construction input costs,
site/prerequisite conflicts, ongoing maintenance, uncertainty and dynamic events.
The selected effects are proposals and are not applied to locations or forecasts.
Phase 8 simulation and scoring remain unimplemented and require a separate request.
