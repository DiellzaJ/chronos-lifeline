# Phase 13 evaluation and model review

## Experimental setup

All experiments were run locally on macOS 26.6.2 with .NET 10.0.12 on an arm64 machine. Exact machine and runtime details are retained in the JSON reports. The .NET process API returned no peak working-set measurement (`null`), so managed allocated bytes are reported separately and are not presented as peak memory.

Generated route and scheduler workloads use the existing seeded `GalaxyDatasetGenerator`. The new end-to-end rescue workload is an explicitly modified **small-tier** dataset: seed-generated topology (100 locations, 500 directed routes), a Food deficit at location 2, a donor at location 1, one supply ship, one infrastructure option, and a route closure at 0.01 hours after dispatch. It has no pre-existing missions. Reactive simulation runs the same snapshot without forecast-generated supply missions. Forecast-driven mode runs the complete autonomous pipeline. Travel-time multipliers 1.0 and 1.5 scale route travel estimates and route-event metrics uniformly; these are deterministic stress assumptions, not a distribution or probability guarantee.

Commands used:

```sh
dotnet run -c Release --no-build --project src/Chronos.Cli -- integrated-benchmark 2 3
dotnet run -c Release --no-build --project src/Chronos.Cli -- benchmark small 5 42 --json
dotnet run -c Release --no-build --project src/Chronos.Cli -- benchmark small 5 43 --json
dotnet run -c Release --no-build --project src/Chronos.Cli -- schedule-benchmark small 5 42 4
dotnet run -c Release --no-build --project src/Chronos.Cli -- schedule-benchmark small 5 43 4
dotnet run -c Release --no-build --project src/Chronos.Cli -- pulse-benchmark 5
dotnet run -c Release --no-build --project src/Chronos.Cli -- pruning-benchmark small 5 42
```

The integrated command used one warmup and three measured repetitions across seeds 42 and 43, two stress levels, two operating modes and three replanning strategies (24 rows). Routing comparisons used two warmups and five measured runs. Scheduler comparisons used one warmup and five measured runs with four order-improvement attempts. The PULSE and pruning comparisons used two/one warmups and five measured runs, respectively. Benchmark outputs are preserved in [`results/`](../results/).

## Observed measurements

### Route search — generated small tier

| Seed | Dijkstra median | A* median | Dijkstra nodes / edges | A* nodes / edges | Cost agreement |
|---:|---:|---:|---:|---:|:---:|
| 42 | 0.1435 ms | 0.1041 ms | 100 / 500 | 11 / 42 | Yes |
| 43 | 0.1452 ms | 0.1320 ms | 100 / 500 | 32 / 156 | Yes |

Both queries returned equal route costs per seed. These two small-tier samples are workload-specific; the previous Phase 10 report retains one-seed measurements for all four routing tiers. This does not establish a general A* speed advantage.

### Mission scheduling — generated small tier

| Seed | Method | Median time | Median managed bytes | Utility | Assigned | Total route score |
|---:|---|---:|---:|---:|---:|---:|
| 42 | First feasible | 25.6245 ms | 7,278,936 | 3,202 | 11 | 20.11697 |
| 42 | Bounded improvement | 113.5902 ms | 50,568,704 | 3,268 | 12 | 20.38802 |
| 43 | First feasible | 28.6350 ms | 8,783,816 | 5,158 | 12 | 31.87869 |
| 43 | Bounded improvement | 49.3430 ms | 70,781,328 | 5,374 | 12 | 31.32744 |

The bounded improvement improved utility on both seeds, but consumed more time and allocations. Its route-score direction differed by seed (lower is better): seed 42's score increased slightly while seed 43's decreased. No general quality/runtime conclusion follows from two cases.

### PULSE and constrained-route pruning

The repeated two-mission PULSE fixture returned the same utility (14), two assignments and route score (0.16333) for blind first-feasible, full improvement and PULSE. Medians were 0.0113 ms / 12,528 managed bytes, 0.0476 ms / 59,856 bytes, and 0.0216 ms / 24,504 bytes respectively. PULSE repaired one affected mission and preserved one. This is a tiny fixed fixture, not a scaling result.

