# Design decisions and open questions

## Adopted decisions (initial)

- Primary language/runtime: **C# / .NET 10 (LTS)**.
- Algorithm-first **console application**, no frontend, database or web API unless later justified.
- Directed weighted dynamic graph; stable numeric node and edge identifiers; adjacency-list design; a missing reverse edge means no reverse route.
- Internal time unit: **simulation hours**, never wall-clock time; workloads and time limits are measured separately.
- Route reliability and failure probability are related but must be validated for consistency; risk is a separate modeling signal. Do not add incompatible quantities without normalization.
- Distances, travel times and fuel consumption are nonnegative; probabilities in [0, 1]. Route availability is explicit.
- Resource flows cannot silently create stock or ignore ship/route transport capacity; if resource allocation relaxes scheduling constraints, the scheduler must reconcile and document any changes.
- PULSE is the proposed novel *combination and decision policy*, not a claim of invention of standard shortest-path, flow or dynamic programming algorithms.
- All heuristic/approximation decisions will include a baseline, assumptions and failure modes.

## To define before using in scoring/optimization

- Detailed scoring function, normalization, priority vs hard survival rules, and weighting rationale.
- Semantics of mission deadline, arrival, failure and partial completion.
- Whether route capacity is per journey or per simulation-time interval, and how congestion is modeled.
- Refueling rules and operational costs; when refueling is permitted.
- Resource units, storage accounting, inventory reservation and what happens to in-flight cargo.
- Interpretation of risk vs reliability and assumed dependency/independence of route failures.
- Assumed uncertainty distributions for delays and event generation (not specified by assignment).
- Time budget and memory limit used in evaluation when professor's actual limits are unknown.

Document assumptions rather than pretending the assignment supplied them. Prefer minimal, deterministic conventions and make assumptions configurable if practical.
