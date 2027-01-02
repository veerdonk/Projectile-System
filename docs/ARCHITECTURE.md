# Architecture

Simulation state is **ECS components** in a package-owned Entities `World`. MonoBehaviours are thin adapters (colliders, presentation). Hits stay PhysX; views stay GameObjects. Recipes and modifiers stay managed classes. Unity Physics and Entities Graphics can replace those adapters later without rewriting Recipes, modifiers, or `IProjectileWorld`.

How to read the ECS pieces: [ECS.md](ECS.md). Decision: [DECISIONS.md](DECISIONS.md) ADR-005.

Do not add a second composition model. Stage lists are the only one ([DECISIONS.md](DECISIONS.md)).

## Layers

| Layer | Lives in | Responsibility |
| --- | --- | --- |
| Definition | ScriptableObjects / serializable data | `RecipeAsset` authors a `Recipe`: base stats + six ordered modifier lists ([DECISIONS.md](DECISIONS.md) ADR-023) |
| Simulation | Internal `IComponentData` in an isolated Entities `World` | Position, velocity, remaining lifetime, pierce/bounce remaining, interval clocks, combat stats that can change in flight. No `UnityEngine.Object` fields |
| Movement | Swappable solver | Kinematic first (Burst integrate); optional Rigidbody later |
| Hits | Query + callback pipeline | PhysX SphereCast / overlap plus published hit volumes (ADR-030); `HitInfo` events, not `OnCollisionEnter` |
| Presentation | Views bound to instance id | Mesh, trail, VFX GameObjects; may be disabled in tests |
| Pooling | Package runtime | Rent / return by Recipe id: enable/disable entities; recycle views |

## Six stage lists

Every Recipe has these lists, each ordered; modifiers in a list run in index order.

| Stage | When it runs | Typical modifiers |
| --- | --- | --- |
| `OnSpawn` | Once when the instance is created | `Multicast(n)`, `Interval(n)` |
| `OnTravel` | Once after spawn, before the first move | `Speed(n)`, `Damage(n)`, `Critical(n)`, `Mana(n)`, `Spread(n)`, `EffectRadius(n)`, `Size(n)`, `Gravity(n)`, `AreaEffect`, `GroundField` |
| `OnTick` | Every `ProjectileWorld.Tick` | `Homing(n)`, `AreaEffect` (phase 26) |
| `OnInterval` | Each time the instance’s interval elapses during flight | `Multiply(n)`, scale modifiers, `AreaEffect` (aura) |
| `OnHit` | On each hit from the pipeline | `Pierce`, `Bounce`, `Multiply` spawn, scale modifiers, `ApplyStatus`, `AreaEffect`, `GroundField` |
| `OnExpire` | When the instance is ending | `Multiply` on death, `GroundField`, `AreaEffect` (not after a hit) |

**Hit then expire:** a hit that despawns the instance runs `OnHit` first, then `OnExpire`.

**Pierce / bounce** are `OnHit` modifiers. They may **cancel despawn** (see Hit pipeline). Pierce inspects `HitInfo.Kind` (`Target` only). Bounce reflects any hit, or with `RetargetRadius` above 0 turns toward a published hit target in range whose aim point it can see from where its body met the surface, the nearest one the shot has not hit yet, else the one it hit the longest ago; the target just hit and the shooter are skipped, and on the way the body passes over ground its lower half touches (ADR-070, ADR-073). Either way a shot that bounces off the world leaves with its body clear of the surface, so a second collider just under or beside it costs no second bounce (ADR-075). Hitscan and Beam take that direction for the next segment, the `AimBeam` redraw included.

`OnTravel` is one-shot setup. Continuous steering is `OnTick`. Periodic spawn or stat scale is `OnInterval`, not `OnTravel`. `Speed(n)` (and the other scale modifiers) on `OnTravel` is the spawn-time start scale; do not put them on `OnSpawn`.

**Interval:** the seconds between `OnInterval` runs belong to the instance, not to the modifiers on the list. `Interval(n)` on `OnSpawn` sets that one period and every modifier on `OnInterval` fires on those crossings, in list order ([DECISIONS.md](DECISIONS.md) ADR-012). A Recipe with no `Interval(n)` never runs `OnInterval`. `Interval` is not a despawn clock; `LifetimeSeconds` still is.

## Recipe

