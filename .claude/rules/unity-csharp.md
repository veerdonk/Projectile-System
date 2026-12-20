---
paths:
  - "**/*.cs"
---

# Unity C#

- Package runtime code goes under `Packages/com.veerdonk.projectile-system/Runtime/` and its asmdef. Sandbox code stays in `Assets/`.
- Simulation types: no `MonoBehaviour`, `GameObject`, or `UnityEngine.Object` fields.
- No `UnityEditor` in runtime. No `FindObjectOfType`. No per-instance `Update`; tick via `IProjectileWorld.Tick`.
- Spawn only through the pool. No `Instantiate`/`Destroy` for instances outside pooling.
- No LINQ in `Tick` or hit/move hot paths.
- XmlDoc on public package APIs.

## Traps

- `ModifierCloner` copies only fields Unity serializes (ADR-067). A new modifier, status, or pattern that keeps per-Recipe state in a private field without `[SerializeField]` shares that reference with its copies; give it the attribute, or replace it without a null check in `IDeserializationCallback.OnDeserialization`, which every copy gets (`RandomCirclePattern.placed` does). An `if (x == null)` guard there does nothing on a copy: the field already holds the source's reference.
- A new modifier that holds a child Recipe needs its own lines in `ModifierCloner.Finish`, beside `Multiply` and `Multicast`.
- Stage loops apply modifiers through `ProjectileSimulationSystem.ApplyModifier`, which asks the proc gate (ADR-069) and lists the gated types by hand. A new loop over a stage list must call it, not `IModifier.Apply`; a new chance-driven modifier needs its own case there, and a `WouldAct` test so the gate is not asked when it would do nothing. `PreviewBeamContact` and `PredictPath` are deliberately ungated.
- `ProjectileWorld.ApplyMotionModifiers` and `RecipeAssetEditor` list modifier types by hand; a new field on a modifier must still be drawn in the inspector.
- Unity runs field initializers on `[SerializeReference]` objects whose data lacks the field.
- The hold in `Homing.Apply` needs both tests (inside the turning circle and `toTarget · travel <= 0`, ADR-066); `KinkHitscan` sets `ModifierContext.HomingKinks` after `BindContext`, and any new caller of `Homing.Apply` for a Hitscan or Beam polyline must set it too.
- `ClosestInTravelDirectionAcquisition` reads the cone and fallback from internal context (ADR-052). `HomingAcquirePoint` is the only aim point.
- `List<int>.Sort()` allocates under this Mono; `HitTargetCatalog` sorts its candidates by hand. Measure with `Is.Not.AllocatingGCMemory()` before trusting a BCL helper in a hot path.
- Any new path that enables or disables a pooled entity must keep `SimulationBridge.LiveEntities` in step (ADR-064).
- Any new physics query in `PhysicsHitQuery` must pass the `HitLayers` mask (ADR-065).
- `HitTargetCatalog(broadPhase: false)` is the linear reference for tests; `NarrowPhaseTests` counts narrow-phase tests.
- `HitTargetCatalog` and `HomingCatalog` still carry the `Compact()` leftover from phase 29.
- Known approximations: the capsule `TryPierceExit` (ADR-045), and a false return from `PredictPath` does not say lifetime or `MaxSteps` (ADR-048).
