# Agent guide

This is a Unity 6 LTS (`6000.6.0f1`) embedded UPM package plus a sandbox lab. Spec: `docs/`. Pairing: implement **one phase**, then stop for human review.

## Map

| Path | Role |
| --- | --- |
| `docs/REQUIREMENTS.md` | Glossary, goals, scenarios |
| `docs/ARCHITECTURE.md` | Stages, API, invariants |
| `docs/PHASES.md` | What to build now; stop lines |
| `docs/DECISIONS.md` | ADRs |
| `docs/SANDBOX.md` | Play Mode proofs |
| `docs/ECS.md` | Hybrid ECS map (what each piece does) |
| `docs/RELEASING.md` | Signed release workflow and the owner's one-time setup |
| `docs/MCP.md` | SigMap (signatures) and Unity MCP (Editor): start, recover, how agents should call them |
| `Packages/com.veerdonk.projectile-system/` | Product runtime/editor/tests, and `Samples~/Yard` |
| `Assets/` | Host project. The imported yard under `Assets/Samples/` is gitignored |

## Pairing protocol

1. Read `docs/PHASES.md` and implement **exactly one phase**.
2. If that phase needs new public types, use Plan mode first. Match the API sketch in `docs/ARCHITECTURE.md`. Do not add types until the human agrees.
3. Match the six stage lists. Do not introduce wrap-the-next-spell, graphs, or a second world/façade.
4. Do not generate unused extension points “for later.”
5. Prefer Edit Mode tests. Play Mode only for pooling and physics queries.
6. **Stop** at the phase stop line. Do not start the next phase unless the human asks. After phase 1b or any later ECS change, the stop message must walk through the pieces using [docs/ECS.md](docs/ECS.md) and the files just added. Assume GameObject/C# fluency, not ECS fluency.
7. After the human refines, continue from that code.
8. Architectural change → add an ADR in `docs/DECISIONS.md` before code.
9. Git: work on a branch; integrate through human GitHub review. Do not push unless asked.
10. Before you stop, replace **Notes from the last phase** with anything the next session needs that is not an ADR or a phase bullet.

## Notes from the last phase

One session's leftovers, overwritten by the next — not a spec, and safe to delete. A rule the next phase must follow belongs in `docs/PHASES.md`, an architectural choice in `docs/DECISIONS.md`, a DOTS trap in `docs/ECS.md`, an Editor or MCP trap in `docs/MCP.md`.

**Phase 61 — Homing turning circle and reachable Multiply locks (done; phase 34 is next)**

- Change request veerdonk/Projectile-System#109, from the game (no game card yet). Version **0.2.23** (CHANGELOG dated 2026-12-08), on branch `cr-109-homing-no-orbit-reachable-locks`. ADR-066.
- Edit Mode **580/580**, Play Mode **73/73**. Tests ran in Unity batch mode (`Unity.exe -batchmode -runTests -testPlatform EditMode|PlayMode`, no `-quit`), because the only open Editor was the game's. The Unity MCP server then lists only `UntitledTowerGame`; check `mcpforunity://instances` before calling a tool, or it runs in the wrong project.
- The hold in `Homing.Apply` needs both tests: inside the turning circle and `toTarget · travel <= 0`. Without the second, a shot circles its target at twice the radius (it turns one tick and holds the next), and a weak Homing no longer bends toward a target in front. `HomingTests.Homing100_HitsSandboxDummy_Homing10_Misses` and `HomingTurnCircleTests` catch both.
- `KinkHitscan` sets `ModifierContext.HomingKinks` after `BindContext`; any new caller of `Homing.Apply` for a Hitscan or Beam polyline must set it too, or the polyline stops bending near a target.
- The `.github/context-cold.md` and `.github/copilot-instructions.md` edits in the working tree are not part of this phase.
- `List<int>.Sort()` allocates under this Mono; `HitTargetCatalog` sorts its candidates by hand. Measure with `Is.Not.AllocatingGCMemory()` before trusting a BCL helper in a hot path.
- Any new path that enables or disables a pooled entity must keep `SimulationBridge.LiveEntities` in step (ADR-064).
- Left for the owner, found by the audit and not done: homing acquisition still scans every published target per unlocked shot (no spatial index); a curving Beam re-acquires on each of up to 128 steps per pulse; `PhysicsHitQuery` runs an `OverlapSphere` before every cast and `GetComponentInParent` per overlapped collider; pool rent and return are structural changes; a straight Beam view is one cylinder per 0.5 m; `SyncViewRadius` writes `localScale` every tick; beam segments still flip `SetParent` twice per rebuild.
- `HitTargetCatalog(broadPhase: false)` is the linear reference for tests; `NarrowPhaseTests` counts narrow-phase tests.
- Older notes that still apply: Unity runs field initializers on `[SerializeReference]` objects whose data lacks the field; `ClosestInTravelDirectionAcquisition` reads the cone and fallback from internal context (ADR-052); `run_tests` can start before a requested compile finishes (check the test DLL time in `Library/ScriptAssemblies`); `get_test_job` gives no assertion messages unless `include_failed_tests`; `npx sigmap` output is not committed; never move or delete a released `v*` tag; do **not** run **Projectile Lab > Rebuild**; `HomingAcquirePoint` is the only aim point; catalog `Compact()` leftover from phase 29; capsule `TryPierceExit` approximation from phase 41; `PredictPath` false return does not say lifetime vs `MaxSteps` (phase 43).

## Do not

- Build the whole system in one session
- Add Unity Physics, Entities Graphics, networking, Addressables, or Zenject “just in case” (hybrid ECS is ADR-005; do not widen the DOTS stack without an ADR)
- Put player, camera, input, or HP logic in the runtime package
- Use `FindObjectOfType` in the package or `Update` on every instance
- Edit `Library/`, `Temp/`, `Logs/`, or `UserSettings/`
- Add comments to code an experienced developer can understand easily

## SigMap

Prefer SigMap MCP (`sigmap`) over dumping whole C# files: `query_context`, `get_callee_signatures`, `get_lines`, `verify_suggestion`. Generate / refresh the index with `npx sigmap`. Details: [docs/MCP.md](docs/MCP.md). Pairing stop lines still apply.

## Unity MCP

Prefer the Editor MCP over scene YAML or guessing compile state. Setup, the manual server command, and tool workflow: [docs/MCP.md](docs/MCP.md).

## Tests

Unity Test Framework is a package dependency. Edit Mode tests live in `Packages/.../Tests/Editor` (and simulation tests may live in `Tests/Runtime` if they do not need Play Mode). Run via Unity Test Runner.