```text
Recipe
  Id
  Delivery                 // Straight (default), Arc, Hitscan; Beam in phase 32
  Speed, Radius, LifetimeSeconds, Gravity
  BeamPulseSeconds         // phase 32; Beam only
  MaxRange                 // phase 40 (ADR-043); Beam / Hitscan polyline length, meters; <= 0 is 10 km
  Damage, CriticalChance, ManaCost, EffectRadius
  PresentationId
  OnSpawn[], OnTravel[], OnTick[], OnInterval[], OnHit[], OnExpire[]
```

`LifetimeSeconds` is the only despawn clock. When remaining lifetime reaches 0, run `OnExpire` and return the instance to the pool. `Despawn` (phase 32) is an explicit expire, not a second clock.

**Authoring:** `RecipeAsset` is the Unity asset ([DECISIONS.md](DECISIONS.md) ADR-023). Inspector type popups list only types with a public parameterless constructor (ADR-047). Tests and `Spawn` keep using `Recipe`. `ToRecipe()` copies stats and builds modifier instances. Multiply/Multicast children on the asset are other `RecipeAsset` references, resolved on build. Do not put `RecipeAsset` on `SpawnRequest`.

**Modifier kits:** a game may treat one Recipe as a **base** and append extras at fire time ([DECISIONS.md](DECISIONS.md) ADR-032). `ModifierKit` is a ScriptableObject of layers (`RecipeStage` + modifiers), not a second Recipe and not stats. `Recipe.Clone()`, `Append`, `ModifierKit.ApplyTo`, and `Recipe.Compose(basis, id, kits)` clone then append. Each composition needs its own `Recipe.Id` (`RecipeStore` replaces the slot when the same id is spawned again). Kits do not insert `Interval(n)` for you. Every clone copies each modifier, status, and pattern member-wise with its serialized fields, a game's own types included; `UnityEngine.Object` references and fields Unity does not serialize keep their reference (ADR-067).

**Delivery:** `Recipe.Delivery` is how the shot is delivered ([DECISIONS.md](DECISIONS.md) ADR-035, ADR-036). **Straight** is today’s kinematic SphereCast (no gravity). **Arc** is kinematic with gravity; `Spawn` calls `BallisticAim.TrySolve` when `HomingAcquirePointSet` (unreachable → no spawn). **Hitscan** is one `Radius` polyline query inside `Spawn`, then expire — no view, World ends the ray unless Bounce, Pierce n+1, Homing `n` is max degrees of kink. **Beam** (phase 32) is a live instance that pulses a polyline until lifetime or `Despawn`. `AimBeam` moves the origin and direction and redraws without raising `Hit`. Homing on a Beam curves at degrees per second along the pulse (`distance / speed`), after a first step along the muzzle, and keeps that lock across redraws while the target stays in front of the muzzle. The four-argument `AimBeam` sets the lock from the game: a set lock is kept across redraws and pulses whether or not it is in front, a Target hit drops it for the rest of that pulse only, and `default` returns to self-acquire (ADR-044). `Recipe.MaxRange` caps the total length of a Beam pulse or Hitscan query (`<= 0` is 10 km; reach is `MaxRange` + `Radius`; ADR-043). Segment cylinders are not colliders. Without Pierce a pulse stops on the first Target. Pierce n+1 is per pulse. World clips a pulse. Direct queries honor `SpawnRequest.IgnoreCollider` (ADR-037) and the `IgnoreColliders` set (ADR-041).

**Gravity:** `Recipe.Gravity` is downward acceleration in m/s², default 0 ([DECISIONS.md](DECISIONS.md) ADR-017). Burst integrates it each tick **only when Delivery is Arc** (ADR-035); `Gravity(n)` scales the instance value (ADR-018). Aim-to-point is `BallisticAim.TrySolve` (ADR-019, ADR-028): Arc `Spawn` calls it; games may still call it for barrel preview. Fast → nearly straight, barely enough on the level → ~45°. Not a baked curve and not an authored Range.

## Modifier contract

A modifier may:

- Read instance simulation state
- Mutate motion fields (velocity, speed, radius, gravity) and remaining pierce/bounce/interval
- Mutate combat stats on the instance (damage, critical chance, effect radius) and multiply spread scale
- Cancel despawn on the current hit
- Request spawns of **explicit child Recipes** (never implied inherit)
- Request status effects on the current `Target` hit (flushed as `StatusApplied` after `OnHit`, one event per request, in list order; see ADR-011)
- Request an area overlap (flushed after the stage; see ADR-016) and suppress the direct contact `Hit` / `ApplyStatus`
- Request a lingering ground field (flushed after the stage; see ADR-022)

