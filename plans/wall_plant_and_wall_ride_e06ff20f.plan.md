---
name: Wall plant and wall ride
overview: Port Tony Hawk Underground’s wall mechanics by aligning Gnar’s state machine and air collision path with THUG’s separate `WALL` / `WALLPLANT` states and their physics tunables, using scene traces and tags where THUG used `CFeeler` and `mFD_VERT`.
todos:
  - id: states-api
    content: Add SkaterState.WallPlant; implement SetState branches + WallState/WallPlantState handlers; wall normal + cooldown fields
    status: pending
  - id: air-order
    content: "Reorder SkaterController.Air wall hit path: try wall plant then wall ride before HandleWallBounce/bonk; share trace data"
    status: pending
  - id: wall-ride-detect
    content: Add lateral air traces + check_for_wallride-style guards; transition to WallState
    status: pending
  - id: wall-ride-physics
    content: "Port do_wallride_physics: gravity along wall, turn speed, collisions, exit to Ground/Air/Grind"
    status: pending
  - id: wall-plant-physics
    content: Port do_wallplant_physics + duration exit to Air; grind cooldown optional
    status: pending
  - id: camera-anim
    content: SkaterCamera wall branch + animgraph params for wallride/wallplant
    status: pending
  - id: input-tunables
    content: Input.config actions + SkaterController properties with original names (see THUG tunable inventory in plan); tune defaults in editor
    status: pending
isProject: false
---

# Wall plants and wall riding (THUG → Gnar)

## What the reference does (source of truth)

The THUG leak implements wall features primarily in [`REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Components/SkaterCorePhysicsComponent.cpp`](REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Components/SkaterCorePhysicsComponent.cpp) with state enum in [`skaterflags.h`](REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Objects/skaterflags.h).

**States (THUG `EStateType`):** `GROUND`, `AIR`, `WALL`, `LIP`, `RAIL`, `WALLPLANT`. The main loop dispatches `do_wallride_physics()` and `do_wallplant_physics()` from the same switch that handles ground/air/rail ([lines 200–232](REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Components/SkaterCorePhysicsComponent.cpp)).

**Wall plant (`check_for_wallplant` → `WALLPLANT`):**

- Called from the **air collision** path when a forward/side feeler hits a wall—**after** vert-air sliding is handled and **before** generic wall bounce ([~5940–5944](REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Components/SkaterCorePhysicsComponent.cpp)).
- Guards: skater somewhat upright, min height above ground, wall marked vertical (`mFD_VERT` or near-vertical normal), approach angle vs horizontal velocity, cooldown `Physics_Disallow_Rewallplant_Duration`, optional conflict with grind intent when Triangle held + rising.
- **Input:** not a single button in C++—it uses **`Wallplant_Trick`** script array and `mp_trick_component->QueryEvents` (button chords from script data).
- On success: zero Y vel, reflect horizontal vel off wall with min exit speed + speed loss, set **`Physics_Wallplant_Vertical_Exit_Speed`**, snap position off wall, fire `WallPlant` event, **`SetState(WALLPLANT)`**.
- **`do_wallplant_physics`:** almost no integration; mostly movable-platform offset until `Physics_Wallplant_Duration` elapses, then **`SetState(AIR)`** ([6527–6534](REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Components/SkaterCorePhysicsComponent.cpp)).

**Wall ride (`check_for_wallride` → `WALL`):**

- With **`STICKY_WALLRIDES`** defined, **`check_side`** (lateral feelers while **`AIR`**) calls `check_for_wallride()` before pushing the skater off the wall ([4077–4107](REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Components/SkaterCorePhysicsComponent.cpp)).
- Guards: wall “wallable” flag, **Triangle** held or within **`Wall_Ride_Triangle_Window`**, cooldown **`Wall_Ride_Delay`**, min horizontal speed along wall **`Wall_Ride_Min_Speed`**, caps on incident angle / upside-down / skater tilt; optional early-out when rising near top (rail snap conflict).
- On success: store **`mWallNormal`**, snap to wall, **`GetVel().RotateToPlane(mWallNormal)`**, orient matrix with **Y = wall normal**, then enter **`WALL`**.
- **`do_wallride_physics`:** applies **`Wall_Ride_Gravity`**, integrates position, rotates velocity/matrix around wall normal by **`Wall_Ride_Turn_Speed`**, forward/down feeler collisions, landing on flat ground → **`GROUND`**, corners update **`mWallNormal`**, losing floor contact → **`AIR`** ([6223+](REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Components/SkaterCorePhysicsComponent.cpp)). Jump off uses **`Wall_Ride_Jump_Out_Speed`** / **`Wall_Ride_Jump_Up_Speed`** (see ~6489–6507).