On the small-tier seed 42 constrained-route query, dominance enabled generated 368 labels and expanded 353, with a 0.7031 ms median and 107,728 managed bytes; dominance disabled generated 6,958 and expanded 1,373, with 1.7593 ms and 863,664 bytes. Both returned the same best route score and three routes, but **both searches were truncated by configured search limits**. These figures compare observed partial results and do not establish complete Pareto-front equivalence.

### End-to-end reactive versus forecast-driven example

For seed 42 with nominal travel time, Global Baseline reactive simulation took 0.4059 ms median, allocated 314,312 managed bytes, and accumulated about 12 shortage units. Forecast-driven planning took 0.6679 ms, allocated 624,864 bytes, proposed/scheduled/completed one supply mission and recorded zero shortage units. The same mission and shortage outcomes occurred with the 1.5x deterministic travel-time stress on both seeds. Full Improved and PULSE modes completed the same supply mission in these cases; PULSE used its documented initial full fallback because there was no prior schedule to repair. No localized repair occurred in these end-to-end rows; the event followed the initial dispatch. The separate M2 route-change test verifies an actual localized simulation repair.

At seed 42, nominal stress, forecast-driven mode, the three strategy medians were 0.6679 ms (Global Baseline), 0.6286 ms (Full Improved), and 0.7261 ms (PULSE with fallback). This small difference is timing noise at sub-millisecond workloads and is not evidence that one strategy is faster. Managed allocations were 624,864, 624,864 and 713,400 bytes.

The infrastructure report selected the one available facility under both DP and greedy with benefit 221. Individual DP/greedy elapsed times are recorded per row in the integrated JSON; one candidate is not enough to compare their scalability or optimization quality.

## Civilization score review

The existing `SimulationScore.Total` is a 0–100 weighted quality index, not the professor's final competition score. Its default calculation is:

```text
Q = 100 × (0.30 × population survival
         + 0.30 × resource security
         + 0.30 × mission completion
         + 0.10 × completed-mission reliability)
```

Weights are nonnegative and normalized to sum to one. Population survival is final aggregate population divided by initial aggregate population. Resource security is the mean of each modeled inventory's clamped stock/storage-capacity ratio (unavailable inventories and zero-capacity inventories contribute zero). Mission completion is completed mission utility divided by total mission utility; if there are no missions, the component is defined as 1. Reliability is the average recorded ship/route reliability for completed missions; it is 1 when there are no missions, and 0 when missions exist but none complete.

This index uses values the current simulator calculates, but has material limits. Empty mission sets receive perfect mission-completion and reliability components. Shortage/waste totals, distance, fuel, travel time, operational cost and risk exposure are reported separately and are not direct score penalties; route risk contributes to the scheduling objective but has no direct civilization-score term. Time and memory are not part of the index. The assignment's suggested final score `αQ − βT − γM − δR` requires coefficients and a memory measurement protocol that have not been supplied. The project therefore preserves the existing index for compatibility and does not claim it is that final score. The seed 42 results illustrate the limitation: the no-mission reactive case scores 84.85 despite shortage, while the completed rescue scores 83.7624 after the 0.99-reliability supply mission.

## Limits and reproducibility

- The integrated multi-seed experiment covers only the modified small-tier rescue workload. Existing Phase 10 route data cover small, medium, large and extreme tiers on seed 42; they do not establish end-to-end scheduler/simulation capacity at those tiers.
- Whole-system elapsed time and per-thread managed allocations include different stages by mode. Reactive mode omits forecast, allocation, infrastructure planning and mission generation; this is an intentional comparison of the complete reactive baseline against proactive planning, not an apples-to-apples single-algorithm microbenchmark.
- PULSE no-prior-plan startup falls back to the full scheduler. Strategy timing includes that behavior.
- Process peak working set was unavailable. Managed allocation is not peak memory.
- The integrated evaluation runner caps a request at 50,000 complete planning runs and checks CLI cancellation between runs; existing allocation, scheduler, infrastructure and simulation solver calls cannot be interrupted mid-call. Existing routing label limits and infrastructure DP transition/path limits remain the practical work bounds.
- The route-dominance benchmark's two configurations both truncated. Larger budgets or a different controlled graph are needed before drawing Pareto-front conclusions.
- The reported score remains a quality proxy. The final competition's time/memory weights and measurement protocol remain unspecified.