A modifier may not:

- Touch Unity objects, presentation, or the pool directly
- Call `Instantiate` / `Destroy`
- Subscribe to Unity messages

Magnitude meaning is per modifier (count vs strength vs scale) as in [REQUIREMENTS.md](REQUIREMENTS.md).

**Child Recipes:** each spawn modifier carries the Recipe to spawn. Phase 1 `OnHit` spawn takes that Recipe in the modifier. Later modifiers decide their own copy rules; default remains “explicit Recipe, no inherit.”

**Multicast:** `Multicast(n)` on `OnSpawn` requests `n-1` extra instances from an explicit sibling Recipe. By default extra instances do **not** run `Multicast` again: the spawn path skips it for them, so a sibling Recipe that carries one cannot explode. `Recipe.MulticastGenerations` buys further generations, counted down per extra so a chain always terminates ([DECISIONS.md](DECISIONS.md) ADR-007). `Recipe.MultiplyGenerations` is the same budget for `Multiply` children, which likewise do not inherit multiply by default.

**Prewarm:** `Prewarm(recipe, count)` also prewarms the Recipes those modifiers chain into, using the same generations ([DECISIONS.md](DECISIONS.md) ADR-008). Do not hand-prewarm the children as well. Directions for all `n` slots, the original included, come from an `IMulticastPattern` ([DECISIONS.md](DECISIONS.md) ADR-006); v1 ships `RandomConePattern`; phase 45 serializes the pattern and its half-angle and adds `GridMulticastPattern`, which aims slot `i` at the designer grid's cell `i + 1` and sends slots past the cells straight ahead ([DECISIONS.md](DECISIONS.md) ADR-050).

**Multiply spread:** `Multiply` authors `Spread`. Square / Circle / RandomCircle read it as **meters** between adjacent pips (`0` stacks); children keep travel direction, or the hit normal on a hit that is not pierced through ([DECISIONS.md](DECISIONS.md) ADR-015). A Target or Basic hit with Pierce charges still left spawns those children past that body along the travel direction captured at the start of the hit. List order of Pierce and Multiply does not change that. When the charges are already spent, children leave along the normal. An authored grid (`GridMultiplyPattern` from `MultiplyPatternAsset`) places with its own **Spacing** (meters between cell centers; `<= 0` stacks) and reads `Spread` as the cone **half-angle in degrees** of the farthest numbered cell from the geometric center (`<= 0` keeps every child parallel) (ADR-038). `Spread(n)` scales the instance copy of `Multiply.Spread` (meters or degrees, depending on the pattern). The original shot is not jittered. `Multiply.Direction` `Up` sends every child along world up and lays the pattern out around up, its top row along the parent's horizontal travel; the off-surface push stays along the hit normal, and on a hit that is not pierced an offset into the surface is flattened onto the hit plane. `Multiply.LockRange` spreads spawn homing locks over the candidates near the split: child `i` locks the `i mod m`-th nearest, the parent's hit target last (ADR-053).

**Views:** the pool asks `IProjectileViewFactory` for a GameObject view from `Recipe.PresentationId` ([DECISIONS.md](DECISIONS.md) ADR-021). Default is a sphere primitive. Hits stay SphereCast of `Radius`; the mesh is not the collider. Hitscan creates **no** view (ADR-035). Beam uses a primitive **cylinder per polyline segment** (ADR-036); sample red via `PresentationId`. Ground-field disks use a separate `IGroundFieldViewFactory` (ADR-026); default is a thin cylinder. A game prefab is not rescaled.

**Area effect:** `AreaEffect` on `OnHit` / `OnTravel` / `OnInterval` / `OnTick` / `OnExpire` overlaps Targets in instance `EffectRadius` ([DECISIONS.md](DECISIONS.md) ADR-016, ADR-031). Area damage is on the modifier. Interval and OnTick are auras on the live instance (OnTick overlaps every Tick). OnExpire bursts once at the expire position on Lifetime, HitscanEnd, and `Despawn`, never after a hit, and ignores occupancy (ADR-051). Direct contact can be suppressed. Overlap includes `IDamageable` colliders **and** published hit volumes (ADR-030). `occupancy` (default false) replaces pulses with `HitSource.OccupancyEnter` / `OccupancyExit` (ADR-031).

