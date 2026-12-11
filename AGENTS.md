# Agent guide

This is a Unity 6 LTS (`6000.6.0f1`) embedded UPM package plus a sandbox lab. Spec: `docs/`. Work arrives as a change request: one change request per branch, then stop for human review.

## Map

| Path | Role |
| --- | --- |
| `docs/REQUIREMENTS.md` | Glossary, goals, scenarios |
| `docs/ARCHITECTURE.md` | Stages, API, invariants |
| `docs/DECISIONS.md` | ADRs |
| `docs/PHASES.md` | History of phases 0 to 62, frozen. The unscheduled list is its "Later" section |
| `docs/SANDBOX.md` | Play Mode proofs |
| `docs/ECS.md` | Hybrid ECS map (what each piece does) |
| `docs/RELEASING.md` | Signed release workflow and the owner's one-time setup |
| `docs/MCP.md` | SigMap (signatures) and Unity MCP (Editor): start, recover, how agents should call them |
| `.claude/rules/` | Path-scoped rules: `unity-csharp.md` for `*.cs` (conventions and traps), `docs-adr.md` for `docs/` |
| `Packages/com.veerdonk.projectile-system/` | Product runtime/editor/tests, and `Samples~/Yard` |
| `Packages/com.veerdonk.projectile-system/CHANGELOG.md` | Versions and API additions. The only place they are listed |
| `Assets/` | Host project. The imported yard under `Assets/Samples/` is gitignored |

## Change request workflow

A change request is an issue on this repository, or the owner's ask in chat.

1. One change request per branch. Do not start a second one in the same branch.
2. If it needs new public types, use Plan mode first. Match the API sketch in `docs/ARCHITECTURE.md`. Do not add types until the human agrees.
3. Architectural change (stages, API names, pooling, hit rules, the DOTS stack) → add an ADR in `docs/DECISIONS.md` before code. An ADR that changes an older one says so, and the older one gets a "Superseded in part by" line.
4. Match the six stage lists. Do not introduce wrap-the-next-spell, graphs, or a second world/façade.
5. Do not generate unused extension points “for later.”
6. Prefer Edit Mode tests. Play Mode only where the runtime branches on `Application.isPlaying` (pooled views); physics queries run in Edit Mode.
7. A change that ships in the package gets an entry in `Packages/com.veerdonk.projectile-system/CHANGELOG.md` and a `package.json` version. Versions and API additions are listed there only, not in `docs/`. A change to documents, agent rules, or tool configuration needs neither.
8. Update the document that owns a fact (`docs/REQUIREMENTS.md`, `docs/ARCHITECTURE.md`, `docs/ECS.md`, `docs/SANDBOX.md`) once. Do not add a phase to `docs/PHASES.md`.
9. Git: work on a branch; integrate through human GitHub review. Do not push unless asked.
10. **Stop** when the change request is done. After an ECS change, the stop message must walk through the pieces using [docs/ECS.md](docs/ECS.md) and the files just added. Assume GameObject/C# fluency, not ECS fluency.
11. What the next session needs goes in the pull request description. A trap that outlives the change goes in the file that owns it: a C# trap in `.claude/rules/unity-csharp.md`, a DOTS trap in `docs/ECS.md`, an Editor or MCP trap in `docs/MCP.md`.

## Do not

- Build the whole system in one session
- Add Unity Physics, Entities Graphics, networking, Addressables, or Zenject “just in case” (hybrid ECS is ADR-005; do not widen the DOTS stack without an ADR)
- Put player, camera, input, or HP logic in the runtime package
- Use `FindObjectOfType` in the package or `Update` on every instance
- Edit `Library/`, `Temp/`, `Logs/`, or `UserSettings/`
- Add comments to code an experienced developer can understand easily
- Run **Projectile Lab > Rebuild**. It writes `Assets/Samples/<version>/` and copies the scene back over `Samples~/Yard/Scenes/Yard.unity`, which overwrites the yard scene and swaps recipe guids. Import the **Projectile Yard** sample from Package Manager instead
- Move or delete a released `v*` tag ([docs/RELEASING.md](docs/RELEASING.md))

## SigMap

Prefer SigMap MCP (`sigmap`) over dumping whole C# files: `query_context`, `get_callee_signatures`, `get_lines`, `verify_suggestion`. Generate / refresh the index with `npx -y sigmap@8.71.0`; its output is not committed. Details: [docs/MCP.md](docs/MCP.md). SigMap does not replace the change request workflow.

## Unity MCP

Prefer the Editor MCP over scene YAML or guessing compile state. Setup, the manual server command, and tool workflow: [docs/MCP.md](docs/MCP.md).

## Tests

Unity Test Framework is a package dependency. Edit Mode tests live in `Packages/.../Tests/Editor`, Play Mode tests (pooled views) in `Tests/Runtime`; PhysX tests run in Edit Mode, and the sample's Edit Mode tests in `Samples~/Yard/Editor`. The test classes are the inventory; no document lists them. Run via Unity Test Runner.
