# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/)
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.33] - 2027-01-01

### Fixed

- A `Bounce` off the world that turns to no target, or has no `RetargetRadius`, left with its body partly in the surface when the shot came in at a shallow angle. A second collider just under or beside the one it hit, such as a ground plane under floor tiles or the next tile, then stopped it on its next step, until its bounces were gone (ADR-075, veerdonk/Projectile-System#136, game card veerdonk/UntitledTowerGame#2005). It now leaves from where its body met the surface, a radius and 5 mm off the point it touched, as a bounce that turns to a target does since 0.2.30. Before, it left from a radius and 1 cm (a Beam 8 cm) along its new direction. The same holds for Straight, Arc, Hitscan, and Beam, and for the `AimBeam` redraw. A reflected or turned shot that a `Size` after the `Bounce` grew leaves clear with its new radius. Direction, speed, and the one bounce spent are unchanged, and so are a bounce off a target, a bounce that turns to a target (but for a shot that `Size` grew), and a real second surface such as the wall in a corner, which still spends a bounce. A drawn Beam now steps off the world by about its own radius where it reflects. No public API.

### Tests

- `BounceTests`: a shot 15, 30, and 50 degrees down onto a box or a concave mesh over a ground plane, and onto two level tiles, spending one bounce and still flying 5 m on; its next hit on a wall 8 m on, for every `Delivery`; a level shot that touches the floor; no bounce ending at the floor; a wall 0.6 m on with one and with two bounces; the `AimBeam` redraw; the start off a World and off a Target hit on a floor, a wall, and a ceiling; `Size` before and after `Bounce`; and a reflected shot hitting the target it pierced again.

## [0.2.32] - 2027-01-01

### Changed

- **Behavior change:** `Homing` on an Arc that gravity curves allows for the fall still to come (ADR-074, veerdonk/Projectile-System#134, game card veerdonk/UntitledTowerGame#1999). It turned the shot straight at its target, which took away the height the shot was launched with, so a shot that would have hit without `Homing` could land short with it. It now turns, at most at its turn rate as before, toward the direction whose fall passes through the steering position at the shot's present speed and gravity, and of the two such directions toward the one nearer to its travel, so a high lob stays a lob; the steeper one only when its flight fits in the lifetime left. A position out of reach at that speed is still turned straight at, and so is one whose fall is too small to solve for (almost no gravity, or under a millisecond away); one that only the ticks' own error puts out of reach (about 0.35 m at 15 m/s and 60 ticks) gets the direction of the longest reach. A target exactly behind a level shot, and the target of an Arc child that `Multiply` sends straight up (`MultiplyDirection.Up`), is reached over the steeper arc, so later than before. Locks, acquisition, the turning circle rule (ADR-066), Straight, Hitscan, and Beam, an Arc without gravity, and an Arc without `Homing` are unchanged. No public API.

### Tests

- `HomingArcTests`: an aimed Arc that hits a standing target without `Homing` also hits it with it, flat and as a high lob, at every half meter it reaches, at 10 to 360 degrees per second and three tick lengths; a lob keeping its height; no turn in a tick larger than gravity's own, also where a lob passes the edge of reach; a lob that would outlive the shot; almost no gravity; a target less than a millisecond away, straight above, or straight below; the next target after a pierce, after a bounce, and for a `Multiply` child; a low target aimed at on the ground; aims that are off; a target out of reach; the turning circle; the `Gravity` modifier; Straight, an Arc without gravity, and an Arc without `Homing` flying as before; Hitscan and Beam not reading the Recipe's gravity; and no allocation per tick.
- `BallisticAimTests`: the arc nearer to travel, the flat one when the other does not fit in the lifetime left, the longest reach just out of reach, none farther out, without gravity, or with a fall too small to solve for, and never a direction that is not finite.

## [0.2.31] - 2026-12-30

### Fixed

- A shot that at the start of a step touched both a collider and a published target, with the target's surface nearer to its centre, reported a `World` hit at (0, 0, 0), and its explosion, ground field, or `Multiply` children appeared there (veerdonk/Projectile-System#132, game card veerdonk/UntitledTowerGame#1821). It now hits the target at its surface, as ADR-030 says; a collider that is nearer or equally near still wins, at its own point. The same holds for Straight, Arc, Hitscan, and Beam. No hit carries Unity's zero point for a collider the shot already touched.
- A shot flying level that touched a terrain or concave mesh floor hit it at the shot's own centre with a normal against its travel. It now hits the floor's point straight below, with the floor's normal, so a plain `Bounce` there goes on along the floor, as on a box, instead of straight back.
- The distance to the face of a terrain or concave mesh, no longer the longer way along the shot's travel, decides between it and a target or another collider the shot touches. A steep side of such a collider that the shot's line misses still counts as a full radius away.

### Tests

- `HitArbitrationTests`: a shot touching a floor and a nearer volume, a nearer floor and a volume, and a floor alone, on every `Delivery` and away from the world origin; the same floors as a concave mesh, level, uphill, downhill, and under a descending shot; a volume less than 0.1 mm ahead of a touched floor; the explosion's centre; a pierced volume and then the floor at its own point; and a touch on a tilted box that only the cast sees.

## [0.2.30] - 2026-12-22

### Changed

- **Behavior change:** a `Bounce` with a `RetargetRadius` turns toward a target the shot has not hit yet, nearest first, and only then toward the ones it hit, the longest ago first (ADR-073, game card veerdonk/UntitledTowerGame#1660). Before, it took the nearest one but the target just hit, so two bounces went back and forth between two targets with a third in range. Range, the target just hit, and the shooter work as before, and with no candidate the shot still reflects. A Direct hit counts as hit by the shot, a pierced one included; area damage does not. A spawned child (`Multiply`, `Multicast`, `RequestSpawn`) starts with what its parent had hit and keeps its own order from there. Each Beam pulse starts afresh, and the `AimBeam` redraw draws the pulse's path.

### Fixed

- A shot that a `Bounce` turned toward a target ended at once when the ground was made of more than one collider, for example floor tiles over a ground plane: it left the hit point with its lower half in the ground, and only the collider it had hit was skipped. A turned shot now leaves from where its body met the surface, a radius and 5 mm off the point it touched, and its sight test starts there too. Toward an aim point lower than that over the surface it flies level instead of sinking into the ground, and a target whose aim point its body is already at is skipped (ADR-073).
- On its way a turned shot passes over ground that its lower half touches on a face of at most 60 degrees while its centre's line clears it (a swell, a kerb, a tile edge), up to twice the distance to the target's aim point, also after a hit it pierces. A wall, a steep rock, a ceiling, a prop beside it, and ground that rises into the centre's line still stop it, as does a collider with an `IProjectileProtection` level. An Arc still turns without a ballistic solve, so it reaches only a target near enough for its gravity: at 15 m/s and 9.81 m/s², about 7 m for an aim point 1 m up.

### Tests

- `BounceRetargetTests`: a third target before the first again on Straight, Arc, and Hitscan, the longest ago hit next once all were hit, an unhit target out of range or sight, a pierced target counting and area damage not, a `Multiply` child, a new shot, each Beam pulse with its `AimBeam` redraw, and on PhysX tiles over a plane: a floor hit reaching a low and a high aim point on Straight, Hitscan, and Beam, an Arc with gravity reaching a near target and not a far one, a target hit low over the floor, a target running away, a target pierced on the way, a raised tile edge and a step of a few millimetres, a seam 0.5 to 3 m from the hit point on the flat and uphill, uneven ground of one mesh, a steep rock beside the line, a floor and wall of one mesh, a wall end the shot scraped, a target left through or grazed in steps of 5 mm, a shot straight down through an enemy, a 25 degree hill of flush pieces or of two blocks left uphill, downhill, and across, a hill that rises over the centre's line, a low prop beside the shot, a wall the body touches, a wall raised after the bounce, a wall of the ground's own mesh on a long cast and on a Hitscan bent by Homing, a shield reflecting the shot, the pass ending at twice the distance, and no allocation.

## [0.2.29] - 2026-12-22

### Added

- `IProjectileWorld.InnerContacts` (`IInnerContactSource`, default null), `InnerContactQuery`, and `InnerContact` (ADR-072, veerdonk/Projectile-System#128, game card veerdonk/UntitledTowerGame#1600). After a Direct hit on a Target that the shot pierced without bouncing, and after that hit's events, the package asks for the next contact inside the target, and again after each contact. Each contact raises a Direct `Hit` on the same target and uses `Pierce` as a hit on another target would, `ProcGate` included; the rest of the OnHit list does not run for it. With no charge left the shot ends at the contact: `Expired` and OnExpire are there, and a Hitscan's or Beam's line stops there, on the `AimBeam` redraw too. Nothing changes when it is null.
- `HitInfo.Inner` and `HitInfo.InnerId`, which tell such a contact from the surface hit.

**Implementers:** `IProjectileWorld` has a new member. A class of your own that implements it needs `InnerContacts`.

### Tests

- `InnerContactTests`: contacts in order with their number, point, and outcome, the shot ending at the contact with no charge left, none asked leaving the charges, asked after `Hit`, the gate answering 0, 1, and 2, nothing asked for an ended, bounced, or World hit, a handler retiring the shot, an explosion that replaces the direct hit asking once, OnExpire children at the contact, an `AimBeam` redraw inside another shot's hit, points clamped to the line, non-finite points, the contact cap, `MaxRange`, a shield, Hitscan, Beam pulse and redraw, `PredictPath`, and no allocation.

## [0.2.28] - 2026-12-21

### Changed

- **Behavior change:** a `Multiply` the proc gate answers n for applies once with `Count × n` children laid out in one pattern, as a Multiply with that Count would, instead of n copies of the same pattern on top of each other (ADR-071, game card veerdonk/UntitledTowerGame#1631). `SquarePattern` and `CirclePattern` use their larger layouts, `RandomCirclePattern` places every child in the same disk apart from the others, and `GridMultiplyPattern` takes the next numbered cells and stops at the last one (its cone spreads over the farthest cell in use). `LockRange` locks rotate over all `Count × n` children. An answer of 1, or no gate, is unchanged; 0 spawns nothing.

### Tests

- `ModifierProcGateTests`: two procs of a Square and a Circle Multiply matching a Multiply of twice the Count at distinct positions, a RandomCircle placing every child apart, a grid taking the next numbered cells and stopping at the last, one proc keeping the ungated layout, zero procs spawning nothing, and locks rotating over every child.

## [0.2.27] - 2026-12-20

### Added

- `Bounce.RetargetRadius` (meters, default 0) and `Bounce(int count, float retargetRadius)` (ADR-070, veerdonk/Projectile-System#124). With a finite radius above 0, a bounce on a World or Target hit turns the shot, at its current speed, toward the nearest target published with `SetHitTarget` (sphere or capsule) whose aim point, the point Homing steers to, is within the radius of the hit point in 3D and in sight of it, instead of reflecting. The target just hit and the shot's `SpawnRequest.IgnoreTarget` are skipped; a target hit earlier can be picked again. Only PhysX colliders on `HitLayers` that are not triggers, not `IDamageable`, not projectile views, and not in the shot's `IgnoreColliders` block the sight line; other targets and shield spheres do not. With no candidate in range or in sight the shot reflects as before. The charge is spent either way, and a proc gate answer of 2 or more turns the shot keeping it. Arc turns without a ballistic solve and keeps its gravity; Hitscan and Beam start their next segment toward the target, and the `AimBeam` redraw draws the same path. Collider-only targets, homing-only poses, and targets whose aim point is not finite are not candidates. The lookup uses the hit-target catalog's broad phase and allocates nothing. 0 behaves exactly as before.

### Tests

- `BounceRetargetTests`: World and Target hits turning toward the nearest target at the shot's speed, the target just hit and the shooter skipped, a target hit earlier picked again, 3D distance to the aim point and a capsule's homing height, ties in publish order, out of range and out of sight reflecting, the next candidate in sight, Pierce with Bounce, a gated bounce keeping its charge, Arc keeping gravity, Hitscan and Beam (pulse and `AimBeam` redraw), PhysX sight blocked by a wall and by the wall just hit but not by a target collider, non-finite aim points skipped, the broad phase matching the linear scan, and no allocation per bounce.

## [0.2.26] - 2026-12-20

### Added

- `IProjectileWorld.ProcGate` (`IModifierProcGate`, default null): the game decides how many times a modifier applies on each trigger, and the package draws nothing (ADR-069, veerdonk/Projectile-System#123). The question, `ModifierProc`, names the instance, the modifier (the Recipe's own object), the stage, the hit when there is one, and the instance's Multiply depth (0 for a `Spawn`, 1 for its `Multiply` children, 2 for theirs; Multicast extras and `RequestSpawn` children keep their parent's). `AreaEffect`, `GroundField`, `Multiply`, and `ApplyStatus` are asked each time their stage runs and they would act (not, for example, an `ApplyStatus` on a World hit or an `AreaEffect` on OnExpire after a hit), and apply that many times: 0 skips, 2 gives two bursts, two fields, two sets of children, or two status requests. `Pierce` and `Bounce` are asked when a hit would spend a charge: 0 ends the shot as if none were left, 1 spends one, 2 or more pierces or bounces without spending (`HitInfo.Outcome` is still `Pierced` or `Bounced`). `Multicast` is asked once per spawn and fires `max(Count, 1) + n - 1` shots in all; the original always fires. `Homing`, the number modifiers, a game's own modifiers, `PredictPath`, and the `AimBeam` redraw are never asked. A Beam is asked per pulse. A negative answer is 0.
- **Breaking for implementers:** `IProjectileWorld` has a new member; a game's own implementation must add it.

### Changed

- **Behavior change:** an occupancy `AreaEffect` keeps its enter and exit state per modifier in its stage list, not by its position among the stage's occupancy requests, and a set that no request kept when its stage ran raises `OccupancyExit` for everyone inside and is dropped. Before, an occupancy area that stopped requesting (an unusable radius, or a game modifier that requests only sometimes) kept its targets inside for the shot's life and handed its state to the next occupancy area of the list. A gated aura that misses a tick exits and re-enters its targets.

### Tests

- `ModifierProcGateTests`: answers 0, 1, and 2 for each of the seven modifiers, the question's fields, depth 2 for a child of a child, a Multicast extra keeping its parent's depth, modifiers that are never asked or cannot act, a game's own modifier, every stage, an interval firing three times in one tick, a Hitscan keeping its Pierce charge, a `Spawn` from a `Hit` handler, a Beam asked per pulse and not on `AimBeam`, occupancy state per modifier with exits for sets that stop, and no allocation on a gated tick.

## [0.2.25] - 2026-12-10

### Changed

- The release workflow installs the UPM CLI by version and SHA-256 instead of running the CDN's `install.sh`, pins its actions by commit, and signs in its own job: `prepare` (version and tag check), `sign` (the only job with the signing secrets, `contents: read`), and `release` (`contents: write`, no signing secrets), which gets the signed archive as a workflow artifact. See `docs/RELEASING.md`.
- The `RecipeAsset` inspector draws every serialized field of every modifier with the same field walker as the `ModifierKit` inspector, including `Occupancy` on `AreaEffect` and `GroundField` and the fields of a game's own modifiers. Fields show their own names; the hand-written labels (for example "Turn Rate (°/s)") are gone. Its pattern and status option lists are built once and rebuilt when the project changes, not on every GUI event.

### Removed

- `ModifierKitEditor.PatternPopupIndex` and `ModifierKitEditor.AssignMultiplyPattern`, which nothing but tests called. Use `RecipeAssetEditor.PatternOptionIndex` and `RecipeAssetEditor.AssignPatternOption`; procedural patterns keep the same indexes.

### Fixed

- A retired shot leaves no per-shot entry in the world's hit query (its collider skip, pierce contact, concave exit, and Beam hold). These used to stay for the life of the world, one or two per shot that ended on a collider or retired before clearing its `IgnoreCollider`. Live shots keep theirs; hits and events are unchanged.
- A `Spawn` called from a `Hit`, `StatusApplied`, `AreaBurst`, or any other world event handler no longer changes the shot being resolved: it keeps its statuses, area hits, ground fields, `HitInfo.Outcome`, and Pierce or Bounce continuation, and raises them in the same order. It used to lose them and despawn. Children the shot queued in that stage (`Multiply`, `Multicast`, `RequestSpawn`) now spawn after its own events instead of inside the handler's `Spawn`. `Spawn` stays synchronous; a Hitscan spawned from a handler still raises its `Hit` before `Spawn` returns (ADR-068).
- **Behavior change:** a `Spawn` from a handler spawns only that shot and what it queues. A `Spawn` from a `Spawned` handler during a flush no longer spawns the rest of the queue first; the rest follows in queue order once the handler returns. A shot that retires inside a handler's `Spawn` has its hit-query and target entries released at the next flush (the end of the `Tick`, `Spawn`, or `Despawn` that raised the event; after an `AimBeam` handler, the next `Tick`).
- A Beam view no longer allocates when its polyline changes. Each segment's bounds used the `params` overload of `Mathf.Max`, which allocated an array per segment.

### Tests

- The physics fixtures (hits, concave colliders, hit layers, ignored colliders, path prediction, query buffer growth, ground-field shapes) run in Edit Mode and share one `PhysicsTestScene` set-up and tear-down. Play Mode keeps the view and pool fixtures, which share `PlayModeScene`.
- A Beam polyline allocation test; the presentation-collider test asserts that it found a segment; the base-stat tooltip test no longer pins the field count.
- Edit Mode tests for which hit wins between a collider and a published hit target on the real `PhysicsHitQuery`: a nearer wall, a nearer volume, equal travel (the wall), a shot spawned inside a wall with a volume just ahead (the wall), and a Pierce shot through a volume into a wall.

## [0.2.24] - 2026-12-08

### Changed

- `RecipeAsset.ToRecipe`, `Recipe.Clone`, `Recipe.Compose`, and `ModifierKit.ApplyTo` copy every modifier, status, Multiply pattern, and Multicast pattern as a new instance of the same type with the same serialized fields, for package types and for a game's own, with or without a parameterless constructor. Arrays, lists, nested serializable classes, and `[SerializeReference]` values are copied too; a `UnityEngine.Object` reference and a field Unity does not serialize keep the source's reference. The copy no longer lists types or fields by hand.
- **Behavior change:** a modifier type the package does not ship, and a status or pattern with no parameterless constructor, used to be shared by reference between the source and the copy. Each is now its own instance (one status or pattern object that several modifiers of a Recipe share stays one shared copy on the copied Recipe), so `StatusApplied` reports the copy's status object, not the authored one. A game that compared those by reference, or wrapped statuses in a shared holder to keep their values, compares by value or drops the wrapper.
- A copied modifier, status, or pattern that implements `IDeserializationCallback` gets `OnDeserialization` after the copy.

### Fixed

- A rectangle or sector `GroundField` on a `RecipeAsset` or `ModifierKit` keeps `Shape`, `Length`, `Width`, and `AngleDegrees`. It used to become a disk with the default radius and plant nothing.
- A status with serialized fields keeps them. It used to be re-created with its defaults.
- A custom `IMultiplyPattern` or `IMulticastPattern` keeps its fields and its type. A Multiply pattern with no parameterless constructor used to become a `SquarePattern`.
- `Homing` keeps the `IHomingAcquisition` it was built with.

## [0.2.23] - 2026-12-08

### Changed

- `Homing` on a Straight or Arc shot keeps its lock but does not turn while the target is beside or behind travel and inside the shot's turning circle (radius = speed / turn rate in radians per second). The shot flies on until it can turn onto the target, so it no longer circles a target it cannot reach. A target in front of travel or outside the circle is steered toward exactly as before. Hitscan and Beam are unchanged.
- `Multiply` with a `LockRange` and a Straight or Arc child Recipe that has `Homing` gives its spawn locks to the candidates a child can turn onto first, then to the others, nearest first in each group. Child `i` still locks the `i mod m`-th of that order. A child Recipe with no `Homing` keeps the nearest-first order.

## [0.2.22] - 2026-12-04

### Added

- `IProjectileWorld.HitLayers`: a `LayerMask` for what colliders shots can hit, default every layer. A collider on a layer outside the mask is skipped, as a trigger is, by Direct sweeps (Straight, Arc, Hitscan, Beam, and so Bounce and Pierce), `AreaEffect` bursts and occupancy, `GroundField` pulses and occupancy, and `PredictPath`. It is read on every query, so a change applies to live shots and fields, and a target inside an occupancy area whose layer is masked out gets its `OccupancyExit`. The layer is the collider's own, not its parent's. Published hit targets (`SetHitTarget`) and shield spheres are not filtered. A game that implements `IProjectileWorld` itself must add the property.
- Tooltips on the base stats of a Recipe asset (Id, Delivery, Speed, Radius, Lifetime Seconds, Beam Pulse Seconds, Max Range, Gravity, Damage, Critical Chance, Mana Cost, Effect Radius, Presentation Id, and both generation budgets). Effect Radius states its unit and that a game may also read it as the size of effects it adds to the shot. No runtime change.

## [0.2.21] - 2026-11-18

### Changed

- Published hit targets (`SetHitTarget`) are found through an XZ grid: Direct sweeps, area spheres, and ground fields test only the targets near them instead of every published target, so a large moving crowd no longer makes every shot cost the whole catalog. What is hit, which hit wins, and the order of results are unchanged.
- Homing acquisition and Multiply `LockRange` no longer look up every homing candidate among the hit targets on each scan, and skip the cone test for candidates farther than the best so far. Picks, ties, and the fallback rule are unchanged.
- Area bursts, ground field pulses, and occupancy (AreaEffect and GroundField) check repeat targets with a hash set instead of a list scan, so hundreds of overlapping targets no longer cost a scan per target. Hits, enter and exit events, and their order are unchanged.
- `Despawn`, `AimBeam`, and the per-instance getters such as `TryGetRadius` find the instance through an id map instead of scanning every live instance.
- Spawns queued during a tick are drained without shifting the queue, and a retired shot's occupancy is cleared without scanning every occupancy entry. Spawn order is unchanged.
- Beam views no longer allocate when their polyline changes (renderer lookup, segment components, and the length UVs are reused).

### Fixed

- Removing and re-publishing hit targets or homing candidates while no shot queried them grew the catalogs without bound; they now compact as ids are added.

## [0.2.20] - 2026-11-15

### Added

- Rectangle and sector ground fields. `GroundField.Shape` (`GroundFieldShape.Disk`, the default, `Rectangle`, or `Sector`) with `Length`, `Width`, and `AngleDegrees`. A rectangle runs `Length` from the plant point along the shot's horizontal travel, `Width` wide; a sector has its apex at the plant point, radius `Length`, and a total angle `AngleDegrees` (360 or more is a full disk). A shot with no speed uses its spawn or aim direction. Lifetime, interval, occupancy, the immediate pulse, the ground surface, and the height margin work as for a disk; the surface is asked at the shape's middle with a radius that covers it.
- `GroundFieldInfo` and `GroundFieldPulseInfo` carry `Shape`, `Direction`, `Length`, `Width`, and `AngleDegrees`. For a shape, `Center` is the anchor (the near edge's middle or the apex) and `Radius` the distance to its farthest point.
- The primitive ground field view draws a thin box or a flat sector for those shapes; a factory view is placed at the anchor facing the direction.

## [0.2.19] - 2026-11-15

### Added

- One-way shield spheres. `IProjectileWorld.AddShieldSphere(center, radius)` returns an id and `RemoveShieldSphere(id)` removes it; several may overlap and each blocks on its own. A Straight or Arc shot whose centre crosses a sphere's surface inward during a tick (or passes through it) is stopped at the crossing; a shot that starts inside leaves freely. A Direct contact before the crossing still hits, and a Pierce or Bounce placement past that contact cannot jump inside.
- `SpawnRequest.ShieldResponse`: `Break` (default) ends the shot at the crossing with the new `ExpireReason.Blocked`, without OnHit or OnExpire; `Bounce` reflects it about the surface normal so it flies on outside, without a hit or spending a Bounce charge. Multicast extras, Multiply children, and other package-made spawns copy it.
- `IProjectileWorld.ShieldBlocked` with `ShieldBlockInfo` (instance, shield id, position, normal, `Ended` or `Bounced`), raised at the crossing and before `Expired` on a break.
- Hitscan and Beam polylines end at an inward crossing; nothing beyond it is hit.

## [0.2.18] - 2026-11-10

### Changed

- Pulse periods have a minimum of 0.01 s. A positive `Interval.Seconds` (or `ModifierContext.IntervalSeconds`) or `GroundField.IntervalSeconds` below 0.01 runs every 0.01 s, so a tiny period can no longer fire thousands of times in one tick. `GroundFieldInfo.IntervalSeconds` reports the period used. `Prewarm` sizes OnInterval Multiply children from the same clamped period. Beam pulses keep their own cap of 8 per tick.

### Fixed

- An area overlap with a NaN or infinite radius bursts nothing, like one with radius 0. This covers `AreaEffect` (from a NaN or infinite `Recipe.EffectRadius` or `EffectRadius` scale) and `ModifierContext.RequestAreaOverlap`, for bursts and occupancy. Before, it raised `AreaBurst` with that radius and an infinite radius hit every Target.
- A NaN `ModifierContext.IntervalSeconds` never runs OnInterval. Before, it did not run only by accident.
- A NaN `Recipe.BeamPulseSeconds` pulses once per tick, like 0. Before, it pulsed 8 times every tick.
- `IHitQuery.Overlap` / `OverlapDisk` in `PhysicsHitQuery` and the published-target catalog return nothing for a NaN or infinite radius, and `SetHitTarget` with one removes the Target, as a radius of 0 does.

## [0.2.17] - 2026-11-10

### Fixed

- A ground field with a NaN or infinite radius, or a NaN lifetime, plants nothing, like one with a radius or lifetime of 0. Before, it passed the `<= 0` check and was planted, from `GroundField` or from `ModifierContext.RequestGroundField`. An infinite lifetime is allowed and lives until the world is disposed.
- A long-lived ground field keeps pulsing on time. Its pulse clock no longer grows without bound, so float rounding cannot drift or stop the pulses after many hours. A NaN interval never pulses, as an interval of 0 does.

## [0.2.16] - 2026-11-10

### Added

- `IGroundFieldAreaSurface : IGroundFieldSurface` with `TryGetGround(point, radius, out groundPoint, out groundNormal)`. When `IProjectileWorld.GroundFieldSurface` implements it, the world calls this overload with the planted field's `GroundField.Radius` instead of the point-only one, so the game can sample the ground across the disk (for example where a ramp meets flat ground). The returned point and normal are checked and sanitized as before; false or a non-finite point plants at Y = 0, normal up. Surfaces that only implement `IGroundFieldSurface` are called as in 0.2.15 (#95).

## [0.2.15] - 2026-11-08

### Added

- `IGroundFieldSurface` with `TryGetGround(point, out groundPoint, out groundNormal)`, set on `IProjectileWorld.GroundFieldSurface`. The world asks it once per `GroundField` plant, with the contact point on OnHit and the instance position on OnTravel and OnExpire (including OnExpire run by `Despawn`). When it returns true, the field is centered on the returned point and lies across the returned normal; its view is tilted to the normal. A normal facing down is flipped, and a zero normal or one more than about 84° from up is replaced by up. Null (the default), false, or a non-finite ground point plants as before: Y = 0, normal up. The surface runs inside the planting stage and must not spawn or despawn (#93).
- `GroundField.HeightMargin` (serialized, metres, default 0) and a trailing `heightMargin` parameter on the `GroundField` constructor and `ModifierContext.RequestGroundField`. Above 0, a pulse or occupancy check counts a Target only when its foot lies within that distance of the field's plane, above or below, measured along the normal. The foot is the bottom of a published capsule's axis (a published sphere's center); for a collider, the bottom of its bounds, raised by its half-width for a `CapsuleCollider` or `CharacterController`. 0 does not test height, though a collider must still be inside the query capsule (about ±1 m plus the slope's rise, as before). A negative or non-finite value is stored as 0. `RecipeAsset.ToRecipe`, `Recipe.Clone` and kits copy it; the Recipe inspector draws it.
- `GroundFieldInfo.Normal` and `GroundFieldInfo.HeightMargin`, and `GroundFieldPulseInfo.Normal`, on Planted, Pulsed, and Ended.

### Changed

- The ground field disk follows its plane. A Target stands where the vertical line through it (a published volume's axis, a collider's `IDamageable` transform) meets the plane, and that point must lie within the radius of the center, measured in the plane (plus the volume's radius for a published volume, as before). With normal up and margin 0 this is the XZ test of 0.2.14, so fields planted without a surface hit the same Targets.
- `PhysicsHitQuery`'s ground field query capsule grows with the slope and the height margin so standing colliders on a slope or within the margin are found. It is the same ±1 m capsule for a flat field without a margin.

## [0.2.14] - 2026-11-08

### Added

- `AreaEffect.Radius` (serialized, metres, default 0) and the constructor `AreaEffect(damage, radius, status, includeDirectHit, includeDirectStatus, occupancy)`. Above 0 the overlap uses it at every stage, multiplied by the `EffectRadius` scales applied to that instance, so two AreaEffects on one shot can burst at two radii. 0, which existing assets read, keeps `Recipe.EffectRadius`. `RecipeAsset.ToRecipe`, `Recipe.Clone` and kits copy it; the Recipe inspector draws it (#82).
- `IMulticastOffsetPattern : IMulticastPattern` with `GetOffset(context, forward, index, count)`, a world offset from the shot's position for each instance. The original moves to its own offset at OnSpawn, and its first sweep, Hitscan polyline or Beam pulse starts there. `GridMulticastPattern` implements it: each instance starts at its grid cell, measured from the grid's center in the plane across the shot's direction, `Spacing` metres apart; `Spread` 0 gives parallel lanes and above 0 they also diverge. Instances past the numbered cells start at the shot's position. The original's `Spawned` still reports the request position (#91).

### Changed

- Homing re-acquires when its locked target is gone. On a tick where the lock's `TargetId` is neither a published hit target nor a `SetHomingCandidate` pose (after `RemoveHitTarget` / `RemoveHomingCandidate`, or never published), Homing drops the lock and picks again through its `Acquisition`: the acquire half-angle and fallback rule are unchanged, and the aim-point first lock is not used again. The new lock raises one `HomingLocked` (`Kind = Acquired`); with nothing in the cone the shot flies on unlocked. A lock whose target is still published is kept, even when another target is nearer. A Beam lock set by the four-argument `AimBeam` is kept as before. A pick from a custom `IHomingAcquisition` that is in neither catalog is ignored (#90).
- `EffectRadius(n)` also scales every own `AreaEffect.Radius` on the instance. An AreaEffect with its own radius bursts even when the recipe's `EffectRadius` is 0.
- Area and occupancy `Hit`s report the radius that was overlapped in `HitInfo.EffectRadius` (the same value as before for an AreaEffect without its own radius).
- `RandomConePattern` spawns exactly as in 0.2.13, and patterns without `IMulticastOffsetPattern` make no extra calls or RNG draws.
- Grid patterns now lie as the shooter sees them: a column drawn on the right lands on the right. This flips existing asymmetric grids for `GridMulticastPattern`, and for grid `Multiply` on OnExpire, OnInterval, and past a pierced target; spread cones flip with them. Surface hits and `MultiplyDirection.Up` are unchanged. Circle and a full Square keep the same positions there, but which child lands on which side flips (this matters for `LockRange`). RandomCircle and a Square with a partly filled outer ring land mirrored, so the same seed gives different points than 0.2.13. An exactly vertical shot keeps the world-fixed basis (+X right, top row +Z), as `MultiplyDirection.Up` does.
- An Arc Multicast with an aim point and an `IMulticastOffsetPattern` lands each lane at the aim point plus its offset. Spread fans the lanes around the loft, each extra solves with its own speed and gravity, and a lane that cannot reach spawns along the shot's loft instead of not spawning. The Homing first lock still uses the original aim point.
- A negative `AreaEffect.Radius` is stored as 0.
- Multicast patterns see the shot's position and velocity from before Multicast on every call; the original is re-aimed after the last call. A custom pattern that read the re-aimed velocity for later indices now reads the original one.

## [0.2.13] - 2026-11-05

### Added

- Package signing

## [0.2.12] - 2026-11-04

### Added

- `Homing.AcquireHalfAngleDegrees` (serialized, default 90, clamped to 0..180) and the constructor `Homing(turnRate, acquireHalfAngleDegrees, acquisition = null)`. The default acquisition takes the nearest candidate less than that angle off travel: 90 is the old in-front rule, 180 takes every direction. It applies to every self-acquire and re-acquire, not to the aim-point first lock or a kept lock. The Recipe inspector shows it; `RecipeAsset.ToRecipe` and kits copy it.
- `MultiplyDirection { Surface, Up }` and `Multiply.Direction` (serialized, default `Surface`). `Up` sends every child along world up on a hit, past a pierced target, on OnExpire, and on OnInterval; the pattern lies in the horizontal plane with its top row along the parent's horizontal travel. The off-surface push on a hit stays along the hit normal, and on a hit that is not pierced an offset that would point into the surface is flattened onto the hit plane.
- `Multiply.LockRange` (serialized, meters, default 0 = off). Above 0 each child gets a spawn homing lock (`HomingLocked` with `Kind = Assigned`) spread over the candidates within that range of the split: child `i` locks the `i mod m`-th nearest; the parent's hit target only when it is the only one.
- New constructor overloads `Multiply(count, child, spread, pattern, direction, lockRange = 0)` for a Recipe or RecipeAsset child. The Recipe inspector shows Direction and Lock Range.

### Changed

- After a Target hit, Homing no longer forgets that target once it is behind travel: it stays a fallback, skipped while any other candidate is in the acquire cone and locked only when it is the only one. At the default 90° a target behind travel is outside the cone, so this only matters when the shot curves round to face it again with another candidate in the cone.
- Multiply children spawned by a Target hit start with that target as their Homing fallback.

## [0.2.11] - 2026-11-02

### Added

- `GridMulticastPattern`: a Multicast pattern that holds a copy of a `GridMultiplyPattern` (usually from the pattern designer, `MultiplyPatternAsset`) and a `Spread` in degrees. Instance `i` flies toward numbered cell `i + 1`, the original included; instances past the numbered cells fly straight ahead. `Spread` is the cone half-angle of the farthest cell in use, and `<= 0` keeps every instance parallel.
- The Recipe and Modifier Kit inspectors show a Pattern dropdown on Multicast: Random Cone, then every `MultiplyPatternAsset` in the project, with the cone's half-angle or the grid's spread under it.
- `AreaEffect` is allowed on `OnExpire`. It bursts once at the instance's expire position (Lifetime, Hitscan end, or `Despawn`) with its damage and status, and raises `AreaBurst` with `Stage = OnExpire` first. A shot that ends on a hit, World or Target, raises nothing from it. A Hitscan or Beam bursts at its muzzle, where `Expired` reports it. `Occupancy`, `IncludeDirectHit`, and `IncludeDirectStatus` are ignored there.

### Changed

- `Multicast.pattern` is serialized (`[SerializeReference] IMulticastPattern`) and `Multicast.Pattern` has a setter. Null or missing (assets saved before 0.2.11) is `RandomConePattern(15)`, so existing assets fire as before.
- `RandomConePattern` is `[Serializable]` with a serialized half-angle and a parameterless constructor (15°). The optional-argument constructor `RandomConePattern(float = 15)` is now two overloads: source still compiles, but code built against 0.2.10 must be rebuilt.
- A Multicast whose serialized pattern is null shows "Default (Random Cone 15°)" in the inspector until a pattern is picked.
- `RecipeAsset.ToRecipe` and `ModifierKit.ApplyTo` copy the Multicast pattern; before this they always rebuilt a 15° cone.
- `RequestAreaOverlap` from a custom modifier on `OnExpire` is now flushed (an OnExpire `AreaBurst` and Area hits); before this it was dropped.
- `IProjectileWorld.Despawn` of an instance that is already running its OnExpire (called from a `Hit` or `AreaBurst` handler) does nothing; the running expire finishes and returns it once.

## [0.2.10] - 2026-10-29

### Changed

- `Critical(n)` no longer clamps the instance critical chance to 1: it multiplies by `n` and only raises a result below 0 to 0 (`n <= 0` is still a no-op). `HitInfo.CriticalChance` carries the unclamped value, so `Critical(2)` on 0.75 gives 1.5. The package still does not roll a crit; the game decides what a chance above 1 means. `GroundField` hits stay 0.

## [0.2.9] - 2026-10-19

### Added

- `IProjectileWorld.PredictPath(in SpawnRequest, in PathPrediction, List<Vector3>, out PathHit)` with the structs `PathPrediction` (`StepSeconds`, `MaxSteps`) and `PathHit` (`Point`, `Normal`, `Kind`, `TargetId`, `Time`). It flies one Straight or Arc shot with a fixed step, the live integrate rule, and the live Direct cast (colliders, published targets, protection, `IgnoreCollider`, `IgnoreColliders`, `IgnoreTarget`), without spawning it or raising events. `Speed`, `Gravity`, and `Size` on OnSpawn and OnTravel apply; Homing does not steer and Bounce / Pierce do not continue the path. Hitscan and Beam return false with an empty list. Adding the member breaks game-side fakes of `IProjectileWorld`.

## [0.2.8] - 2026-10-19

### Added

- `SpawnRequest.IgnoreTargetSet` and `SpawnRequest.IgnoreTarget`. Direct overlap and sweep (Straight, Arc, Hitscan, Beam) skip that published hit target until the shot body no longer overlaps it; the skip is not a hit, and a later contact is a normal hit. A Beam arms the skip again at the start of every pulse. Pierce and Bounce hits on other targets keep it. Multicast extras, Multiply children, and `RequestSpawn` children copy it. Homing never acquires that target. `AreaEffect` and `GroundField` still hit it.
- `ModifierContext.ShooterTarget`: the spawn's `IgnoreTarget`, for custom `IHomingAcquisition`s.

### Fixed

- The Recipe and Modifier Kit inspector popups no longer list a class with no public parameterless constructor (such as a game-built status set), so picking an entry cannot throw `MissingMethodException`. `ToRecipe` still keeps such an instance by reference.

## [0.2.7] - 2026-10-18

### Added

- `IProjectileWorld.SetHitTarget(id, bottom, radius, height, homingHeight, protection)`. Publishes an upright capsule hit target: `bottom` is its lowest point and `height` its total height including both caps, as on a `CapsuleCollider`. A height below `2 * radius` becomes a sphere resting on `bottom`; `radius <= 0` removes the id. Direct casts (Straight, Arc, Hitscan, Beam pulses), `AreaEffect`, and `GroundField` test the capsule, and `HitInfo.Point` is the contact on it. Homing acquires and steers toward the point `homingHeight` above `bottom`, clamped to the capsule. Calling either overload again with the same id replaces the shape.

### Changed

- The sphere `SetHitTarget` is unchanged. `IProjectileWorld` gained a member; game-side fakes that implement it need the overload.

## [0.2.6] - 2026-10-16

### Added

- `Recipe.MaxRange` (meters, default 0). Caps the total polyline length of each Beam pulse and each Hitscan query; `<= 0` keeps the 10 km default. Pierce, Bounce, and homing curve segments share the one budget. The last SphereCast stops at the cap, so reach is `MaxRange + Radius`. The Beam view ends at the cap, and a Hitscan that reaches it without a killing hit expires as `HitscanEnd`. `RecipeAsset` copies it and the Recipe inspector shows it. Straight and Arc ignore it.
- `IProjectileWorld.AimBeam(id, position, direction, HomingTarget target)`. Same redraw as the three-argument `AimBeam`, and it replaces the Beam's homing lock from that redraw on. A set lock is kept across redraws and pulses whether or not it is in front of the muzzle; `Homing(n)` still caps the bend. A Target hit drops it for the rest of that polyline only; the next pulse starts on it again. `default` clears the set lock and any spawn-assigned lock, and the Beam self-acquires as before. `HomingLocked` is raised only when the set target differs from the current lock. Other deliveries and unknown ids do nothing.

### Changed

- The three-argument `AimBeam` leaves the lock as it is (unchanged behaviour, now stated). `IProjectileWorld` gained a member; game-side fakes that implement it need the overload.

## [0.2.5] - 2026-10-14

### Added

- The package is listed on OpenUPM. Install it from the scoped registry `https://package.openupm.com` (scope `com.veerdonk`) so Package Manager shows new versions and an **Update** button. A Git URL install is locked to one commit and does not check for updates. The README explains how to move from a Git install to the registry.

### Changed

- `package.json`: `displayName` is now "Projectile System". Added `documentationUrl`, `changelogUrl`, `licensesUrl`, `repository`, and `keywords`. No runtime changes.

## [0.2.4] - 2026-10-14

### Fixed

- A crowded scene could make the physics hit query miss the real target. The overlap, sweep, `Overlap`, `OverlapDisk`, and skin-check buffers held 16 colliders (64 for the skin check), and when they filled, Unity returned an unsorted subset. Ignored colliders (the `IgnoreCollider` slot and the `IgnoreColliders` set) take slots too. A query that fills its buffer now doubles it (cap 1024) and runs again, so a buffer allocates only when a scene first needs it. Buffers never shrink.

## [0.2.3] - 2026-10-14

### Added

- `SpawnRequest.IgnoreColliders` (`IReadOnlyList<Collider>`). Direct overlap and sweep (Straight, Arc, Hitscan, and Beam), `AreaEffect` overlaps, and `GroundField` disk pulses skip every collider in the set for the whole life of the shot. A skip is not a hit: no `Hit`, despawn, Pierce or Bounce spend, or status. The list is copied at `Spawn`, so the caller can reuse or clear it. Multicast extras, Multiply children, and `RequestSpawn` children inherit the set; a ground field keeps its own copy after the shot is gone. Null or empty keeps today's behaviour. `IgnoreCollider` is unchanged.

### Fixed

- A `Hit` handler that calls `Despawn` on the shot it was told about no longer runs that shot's OnHit area and ground flushes, OnExpire, and pool return a second time.

## [0.2.2] - 2026-10-14

### Fixed

- A Pierce shot no longer hits a concave `MeshCollider` Target a second time on its far side when the body is thicker than one tick step. The skip on that collider now holds until the shot has passed the pierce exit. It releases at once if the shot turns away from the exit, for example after a Bounce, so the shot can hit that collider again.
- On a concave collider, the overlap-pick raycast no longer reports a surface beyond the front of the shot's sphere. When that ray misses, the collider is ranked at the shot's radius, not at distance 0, so a closer Box Target overlapped in the same tick still wins.
- The pierce-exit raycast on a concave mesh reaches a skin past the hit point, so a thin double-sided body still finds its exit.
- The concave "still touching" check ignores triggers and other layers, so a crowded overlap cannot drop the skipped collider.

## [0.2.1] - 2026-10-14

### Fixed

- A shot that hits a concave `MeshCollider` or a `TerrainCollider` no longer logs the `Physics.ClosestPoint` warning, and its hit point and normal come from a raycast instead of the unchanged input point. The hit query never calls `ClosestPoint` on those colliders; Box, Sphere, Capsule, and convex Mesh colliders are unchanged.
- The pierce exit is computed only when Pierce reads it. On a concave mesh it is the far side of the whole body along the travel line; a `TerrainCollider` has no pierce exit, so Multiply falls back to the hit point.
- The `IgnoreCollider` / post-hit skip clears on a concave collider once the shot is clear, as for a box. Area and ground-field overlaps on a concave `IDamageable` use its bounds for the hit point.

## [0.2.0] - 2026-10-08

### Added

- `IProjectileWorld` events `GroundFieldPlanted`, `GroundFieldPulsed`, `GroundFieldEnded`, and `AreaBurst`, with `GroundFieldId`, `GroundFieldInfo`, `GroundFieldPulseInfo`, `GroundFieldEndReason`, and `AreaBurstInfo` (ADR-039). Pulses over an empty disk and bursts with no target inside now raise. Additive; existing events and behavior are unchanged.

## [0.1.12] - 2026-10-08

### Added

- `IProjectileWorld.Spawned` (`SpawnInfo`: `InstanceId`, `ParentId`, `SpawnCause` Game / Multicast / Multiply / Other, `Position`, `Direction`, `Recipe`). Raised once for every live instance, including package-made spawns and Hitscan (before its `Hit` and `Expired`). An unreachable Arc raises nothing.
- `IProjectileWorld.HomingLocked` (`HomingLockInfo`). Raised for a lock assigned at spawn (right after `Spawned`) and for every acquire or re-acquire. Not raised while a lock is kept.
- `ExpireInfo.Position`, `Direction`, and `Reason` (`ExpireReason`: Lifetime, Hit, Absorbed, Despawned, HitscanEnd, Other).
- `HitInfo.Outcome` (`HitOutcome`: None, Ended, Pierced, Bounced, Continued). Area, occupancy, and ground hits stay `None`.
- Event order a listener can rely on: `Spawned` before that instance's first `HomingLocked`, `Hit`, or `Expired`; a child's `Spawned` after the parent's `Hit`; `Hit` before the same instance's `Expired`.
- Usage guide with a worked example: "Shot lifecycle events (presentation)" in `Documentation/index.md`.

### Upgrading

Nothing to change. No existing event, field, or behavior changed, and the new struct fields default to zero (`Reason = Lifetime`, `Outcome = None`). Code that constructs `HitInfo` or `ExpireInfo` with object initializers still compiles. Custom `IProjectileWorld` implementations (the package ships only `ProjectileWorld`) must add the two new events.

## [0.1.10] - 2026-09-28

### Added

- `MultiplyPatternAsset` (`Create > Projectile > Multiply Pattern`). Square grid, default 3×3, minimum 2×2. `Spacing` is meters between cell centers (`<= 0` stacks). Left-click an empty cell for the next number; right-click removes it and compacts to `1..k`. + adds a bottom row and a right column. − drops those, not below 2×2, then compact-renumbers. The inspector draws a line between cells.
- `GridMultiplyPattern`, the serializable copy a Recipe or Modifier Kit stores. `Multiply(n)` uses cells `1..n`. No numbers spawns nothing. `Multiply.Spread` on this pattern is the cone half-angle in degrees of the farthest numbered cell (`<= 0` keeps every child parallel). Square, Circle, and RandomCircle still read Spread as meters and still fly on parent forward / hit normal.
- Recipe and Modifier Kit Pattern dropdowns list those three patterns plus every `MultiplyPatternAsset` in the project. Picking an asset copies Spacing and the cell numbers. `ToRecipe` and kit clone copy those fields. The live Recipe does not keep the asset. `Spread(n)` still scales `Multiply.Spread` only.
- Projectile Yard preset **Multiply on hit (Grid)** and pattern asset `GridFan` (center, right, above; Spacing 2; Spread 20°). The sample sheet pattern button uses the same catalog.

## [0.1.9] - 2026-09-28

### Fixed

- A Modifier Kit's Multiply Pattern field is a dropdown of the shipped `IMultiplyPattern` types, the same catalog as a Recipe asset. The labels are Circle Pattern, Random Circle Pattern, and Square Pattern. There is no empty choice. An unset pattern shows Square Pattern.

## [0.1.8] - 2026-09-28

### Added

- `Delivery.Beam` and `Recipe.BeamPulseSeconds` (default 0.1; `<= 0` pulses every `Tick`). A Beam is a live instance at the spawn pose. The first pulse runs inside `Spawn`; later pulses follow `BeamPulseSeconds`. `LifetimeSeconds` still expires it, including while a game keeps the shot held.
- `IProjectileWorld.Despawn(ProjectileId)`. Runs OnExpire, returns any live instance to the pool, and raises `Expired`. Unknown or already pooled ids do nothing. The yard Laser preset holds one Beam while Fire is down, calls `AimBeam` each frame from the current muzzle pose, and calls `Despawn` on release.
- Each pulse is a polyline of published volumes and World. World clips the pulse unless Bounce reflects. Direct queries honor `SpawnRequest.IgnoreCollider`. `Pierce(n)` is n+1 contacts per pulse and does not despawn the Beam. Without Pierce the pulse stops on the first Target, and the next pulse can hit that Target again. A Strong target eats the pulse with no `Hit`. A continuing pulse does not immediately strike the same surface again.
- Homing on a Beam curves at `n` degrees per second of travel (`distance / speed`). Hitscan stays a per-segment kink. The first step leaves along the muzzle. The lock is kept across redraws while that target stays in front of the muzzle. A Target hit drops the lock for the rest of that polyline.
- `IProjectileWorld.AimBeam(ProjectileId, position, direction)`. Redraws a live Beam from that pose without raising `Hit`. Damage stays on the pulse clock. A silent redraw drops the homing lock on a Target hit the same way the damage pulse does. Other deliveries and unknown ids do nothing.
- The view is one primitive cylinder per segment, diameter `2 * Radius`, and it stays up between pulses. Those cylinders have no colliders, so the beam is not a hit and Bounce cannot reflect off it. Root scale does not change the diameter. The root renderer's material is copied onto the segments, so color and texture come from the presentation prefab. Each segment keeps its own mesh copy: the texture's length coordinate runs from 0 at the first point to 1 at the last. The material's own tiling still repeats at the scale set on the material.

## [0.1.7] - 2026-09-27

### Changed

- Gravity applies only when `Recipe.Delivery` is `Arc`. The default is `Straight`, so a Recipe that already sets `Gravity` flies level until you set `Delivery.Arc` on the Recipe or `RecipeAsset`. `Gravity(n)` still scales the instance value; the integrate step uses it only for Arc.
- Arc shots no longer need `BallisticAim.TrySolve` copied onto `SpawnRequest.Direction`. Set `Delivery.Arc`, set `HomingAcquirePointSet`, and copy the world aim point into `HomingAcquirePoint`. `Spawn` lofts before OnSpawn. If that point cannot be reached, `Spawn` returns the default `ProjectileId` and does not raise `Expired`. `TrySolve` stays available for a barrel preview. If the aim point is unset, Arc uses `Direction` as an already-solved loft and still applies gravity in flight.

### Added

- `Delivery` on `Recipe` and `RecipeAsset`: `Straight` (default), `Arc`, and `Hitscan`. Hitscan is one `Radius` polyline of SphereCasts (PhysX and published volumes) inside `Spawn`, then the instance is pooled. There is no view. Unbounded length is 10 km. World ends the polyline unless Bounce reflects. `Pierce(n)` still dies on hit n+1. Homing `n` on Hitscan is the maximum kink in degrees per segment, not degrees per second. Direct queries still honor `SpawnRequest.IgnoreCollider`.

## [0.1.6] - 2026-09-27

### Added

- `SpawnRequest.IgnoreCollider`. Direct overlap and sweep skip that collider until the shot body no longer overlaps it, without a hit, despawn, Pierce/Bounce spend, or status. After it clears, a later contact is a normal hit. Multicast extras and multiply children copy the same one-slot skip. Null leaves the previous behaviour. Area and ground queries are unchanged.

## [0.1.5] - 2026-09-27

### Changed

- `SetHitTarget`, `RemoveHitTarget`, and `SetHomingCandidate` / `RemoveHomingCandidate` look ids up in a dictionary instead of scanning the published list. Republishing every living enemy each frame no longer costs N²/2 comparisons. Removals are deferred and compacted in one pass before the next hit or homing query, so a mass despawn no longer costs one list shift per id. Hits, homing picks, and catalog order are unchanged. No public API change.

## [0.1.4] - 2026-09-26

### Added

- `SpawnRequest.HomingAcquirePointSet` and `HomingAcquirePoint`. When set, and `HomingTarget` is unassigned, Homing’s first lock is the catalog candidate closest to that world point (`ClosestToPointAcquisition`, no travel-direction filter). After that lock, or when spawn already assigned a target, later empty locks stay closest-in-travel-direction. The package does not read the mouse. Multicast extras inherit the point.

## [0.1.3] - 2026-09-26

### Added

- `ModifierKit` (`Create > Projectile > Modifier Kit`) and `ModifierKitLayer`. A kit is extra modifiers plus the stage list each belongs to. It has no speed, lifetime, or presentation.
- `Recipe.Clone`, `Recipe.Append`, and `Recipe.Compose(basis, id, kits)`. Compose clones the base, sets a new `Recipe.Id`, and appends kits in order. Reusing an id on `Spawn` still replaces the stored Recipe. OnInterval extras do nothing unless `Interval` is already on the base or on an OnSpawn layer; kits do not insert one.

### Fixed

- The modifier kit inspector picks `ApplyStatus`, `AreaEffect`, and `GroundField` status from the shipped `IStatusEffect` list.

## [0.1.2] - 2026-09-26

### Added

- `SetHitTarget` takes an optional `ProtectionLevel`. `Basic` matches a Basic collider (OnHit runs, no `ApplyStatus`). `Strong` eats the shot and is skipped by area, ground fields, and occupancy.
- Homing acquires and steers toward published hit-target positions. The same id in `SetHomingCandidate` is one candidate; the hit-target position wins. `SetHomingCandidate` remains for a pose that is not hittable.
- `AreaEffect` may run on `OnTick` (an overlap every Tick). `occupancy` on `AreaEffect` and `GroundField` raises `HitSource.OccupancyEnter` once (and status, if authored) and `HitSource.OccupancyExit` (damage 0, no status) on leave.

## [0.1.1] - 2026-09-23

### Added

- `IProjectileWorld.SetHitTarget` / `RemoveHitTarget`. Games can publish a sphere (`TargetId`, position, radius) and get `HitKind.Target` with no PhysX collider and no `IDamageable`. Direct casts, `AreaEffect`, and `GroundField` read the catalog. Pierce and Bounce treat those hits like collider Targets. `radius <= 0` does not publish.

## [0.1.0] - 2026-09-20

First release of **com.veerdonk.projectile-system**.

### Added

- `IProjectileWorld` façade: `Spawn`, `Tick`, pool, `Hit` / `Expired` / `StatusApplied`
- `Recipe` with six ordered modifier lists and combat/cast stats (damage, crit chance, mana cost, radius, effect radius, gravity)
- Named modifiers: Pierce, Bounce, Multiply (Square / Circle / RandomCircle patterns), Multicast, Homing, Interval, Speed / Damage / Critical / Mana / Size / Spread / EffectRadius / Gravity scales, ApplyStatus, AreaEffect, GroundField
- `BallisticAim.TrySolve` needed-arc launch direction (no high-arc pick)
- `IProjectileProtection` (Basic / Strong), `IProjectileViewFactory` / `IGroundFieldViewFactory` (primitive and prefab)
- `RecipeAsset` ScriptableObject authoring with a stage-filtered inspector
- Play Mode sample **Projectile Yard** under `Samples~/Yard` (import from Package Manager; not part of Runtime)
- Hybrid ECS simulation behind the façade (Entities world owned by `ProjectileWorld`)

### Changed

- Package id and C# namespace are `com.veerdonk.projectile-system` / `Veerdonk.ProjectileSystem` (ADR-025). The doubled template id is not published.

### Fixed

- SonarQube Blocker/Critical/Major findings on package Runtime/Editor (assembly version, deserialization defaults, Bind arity, pattern loops, area-overlap complexity).
