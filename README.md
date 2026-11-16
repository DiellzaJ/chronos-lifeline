# Chronos LIFELINE

**Predictive Galactic Survival Engine** — a C#/.NET implementation of the university assignment **Chronos Nexus: Autonomous Interstellar Civilization Optimization**.

This repository is being developed incrementally for a **Design and Analysis of Algorithms** course. The goal is to provide reproducible, correct and measurable algorithmic methods for a dynamic interstellar civilization, not merely a visual simulation.

## Proposed algorithmic contribution

**PULSE** — *Predictive Urgency and Localized Search Engine*: a planned hybrid that combines predicted shortage urgency, regret-aware mission priority, and dependency-aware localized replanning. This is a **research/design hypothesis**, not an already-proven algorithm. Its effectiveness must be demonstrated against baselines and its limitations described honestly.

## Source of truth

- `docs/assignment-spec.txt` — original assignment text, unmodified.
- `docs/phases.md` — full phase roadmap, goals, scope and acceptance criteria.
- `docs/decisions.md` — engineering assumptions and open questions.
- `docs/evaluation-plan.md` — experimental protocol.
- `AGENTS.md` — ongoing instructions for Codex.
- `prompts/CODEX_MASTER_PROMPT.md` — initial master instruction: **implement Phase 1 only**.

## Technology

C# with **.NET 10 LTS**, console-first solution and separated core/algorithm/simulation/test projects. No ASP.NET, database or GUI is needed for the algorithmic requirements.

## Project state

- **Phase 0:** documentation and local Git bootstrap complete.
- **Phase 1:** not yet started; to be implemented by Codex.
- No benchmarks, optimality guarantees or runtime results are claimed yet.

## How to proceed

1. Install a .NET 10 SDK and verify with `dotnet --info`.
2. Open this directory in VS Code or a Codex-enabled development environment.
3. Open `prompts/CODEX_MASTER_PROMPT.md`, paste its contents to Codex, and instruct it to work inside this repository.
4. Review and run the Phase 1 output before requesting Phase 2.

## Ethical and reproducibility notes

Keep actual source authorship and commit history transparent. Do not fabricate commits, experiments or benchmark figures. Implement the core algorithms in this project instead of delegating their solution to an optimization library. Follow your university's academic integrity requirements.