**Camera:** [`skatercam.cpp`](REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Objects/skatercam.cpp) branches on `state == WALL` and uses **`mLastPreWallSkaterMatrix`** so the camera does not follow the wall-twisted skater matrix literally (~777–790, ~901).

**Related:** `check_for_wall_push` is a separate Triangle interaction on ground-ish walls ([~4180+](REFERENCE ONLY/TonyHawksUnderground-master/Code/Sk/Components/SkaterCorePhysicsComponent.cpp))—not the same as wall plant; optional later port.

---

## Current Gnar gaps

| THUG | Gnar today |
|------|------------|
| `WALL` + `WALLPLANT` states | [`SkaterState.Wall`](Code/SkaterState.cs) exists as stub; **no `WallPlant`**; [`SetState`](Code/SkaterController.cs) has no `Wall` / `WallPlant` branches (default case is unsafe if ever set). |
| Wall plant/ride **before** bonk | [`SkaterController.Air.cs`](Code/SkaterController.Air.cs) uses `HandleWallBounce` / vert redirect—no plant or ride. |
| Side feelers + sticky wall ride | [`SkateHelper`](Code/SkateHelper.cs) / air movement differ; no lateral “sticky” ride path. |
| Script trick queries | Gnar uses direct input (`Jump`, `Grab`, etc.)—need a **simple chord** or dedicated action for plant/ride unless you add a data-driven trick table later. |

---

## Recommended translation into Gnar

### 1. State model and `SetState`

- Add **`SkaterState.WallPlant`** (THUG treats it as distinct from `Wall`).
- Implement **`ISkaterState`** handlers in a new partial file e.g. [`Code/SkaterController.Wall.cs`](Code/SkaterController.Wall.cs):
  - **`WallPlantState`:** mirror `do_wallplant_physics`—fixed duration, optional moving contact skipped initially, then `SetState(Air)`.
  - **`WallState`:** mirror `do_wallride_physics` core: store `mWallNormal`, integrate with custom gravity along wall plane, rotate velocity/orientation, collision along wall; transitions to `Ground`, `Air`, or `Grind` as appropriate.
- Wire both in the [`SetState` switch](Code/SkaterController.cs) and ensure **`Respawn`** / bail paths reset wall-specific timers.

### 2. Flags and fields (mirror THUG where useful)

- Extend [`SkaterFlag`](Code/SkaterState.cs) or add private fields on `SkaterController`: `mWallNormal`, `mWallrideTime`, `mLastWallplantTime`, `mLastWallrideTime` (cooldowns match THUG semantics).
- Optional: `SkaterFlag.CancelWallPush` only if you port wall push.

### 3. Collision / detection (Feeler → s&box traces)

- **Wall plant entry:** refactor the air wall-hit block in [`SkaterController.Air.cs`](Code/SkaterController.Air.cs) so the order matches THUG: **vert / ghost handling → try wall plant → try wall ride → then** existing bounce/bonk. Use the same trace you already have (`wallTrace`) but add height check (distance to ground below), normal “vertical enough”, approach dot product, and cooldowns.
- **Wall ride entry:** add **lateral traces** (left/right from skater, at torso height) while `CurrentState == Air`, analogous to `check_side` + `STICKY_WALLRIDES`. Alternatively, a single combined pass after `TryMove` if you prefer fewer traces—tune for perf.
- **Wallability:** THUG uses `m_col_flag_wallable`. In Gnar, use **tags** (e.g. `wallride`, `skateable`, exclude `unskateable`) and/or **min/max angle** vs world up—align with existing [`MinWallAngle`](Code/SkaterController.cs) and vert tagging in [`SkaterController.Air.cs`](Code/SkaterController.Air.cs).

### 4. Input (pragmatic v1)

- THUG wall ride uses **Triangle**; wall plant uses **script-defined chords** (`Wallplant_Trick`).
- For v1: map **wall ride** to an existing or new action in [`ProjectSettings/Input.config`](ProjectSettings/Input.config) (e.g. reuse **`Grab`** or add **`WallRide`** / **`WallPlant`**) and document the chord in code comments. Optionally add a small C# array of “allowed plant inputs” to approximate `Wallplant_Trick` without a script VM.

### 5. Tunables

