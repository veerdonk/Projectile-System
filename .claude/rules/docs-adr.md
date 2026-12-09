---
paths:
  - "docs/**/*.md"
---

# Docs and ADRs

- Vocabulary stays in `REQUIREMENTS.md`. Runtime design stays in `ARCHITECTURE.md`. Versions and API additions stay in the package `CHANGELOG.md`. `PHASES.md` is frozen history; do not add a phase.
- Changing stages, API names, pooling, or hit rules requires a new entry in `DECISIONS.md` before implementation.
- Do not reintroduce Noita wrap or a `Timer` modifier; see existing ADRs.
- Keep process (git, pairing) in root `AGENTS.md`, not in requirements.
- An ADR that changes an older one names it, and the older one gets a "Superseded in part by" line in the same change.
- An ADR's Consequences do not name a `package.json` version.
