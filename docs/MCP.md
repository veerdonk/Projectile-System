# MCP

Two MCP servers, different jobs. The change request workflow in [AGENTS.md](../AGENTS.md) still applies — MCP does not skip its stop or authorize new public types.

| Server | Namespace | For |
| --- | --- | --- |
| [SigMap](https://sigmap.io/guide/mcp.html) | `sigmap` | Package / sandbox C# signatures, ranked files, blast radius, line ranges |
| [MCP for Unity](https://github.com/CoplayDev/unity-mcp) (`com.coplaydev.unity-mcp`) | `user-unityMCP` | Open Editor: scenes, GameObjects, Play Mode, console, tests, asset import |

## SigMap

Project config: `.mcp.json` and `.cursor/mcp.json` (both `npx -y sigmap@8.71.0 --mcp`; change the pinned version in both and here together), `gen-context.config.json`, `.contextignore`. Index the projectile package (the Yard sample under `Samples~/Yard` included) and `docs/` — not `Assets/`, not `Library/`, not `com.coplaydev.unity-mcp`.

```text
npx -y sigmap@8.71.0
```

That writes `.github/copilot-instructions.md` and `.github/context-cold.md` (hot/cold signature map). They are generated, gitignored, and not committed, as is `.github/PROJECT_MAP.md` (`sigmap wiki`); `git status` stays clean after a run. Agents should `query_context` / `get_callee_signatures` / `search_signatures` / `get_lines` instead of opening whole files. After C# edits, run it again or use the live-index notify tools (`sigmap_notify_file_created`); `verify_suggestion` before trusting a new call. `get_method_impact` is JS/TS/Python/Java/Go/Rust only — for C# use `get_impact` on the file. Do not run `sigmap --setup` here: it starts a watcher and its default adapters would overwrite [AGENTS.md](../AGENTS.md).

If `sigmap` is missing from the tool catalog, the Cursor session has not attached the project MCP server. Reload MCP / reconnect. Cloud agents only see SigMap if it is enabled for that environment — a desktop-only install is not inherited.

## Unity MCP — start and recover

Cursor client: namespace `user-unityMCP`, HTTP endpoint `http://127.0.0.1:8080/mcp` (see `~/.cursor/mcp.json`).

Need **both**: the local HTTP server on port 8080 **and** Unity Editor with the MCP bridge connected (`Window > MCP for Unity`).

If the server is down, did not start, or Cursor shows `user-unityMCP` as error / tools missing, start it manually:

```text
C:\Users\David\.local\bin\uvx.exe --from "mcpforunityserver==10.2.0" mcp-for-unity --transport http --http-url http://127.0.0.1:8080 --project-scoped-tools
```

Then:

1. Confirm Unity is open on this project (`6000.6.0f1`) and the imported `Yard.unity` when proving a change in Play Mode. Import the **Projectile Yard** sample from Package Manager to get it. Do not run **Projectile Lab > Rebuild**: it writes `Assets/Samples/<version>/` and copies the scene back over `Samples~/Yard/Scenes/Yard.unity`, which overwrites the yard scene and swaps recipe guids.
2. In Unity: **Window > MCP for Unity**. Start the Unity Bridge if it shows Stopped. Use **Auto-Setup** / **Start Local HTTP Server** when you want Unity to launch the server itself.
3. In Cursor: reconnect the MCP server (`mcp_auth` on `user-unityMCP` if discovery failed). `namespaceStatus` should be `ready`.

`no_unity_session` means the HTTP server is up but the Editor is not bridged — fix step 2, then retry. Do not hand-write scene YAML to work around a down MCP.

## Use it this way

Inspect `user-unityMCP` and call `GetDynamicTools` for a tool’s schema before invoking it.

**Read with resources, mutate with tools.** Resource URIs are `mcpforunity://...` (slashes, not underscores). Payloads live under `data`.

| Goal | Use |
| --- | --- |
| Editor ready / compiling | `mcpforunity://editor/state` → `data.advice.ready_for_tools`, `data.compilation.is_compiling` |
| Connected Unity instances | `mcpforunity://instances` then `set_active_instance` if more than one |
| Project extras | `mcpforunity://custom-tools` |
| Scene hierarchy | `manage_scene` (`get_hierarchy`, page with `page_size` ~50) |
| Find objects | `find_gameobjects` then `mcpforunity://scene/gameobject/{id}` |
| Create / move / delete objects | `manage_gameobject` |
| Add/remove/set components | `manage_components` |
| Play Mode | `manage_editor` |
| Console after scripts compile | `read_console` (errors first) |
| Edit Mode tests | `run_tests`, then `get_test_job` (it gives no assertion messages unless `include_failed_tests`) |

After creating or editing scripts, wait until compilation finishes (`ready_for_tools`) and check `read_console` before using new types.

`run_tests` can start before a requested compile finishes; check the test DLL time in `Library/ScriptAssemblies`.

When the open Editors are other projects, the Unity MCP server lists only those: check `mcpforunity://instances` before calling a tool, or it runs in the wrong project. Tests then run in Unity batch mode (`Unity.exe -batchmode -runTests -testPlatform EditMode|PlayMode`, no `-quit`).

With Enter Play Mode Options' domain reload off, a Play Mode `run_tests` can find an empty test tree although the Editor's Test Runner lists the tests. Force a script reload (`EditorUtility.RequestScriptReload()`, for example through `execute_code`), wait for `ready_for_tools`, and run again.

Keep payloads small: page searches, `include_properties=false` until you need properties, no asset previews unless asked.

## Project constraints

- Lab objects and Play Mode proofs stay in the Projectile Yard sample (`Samples~/Yard`, imported under `Assets/Samples/`). Runtime simulation stays in the projectile package.
- Do not leave stray MCP test objects in the sandbox. Name probes clearly and delete them when done.
- `unity_docs` / `unity_reflect` need the `docs` tool group (`manage_tools`) before trusting API names.
- Do not use MCP to edit `Library/`, `Temp/`, `Logs/`, or `UserSettings/`.
- Do not hand-write `.unity` YAML when MCP is available.