- Expose THUG-named properties on `SkaterController` (defaults chosen to match THUG order of magnitude after unit scaling): e.g. `WallRideGravity`, `WallRideTurnSpeed`, `WallRideMinSpeed`, `WallRideDelay`, `WallRideTriangleWindow`, `WallplantVerticalExitSpeed`, `WallplantDuration`, `WallplantMinHeight`, disallow durations, etc. Gnar uses different units than Neversoft; **tune in editor** after first playable.

### 6. Presentation

- **Animation:** add bools/params on [`SkinnedModelRenderer.Set`](Code/SkaterController.cs) (e.g. `is_wallriding`, `is_wallplant`) and extend animgraph (similar to `is_grabbing` work in your branch).
- **Camera:** extend [`SkaterCamera.cs`](Code/SkaterCamera.cs) with a `WALL`-like branch mirroring THUG’s “don’t use twisted matrix” idea (stable look-at or last pre-wall basis).

### 7. Level design contract

- Tag vertical faces that should allow ride/plant consistently—THUG relied on engine flags; Gnar should document required tags for QA (e.g. `wallride` for ride, stricter subset for plant).

---

## Suggested implementation order

1. **Wire states + timers + `SetState`** (no gameplay yet)—fix the default-case footgun for `Wall` / `WallPlant`.
2. **Wall plant:** air collision hook + short `WallPlant` state + one anim + tuning.
3. **Wall ride:** lateral detection + `WallState` physics loop + exit to ground/air + camera pass.
4. **Polish:** audio, grind delay after plant (THUG has `Physics_Wallplant_Disallow_Grind_Duration`), optional wall push.

---

## Diagram (high-level flow)

```mermaid
flowchart TD
  AirMove[AirState TryMove / traces]
  VertGhost[Vert / ghost handling]
  TryPlant[Try WallPlant guards + input]
  TryRide[Try WallRide lateral + input]
  Bonk[Existing wall bounce / bonk]
  WallPlantState[WallPlantState timer to Air]
  WallState[WallState ride physics]
  AirMove --> VertGhost
  VertGhost --> TryPlant
  TryPlant -->|success| WallPlantState
  TryPlant -->|fail| TryRide
  TryRide -->|success| WallState
  TryRide -->|fail| Bonk
```

---

## THUG tunable and state inventory (for clean-room naming)

Use this list to pick **your own** C# property names. The **THUG reference name** column is only the string from the leaked source (`SkaterCorePhysicsComponent.cpp` / script tables)—it is **not** a requirement to copy. The **Meaning** column describes behavior in engine-neutral terms.

### Runtime fields (not editor tunables)

These are per-skater state in THUG (`SkaterCorePhysicsComponent.h`); Gnar would hold equivalents on `SkaterController`.

| Meaning | THUG reference name |
|--------|---------------------|
| World-space normal of the wall surface currently used for wall riding | `mWallNormal` |
| Timestamp when wall ride last started or was refreshed (cooldown / input window) | `mWallrideTime` |
| Time of last wall plant (blocks repeat wall plant for a duration) | `m_last_wallplant_time_stamp` |
| Time of last wall push (ground trick; blocks repeat wall push) | `m_last_wallpush_time_stamp` |
| Last collision face was flagged as allowing wall ride | `m_col_flag_wallable` |
| Direction to push skater away from nearby wall (anti-clipping) | `m_wall_push` |
| Shortest distance to wall used by push-away | `m_wall_dist` |
| Script-configured radius for wall-push probe | `m_wall_push_radius` |
| Script-configured push-out speed for wall push | `m_wall_push_speed` |
| Script-configured rotation rate when pushing off wall | `m_wall_rotate_speed` |

### Wall plant — script / physics tunables

| Meaning | THUG reference name |
|--------|---------------------|
| Minimum time between wall plants (repeat gate) | `Physics_Disallow_Rewallplant_Duration` |
| Minimum height above ground (skater `m_height`) to allow wall plant | `Physics_Min_Wallplant_Height` |
| Minimum approach angle: horizontal velocity must face into the wall at least this much (degrees, via sin threshold) | `Physics_Wallplant_Min_Approach_Angle` |
| After reflecting off the wall horizontally, horizontal speed is clamped to at least this value | `Physics_Wallplant_Min_Exit_Speed` |
| Horizontal speed lost on wall plant (subtracted from horizontal speed before clamp) | `Physics_Wallplant_Speed_Loss` |
| Upward velocity applied after plant (replaces vertical component for the boost) | `Physics_Wallplant_Vertical_Exit_Speed` |
| Distance to offset skater from wall along normal after plant | `Physics_Wallplant_Distance_From_Wall` |
| How long wall plant state lasts before forcing `AIR` | `Physics_Wallplant_Duration` |
| After wall plant, ignore ceiling collisions for this many frames/ms (integer in THUG) | `Physics_Ignore_Ceilings_After_Wallplant_Duration` |
| After wall plant, block snapping to grind for this duration | `Physics_Wallplant_Disallow_Grind_Duration` |