**Ground field:** `GroundField` on `OnHit` / `OnExpire` / `OnTravel` plants a lingering disk, or a rectangle or sector pointed along the shot's horizontal travel (`GroundField.Shape`, ADR-062) ([DECISIONS.md](DECISIONS.md) ADR-022), horizontal at Y = 0 or across the game's ground plane (ADR-058). Size, lifetime, damage, optional status, and pulse period are on the modifier. The disk is not a Recipe and has no stage lists. `IHitQuery.OverlapDisk` tests the distance in the field's plane and, with `HeightMargin`, the Target's foot height above or below it (colliders and published volumes, ADR-030). The plane comes from `IProjectileWorld.GroundFieldSurface` at plant time, or Y = 0 with normal up (ADR-058); pulses reuse Area `Hit` / `StatusApplied`. `occupancy` (default false) replaces those pulses with enter/exit (ADR-031). Views come from `IGroundFieldViewFactory` (ADR-026).

**Proc gate:** with `IProjectileWorld.ProcGate` set, the stage loops ask it for a whole number of procs (ADR-069); the package draws nothing. `AreaEffect`, `GroundField`, `Multiply`, and `ApplyStatus` are asked each time their list runs and they would act, and apply that many times (0 skips); `Multiply` applies once with `Count × n` children laid out in one pattern, a grid stopping at its last numbered cell (ADR-071). `Pierce` and `Bounce` are asked only when the hit would spend a charge: 0 as if none were left, 1 spends one, 2 or more passes or bounces keeping it. `Multicast` is asked once per spawn and fires `max(Count, 1) + n - 1` shots, the original always. Nothing else is asked, nor `PredictPath` or the `AimBeam` redraw. The question carries the instance, the modifier, the stage, the hit, and the Multiply depth (0 for a `Spawn`, +1 per Multiply generation; Multicast extras and `RequestSpawn` children keep their parent's). Occupancy `AreaEffect` state is keyed per modifier in its list; a set no request kept in a flush of its channel raises its exits and is dropped.

## Hit pipeline

Kinematic movement casts along the step (PhysX SphereCast / overlap **and** published hit volumes, ADR-030). Of the contacts the body already touches when the step starts, the one whose surface is nearest its centre is the hit, a collider before a volume on a tie. Each contact produces:

```csharp
enum HitKind { Target, World }

enum HitSource { Direct, Area, OccupancyEnter, OccupancyExit } // ADR-031

enum ProtectionLevel { None, Basic, Strong }

struct HitInfo
{
    ProjectileId InstanceId;
    HitKind Kind;
    HitSource Source;       // Direct = contact; Area = pulse; OccupancyEnter/Exit = ADR-031
    ProtectionLevel Protection; // None, Basic, or Strong (ADR-020)
    Vector3 Point;
    Vector3 Normal;
    // TargetId is a sandbox/game id; package stores it opaquely
    float Damage;           // Direct: instance value sampled at contact. Area: AreaEffect.Damage or GroundField.Damage
    float CriticalChance;   // 0 or more, may exceed 1; package does not roll
    float EffectRadius;     // instance value; AreaEffect overlaps this radius (GroundField uses its own radius)
    HitOutcome Outcome;     // ADR-039. Direct: Ended / Pierced / Bounced / Continued. Area, occupancy, ground: None
    bool Inner;             // ADR-072. A contact inside the target, named by InnerContacts; false for the surface hit
    int InnerId;            // the game's InnerContact.Id
}
```

- `Target` — `IDamageable` collider **or** a published hit volume (ADR-030). Default: raise Direct `Hit` after `OnHit` unless suppressed, despawn unless `Pierce` or `Bounce` cancels despawn. Bounce still raises Direct `Hit` so dummy HP drops. `ApplyStatus` may also request a status; that is raised as `StatusApplied` **after** the `OnHit` list, not on `Hit`. `AreaEffect` may add Area Hits after that. `GroundField` may plant a disk at `Hit.Point` (on the `GroundFieldSurface` ground, else Y snapped to the ground plane)
- **Inner contacts** (ADR-072): after a Direct Target hit that Pierce passed and that did not bounce, and after its events, `InnerContacts` is asked for the next contact inside the target, and again after each. A contact raises a Direct `Hit` with `Inner` set and runs only `Pierce`, through the proc gate; with none left the shot, or the Hitscan or Beam line, ends there. The `AimBeam` redraw asks too, raising nothing; `PredictPath` does not
- `World` — environment. Default: despawn unless `Bounce` cancels despawn and reflects velocity around `Normal` (or retargets, ADR-070). `ApplyStatus` ignores World. `AreaEffect` on a World hit still overlaps nearby Targets. `GroundField` on a World hit still plants at `Hit.Point` (on the `GroundFieldSurface` ground, else Y snapped to the ground plane)
- `Protection = Basic` — `OnHit` still runs (pierce and bounce consume; pierce also applies when Kind is World). `AreaEffect` still runs. `GroundField` still plants. No `ApplyStatus` for this contact. Direct `Hit` is raised with `Protection = Basic` (game/sandbox skip HP)
- `Protection = Strong` — despawn with no Direct `Hit`, no `OnHit`, no `OnExpire`. `Expired` still fires. No field is planted
- Projectile-vs-projectile: ignore until an ADR.
- `IgnoreCollider` (ADR-037): Direct overlap and sweep skip that collider until the instance body no longer overlaps it. Not a hit. After clear, a later contact is a normal hit.
- `IgnoreColliders` (ADR-041): a copied set of colliders skipped for the whole shot life by Direct, `Overlap`, and `OverlapDisk`. Not a hit. Multicast, Multiply, and `RequestSpawn` children copy the set; a ground field keeps its own copy.
- `IgnoreTarget` (ADR-046, with `IgnoreTargetSet`): Direct overlap and sweep skip that published hit target until the instance body no longer overlaps it; a Beam re-arms it each pulse. Not a hit. Children copy it. Homing never acquires it. Area and ground queries still see it.

The package does **not** apply HP, roll crits, spend mana, or tick DoT. Direct contact `HitInfo` is sampled before `OnHit` and raised after that list (ADR-016) so `AreaEffect` can suppress it; sampled damage still ignores OnHit `Damage(n)` on this contact. Sandbox listens to `Hit` for dummy health (`Hit.Damage`) when `Protection == None`, and to `StatusApplied` to call `IStatusReceiver.Apply`. Size is `Radius`. `Recipe.ManaCost` is the authored fire-time cost; `Mana(n)` scales the instance copy. `EffectRadius` is the `AreaEffect` overlap radius. A `GroundField` disk uses the modifier’s own radius and lifetime.

## Public API sketch

Names are locked until an ADR. Implement these, do not invent `ProjectileManager` / `ProjectileSystem` as a second façade.

```csharp
struct SpawnRequest
{
    Recipe Recipe;
    Vector3 Position;
    Vector3 Direction;
    HomingTarget HomingTarget; // optional initial lock; skips acquire (ADR-009, ADR-010)
    bool HomingAcquirePointSet; // ADR-033 / ADR-035; game copies a world aim point (not mouse).
    Vector3 HomingAcquirePoint; // Homing first lock; Arc Spawn loft target; Hitscan / Beam aim. No second AimPoint field.
    Collider IgnoreCollider; // ADR-037. Direct skip until the shot body no longer overlaps it. Null = today.
    IReadOnlyList<Collider> IgnoreColliders; // ADR-041. Copied at Spawn; skipped for the whole shot life. Null/empty = none.
    bool IgnoreTargetSet; // ADR-046. When true, Direct skips IgnoreTarget until clear; Homing never locks it.
    TargetId IgnoreTarget; // The shooter's published hit target.
    ShieldResponse ShieldResponse; // ADR-061. Break (default) or Bounce when the shot crosses a shield sphere inward. Copied by package-made spawns.
}

struct ProjectileId { /* opaque handle */ }

enum Delivery { Straight, Arc, Hitscan, Beam } // Beam is phase 32 (ADR-036)

interface IProjectileWorld
{
    ProjectileId Spawn(in SpawnRequest request);
    bool PredictPath(in SpawnRequest request, in PathPrediction settings, List<Vector3> points, out PathHit hit); // ADR-048. Straight / Arc only; no spawn, no events.
    // Arc + HomingAcquirePointSet: TrySolve; unreachable → default id, no Expired (ADR-035).
    // Hitscan: polyline query inside Spawn, then pool (Hit events already raised).
    void Tick(float dt);
    void Despawn(ProjectileId id); // phase 32. OnExpire + pool. Unknown / pooled = no-op.
    void AimBeam(ProjectileId id, Vector3 position, Vector3 direction); // phase 32. Redraw, no Hit. Lock unchanged.
    void AimBeam(ProjectileId id, Vector3 position, Vector3 direction, HomingTarget target);
    // ADR-044, phase 40. Same redraw, and replaces the Beam's lock. default = self-acquire. Other deliveries no-op.
    void SetHomingCandidate(TargetId id, Vector3 position);
    void RemoveHomingCandidate(TargetId id);
    void SetHitTarget(TargetId id, Vector3 position, float radius, ProtectionLevel protection = None);
    // ADR-030 / ADR-031. radius<=0 removes. Homing reads this pose. Same id as SetHomingCandidate is one candidate.
    void SetHitTarget(TargetId id, Vector3 bottom, float radius, float height, float homingHeight, ProtectionLevel protection = None);
    // ADR-045, phase 41. Upright capsule, height includes caps. Hits test the capsule; Homing reads bottom + homingHeight.
    void RemoveHitTarget(TargetId id);
    IGroundFieldSurface GroundFieldSurface { get; set; } // ADR-058. Ground point and normal for GroundField plants; null is Y = 0, up
    LayerMask HitLayers { get; set; } // ADR-065, phase 59. Layers whose colliders shots, area, ground, and PredictPath queries can hit; default every layer
    IModifierProcGate ProcGate { get; set; } // ADR-069. How many times a chance-driven modifier applies per trigger; null = once
    IInnerContactSource InnerContacts { get; set; } // ADR-072. Further contacts inside a pierced target; null = none
    int AddShieldSphere(Vector3 center, float radius);   // ADR-061, phase 55. One-way: an inward crossing of the shot's centre stops it; 0 = rejected
    void RemoveShieldSphere(int id);
    event Action<HitInfo> Hit;
    event Action<ExpireInfo> Expired;
    event Action<StatusInfo> StatusApplied; // after OnHit / area / ground-field flush (ADR-011, ADR-016, ADR-022)
    event Action<SpawnInfo> Spawned;        // ADR-039. Every live instance, game or package-made. Before its first HomingLocked / Hit / Expired
    event Action<HomingLockInfo> HomingLocked; // ADR-039. Assigned at spawn (after Spawned), acquired, re-acquired. Not while kept
    event Action<GroundFieldInfo> GroundFieldPlanted;      // before the immediate pulse (ADR-040)
    event Action<GroundFieldPulseInfo> GroundFieldPulsed;  // every pulse, empty or not, after that pulse's Area Hits
    event Action<GroundFieldInfo> GroundFieldEnded;        // lifetime out (Expired) or world Dispose (Disposed)
    event Action<AreaBurstInfo> AreaBurst;                 // every AreaEffect overlap, before its Area Hits; occupancy once
    event Action<ShieldBlockInfo> ShieldBlocked;           // ADR-061. At the crossing; before Expired (Blocked) on a break
}

struct ShieldBlockInfo { ProjectileId InstanceId; int ShieldId; Vector3 Position; Vector3 Normal; HitOutcome Outcome; } // Ended or Bounced
enum ShieldResponse { Break, Bounce } // SpawnRequest.ShieldResponse, copied by package-made spawns

struct SpawnInfo { ProjectileId InstanceId; ProjectileId ParentId; SpawnCause Cause; Vector3 Position; Vector3 Direction; Recipe Recipe; }
enum SpawnCause { Game, Multicast, Multiply, Other }

interface IModifierProcGate { int Procs(in ModifierProc proc); } // ADR-069. Game rolls; below 0 is 0
readonly struct ModifierProc { ProjectileId InstanceId; IModifier Modifier; RecipeStage Stage; bool HasHit; HitInfo Hit; int MultiplyDepth; }

interface IInnerContactSource { bool TryNext(in InnerContactQuery query, out InnerContact contact); } // ADR-072. Asked after each contact's Hit
readonly struct InnerContactQuery { HitInfo Last; Vector3 Direction; float Radius; int Index; bool Redraw; }
struct InnerContact { Vector3 Point; Vector3 Normal; int Id; } // raised as Hit with Inner = true, InnerId = Id

struct ExpireInfo { ProjectileId InstanceId; Vector3 Position; Vector3 Direction; ExpireReason Reason; } // pose read before the view is released
enum ExpireReason { Lifetime, Hit, Absorbed, Despawned, HitscanEnd, Other, Blocked }

enum HitOutcome { None, Ended, Pierced, Bounced, Continued }

struct HomingLockInfo { ProjectileId InstanceId; TargetId TargetId; Vector3 Position; HomingLockKind Kind; }
enum HomingLockKind { Assigned, Acquired }

struct StatusInfo
{
    ProjectileId InstanceId;
    TargetId TargetId;
    IStatusEffect Effect;
}

interface IDamageable { TargetId TargetId { get; } } // HitKind.Target on colliders; package does not apply HP
// Published volumes (ADR-030) are also Target, with no collider.

interface IProjectileProtection { ProtectionLevel Level { get; } } // Basic / Strong; ADR-020

interface IStatusEffect { string Id { get; } }

interface IStatusReceiver { void Apply(IStatusEffect effect); }

interface IMultiplyPattern
{
    // World offset from parent/hit for child index of count.
    // Plane perpendicular to forward.
    // Procedural: spread is meters (0 → zero offset). Grid: uses Spacing; spread unused here.
    Vector3 GetOffset(ModifierContext context, Vector3 forward, float spread, int index, int count);

    // Child travel direction. Procedural: return forward.
    // Grid: rotate toward that cell so the farthest numbered cell is `spread` degrees off forward (0 → forward).
    Vector3 GetDirection(ModifierContext context, Vector3 forward, float spread, int index, int count);

    // How many children Multiply actually spawns. Procedural: requested. Grid: min(requested, numbered cells).
    int ResolveCount(int requested);
}

class MultiplyPatternAsset : ScriptableObject
{
    // Create > Projectile > Multiply Pattern. Square N×N (default 3, min 2). Numbered cells 1..k. Spacing meters.
}

class GridMultiplyPattern : IMultiplyPattern
{
    // Serializable copy of an asset (Spacing + cell numbers). Live Recipe does not alias the SO.
}

class GridMulticastPattern : IMulticastPattern
{
    // ADR-050. Copy of a GridMultiplyPattern + Spread (degrees). Slot i → cell i + 1; past the cells → forward.
    GridMultiplyPattern Grid { get; }
    float Spread { get; set; }
}

static class BallisticAim
{
    // Direction so speed+gravity pass through target. Always the flatter (shorter-time) root.
    // Fast → nearly LOS; level min speed → ~45°. false = unreachable. Does not simulate.
    // Arc Spawn calls this when HomingAcquirePointSet (ADR-035). Games may still call it for barrel preview.
    bool TrySolve(Vector3 origin, Vector3 target, float speed, float gravity, out Vector3 direction);
}

interface IProjectileViewFactory
{
    ProjectileView Create(Recipe recipe, Transform poolParent);
}

interface IGroundFieldSurface
{
    bool TryGetGround(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal); // ADR-058. false = Y = 0, up
}

interface IGroundFieldAreaSurface : IGroundFieldSurface
{
    bool TryGetGround(Vector3 point, float radius, out Vector3 groundPoint, out Vector3 groundNormal); // ADR-059. Called instead when implemented
}

interface IGroundFieldViewFactory
{
    ProjectileView Create(float radius, string presentationId, Transform poolParent);
}

[Flags]
enum RecipeStage { OnSpawn = 1, OnTravel = 2, OnTick = 4, OnInterval = 8, OnHit = 16, OnExpire = 32 }

[AttributeUsage(AttributeTargets.Class)]
sealed class ModifierStageAttribute : Attribute
{
    RecipeStage Stages { get; }
}

class RecipeAsset : ScriptableObject
{
    // Same stats as Recipe. Six SerializeReference IModifier lists.
    // Multiply/Multicast child slots are RecipeAsset refs.
    Recipe ToRecipe();
}

class Recipe
{
    // Stats + six lists as in the Recipe block above.
    Recipe Clone(); // deep copy; same Id until the caller changes it
    void Append(RecipeStage stage, IModifier modifier);
    static Recipe Compose(Recipe basis, string id, params ModifierKit[] kits);
}

struct ModifierKitLayer
{
    RecipeStage Stage; // exactly one of the six
    IModifier[] Modifiers;
}

class ModifierKit : ScriptableObject
{
    // Create > Projectile > Modifier Kit. No stats. ADR-032.
    ModifierKitLayer[] Layers;
    void ApplyTo(Recipe recipe); // clone-append; does not change Recipe.Id
}
```

Sandbox fire button / sample turret calls `Spawn`. A single sandbox driver calls `Tick` (for example from one `Update`). Instances do not have their own `Update`. `ProjectileWorld` is `IDisposable` (dispose the Entities `World`). Play Mode demo: turret + preset dropdown + recipe sheet in `Samples~/Yard/` ([DECISIONS.md](DECISIONS.md) ADR-024, ADR-029). Phase 21.b can Add/Remove modifiers on that working copy (ADR-027); it still does not write the `RecipeAsset`. Runtime has no camera, input, or HP.

## Invariants

- After return to the pool, an instance must not tick, hit, or raise events
- Spawn never uses `Instantiate` outside the pool
- Presentation / views must not write simulation state
- Modifiers in a list run in list order. `CancelDespawn` does not skip the rest of that list (so `Bounce` and `Multiply` on the same `OnHit` list both run)
- An instance that cancelled despawn stays live and still runs `OnTick` on later ticks (so `Pierce` then `Homing` compose: the next tick can drop the pierced dummy and acquire another)
- Simulation components have no `MonoBehaviour`, `GameObject`, or other `UnityEngine.Object` fields
- The simulation `World` is package-owned, not `DefaultGameObjectInjectionWorld`, and is not ticked from the Player Loop
- No `FindObjectOfType` (or equivalent global search) in the runtime package
- Deterministic given the same Recipe, spawn pose, `dt` sequence, seed, homing candidate catalog, and published hit catalog (interval spread may use a seed on the world)

## Folder map

```text
Packages/com.veerdonk.projectile-system/
  Runtime/     façade, recipes, modifiers, pooling, PhysX query  (asmdef `Veerdonk.ProjectileSystem`)
  Runtime/Ecs/ internal components, RecipeStore, systems
  Editor/      RecipeAsset inspector (ADR-023); ModifierKit inspector (ADR-032); MultiplyPatternAsset grid (ADR-038)
  Tests/Runtime    Play Mode tests (asmdef `Veerdonk.ProjectileSystem.Tests`)
  Tests/Editor     Edit Mode tests (asmdef `Veerdonk.ProjectileSystem.Editor.Tests`)
  Samples~/Yard/   UPM sample (ADR-029): turret yard, presets, dummy HP, and its Edit Mode tests under `Editor/`. Hidden until Import
Assets/        host project only (settings and input actions; the imported sample copy is gitignored)
docs/          this spec
AGENTS.md      change request workflow (repo root)
```

Package id `com.veerdonk.projectile-system`, namespace `Veerdonk.ProjectileSystem` (ADR-025). Versions and the API each one added are listed in the package [CHANGELOG.md](../Packages/com.veerdonk.projectile-system/CHANGELOG.md), not here.

New Runtime folders (for example `Runtime/Modifiers/`) need an ADR if they are a new pattern; adding files under an existing agreed folder does not.

## Unity implementation constraints

- Central `IProjectileWorld.Tick`; no per-instance `Update`
- 3D PhysX queries for hits
- Pooling required from phase 1
- Input System and URP stay in the host project / sample, not Runtime
- Runtime package: no `UnityEditor` namespace, no camera / input / UI

## Hybrid ECS (ADR-005)

- Live instances are entities with blittable components; `Tick` updates a package-owned `World`
- Burst: lifetime and kinematic candidate position only
- Hits: 3D PhysX via `IHitQuery` **and** published hit volumes (ADR-030; not Unity Physics)
- Views: GameObject `ProjectileView` (not Entities Graphics)
- Recipe / `IModifier` stay managed; entity holds `RecipeIndex`
- Do **not** add Unity Physics, Entities Graphics, baking, or Player Loop bootstrap without an ADR
- Map for readers new to ECS: [ECS.md](ECS.md)

## Tests

- Edit Mode tests (`Tests/Editor`) for simulation, modifiers, despawn rules, published hit volumes, events, `RecipeAsset.ToRecipe`, stage catalogs, and PhysX queries against real colliders (`PhysicsTestScene` creates and removes the objects)
- Play Mode tests (`Tests/Runtime`) only where the runtime branches on `Application.isPlaying`: pooled views and ground-field views
- The sample's own Edit Mode tests live in `Samples~/Yard/Editor`
- The test classes are the inventory; no document lists them
- “Looks right in the Editor” is not acceptance for simulation. Inspector Add-menu filtering is proven by catalog tests plus a human check (ADR-023)
