# Codex repository guidance

This is an undergraduate Design and Analysis of Algorithms project in **C# / .NET 10**.

## Always do this first

1. Read `docs/assignment-spec.txt` (the authoritative assignment), `docs/phases.md`, and `docs/decisions.md`.
2. Read `docs/evaluation-plan.md` if an algorithm, benchmark, correctness or performance claim is involved.
3. Confirm the **single authorized phase** and its acceptance criteria before editing.
4. If an instruction conflicts with the original assignment, flag the conflict instead of silently removing a requirement.

## Scope and phase discipline

- Implement **only the authorized phase**. Do not implement future-phase algorithms in advance.
- Keep each phase independently buildable and testable, with short coherent commits based on completed work.
- Record important non-obvious engineering decisions in `docs/decisions.md`.
- Do not push to any remote unless expressly requested.
- Never manufacture a past commit history or experimental results.

## Engineering quality

- Favor correctness and a clear cost model before micro-optimization.
- Store graph vertices/edges using stable numeric IDs and memory-conscious data structures appropriate for up to 100,000+ nodes and 1,000,000+ edges.
- Treat constraints as hard constraints: cargo, route and ship capacity, fuel, availability, deadline, storage and construction budget.
- Define semantics and units explicitly (e.g., simulation hours, resource units, fuel units, probabilities in [0,1]).
- Use deterministic seeds for generated data and experiments.
- Isolate pure algorithms from parsing, CLI, simulation state and display.
- Explain nontrivial algorithms with invariants, complexity and trade-offs.
- Add tests for boundary cases, invalid input and invariants; for algorithms, compare against small reference/oracle cases where possible.
- Avoid unnecessary dependencies; external optimization solvers are not allowed for core algorithm implementations.
- Do not write claims such as 'optimal', 'faster' or 'scales to extreme' without rigorous support.

## How to finish work

- Run `dotnet build` and `dotnet test` if the SDK is available; report exact commands and results.
- If build/test tooling is unavailable, say so and do not claim tests passed.
- Summarize changed files, key decisions, commits, known limitations and the next phase.
- STOP after the authorized phase and wait for a new explicit request before proceeding.