**Data (not a float):** `Wallplant_Trick` is a **script array** of button-chord queries; Gnar may replace with a fixed input chord or a small config list.

**Note:** In `check_for_wallpush`, THUG reuses `Physics_Disallow_Rewallpush_Duration` for both wall-push cooldown **and** a check against time since last wall plant—same string id in two guards.

### Wall ride — physics tunables

| Meaning | THUG reference name |
|--------|---------------------|
| How long (seconds × 1000 in code) Triangle can have been released and still count as “held” for starting ride | `Wall_Ride_Triangle_Window` |
| Minimum time between ending a wall ride and starting a new one | `Wall_Ride_Delay` |
| Minimum horizontal speed **along** the wall (after projecting velocity onto the wall plane in XZ) | `Wall_Ride_Min_Speed` |
| Wall normal must not be past this “upside down” tilt (degrees, compared via `-sin(angle)`) | `Wall_Ride_Upside_Down_Angle` |
| Maximum angle between approach direction and wall (incident angle cap, degrees) | `Wall_Ride_Max_Incident_Angle` |
| Skater up-axis must be within this tilt from world up (degrees, cos threshold) | `Wall_Ride_Max_Tilt` |
| Acceleration along “down” on the wall plane while riding (THPS2-style slide) | `Wall_Ride_Gravity` |
| Angular rotation rate (radians per frame integration—verify when porting) about wall normal to steer down the wall | `Wall_Ride_Turn_Speed` |
| Length of downward feeler along skater “up” (wall normal) for floor contact while riding | `Wall_Ride_Down_Collision_Check_Length` |
| Horizontal impulse away from wall when jumping off ride | `Wall_Ride_Jump_Out_Speed` |
| Added vertical velocity when jumping off ride | `Wall_Ride_Jump_Up_Speed` |

**Hard-coded in THUG (not a named tunable):** wall-ride “near top” test uses `0.15f` seconds of vertical motion to predict position; optional Gnar property if you want it exposed.

### Wall push (ground trick, optional — not wall plant)

| Meaning | THUG reference name |
|--------|---------------------|
| Cooldown between wall pushes | `Physics_Disallow_Rewallpush_Duration` |
| Minimum horizontal exit speed after wall push | `Physics_Wallpush_Min_Exit_Speed` |
| Speed subtracted after reflecting | `Physics_Wallpush_Speed_Loss` |

### Generic wall bounce / lean (shared with air bonk and ground)

Gnar already has related concepts (`WallBounceDontSlowAngle`, etc.). THUG adds:

| Meaning | THUG reference name |
|--------|---------------------|
| Glancing hits below this angle (degrees) do not get speed reduction | `Wall_Bounce_Dont_Slow_Angle` |
| If speed above this, different bounce rules (“flail”) | `Wall_Bounce_Dont_Flail_Speed` |
| Scales how much `rotate_away_from_wall` turns the skater when scraping | `Wall_Bounce_Angle_Multiplier` |
| Minimum separation from wall after vert-air collision | `Skater_Min_Distance_To_Wall` |
| Surfaces flatter than this angle from vertical are “non-skatable” for some wall checks | `Wall_Non_Skatable_Angle` |

### Sticky wall ride — side collision extras

Used when `STICKY_WALLRIDES` is defined (`check_side`):

| Meaning | THUG reference name |
|--------|---------------------|
| Extra length for lateral side traces while airborne | `Skater_air_extra_side_col` |
| Length of forward collision segment during wall ride | `Skater_First_Forward_Collision_Length` |
| Lateral distance for side collision | `Skater_side_collide_length` |
| Height offset for side collision start | `Skater_side_collide_height` |

### Camera (not physics, but paired)

| Meaning | THUG reference name |
|--------|---------------------|
| Matrix cached before wall-twist orientation for camera follow | `mLastPreWallSkaterMatrix` (in `skatercam`) |

---

## Note on reference access

[`REFERENCE ONLY/`](REFERENCE ONLY/) is listed in [`.gitignore`](.gitignore), so IDE search may skip it; use explicit paths or remove the ignore for local dev if you want repo-wide search.
