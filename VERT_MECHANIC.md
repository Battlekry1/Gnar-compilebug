# Gnar — Quarter Pipe Vert Mechanic: Full Technical Breakdown

This document traces the complete lifecycle of the vert mechanic from the moment the skater hits the quarter pipe transition, all the way through the air, and back to landing. Every step maps directly to code in the project.

---

## Phase 1 — Riding Up the Transition (GroundState)

**File:** `Code/SkaterController.Ground.cs`

The skater starts on flat ground and rolls into the curved quarter pipe transition. GroundState runs every fixed frame.

### Step 1 — Slope-Aware Acceleration
```csharp
Vector3 slopeForward = Vector3.Cross( ctx.groundNormal, ctx.realRotation.Right ).Normal;
ctx.velocity += slopeForward * accel * Time.Delta;
```
`slopeForward` is computed from the **current `groundNormal`**, not world-forward. As `groundNormal` tilts from vertical (flat ground, 0°) toward horizontal (vert wall face, 90°), `slopeForward` rotates with it — acceleration always pushes along the slope surface. This is what lets the skater ride up through the curve naturally without any special-case vert code at all.

### Step 2 — Pre-Move State Capture (before TryMove)
```csharp
bool wasOnVert = ctx.lastSurfaceAngle > 70f;
float preMoveVelocityZ = ctx.velocity.z;
```
These two values are captured **before** `SkateHelper.TryMove()` runs. This is critical because TryMove can clip `velocity.z` when it collides with the flat deck geometry at the lip — by the time any post-move guard runs, the evidence of the upward blast has already been destroyed. Capturing it here preserves the truth.

### Step 3 — SkateHelper Movement
```csharp
helper.TryMove( Time.Delta, false )
```
Quake/Source-style multi-bump sweep. Moves the skater along the ramp surface, clipping velocity against collision planes. `MaxStandableAngle = 75f` means any surface under 75° from flat is treated as walkable floor — this is how the skater sticks to the steep transition curve without sliding off.

**Key: SkateHelper tags `skateable`/`vert` as floor even at 90°** when grounded (`!inAir`). This is what allows TryMove to treat the near-vertical vert wall as rideable rather than bouncing off it.

### Step 4 — Sideways Scrub (only on moderate slopes)
```csharp
if ( ctx.lastSurfaceAngle < 70f )
{
    Vector3 rightDir = ctx.realRotation.Right;
    float sidewaysSpeed = Vector3.Dot( ctx.velocity, rightDir );
    ctx.velocity -= rightDir * sidewaysSpeed;
}
```
Scrubs any velocity component in the board's right/left direction — keeps the skater tracking straight along the ramp. **Gated to angles below 70°.** On steep vert, this scrub is skipped because `PerformSurfaceAlignment`'s slerp lag causes `realRotation.Right` to have a Z component that would bleed off vertical momentum.

### Step 5 — Symptomatic Lip Escape (TryMove collision workaround)
```csharp
if ( wasOnVert && preMoveVelocityZ > 100f && ctx.velocity.z < preMoveVelocityZ * 0.5f )
{
    ctx.velocity.z = preMoveVelocityZ;
    ctx.SetState( SkaterState.Air );
    ctx.Flags.Set( SkaterFlag.VertAir );
    return;
}
```
`SkateHelper` only records `HitNormal` from bump 0 (the ramp face). If a later bump iteration hits the flat deck geometry at the lip, that collision is invisible to the caller. This guard detects it symptomatically: if `wasOnVert` and velocity.z was cut in half, TryMove silently clipped the deck. **Response:** restore pre-move velocity.z, launch to Air, set VertAir flag.

### Step 6 — Leave-Detection Feeler
```csharp
var leaveStart = ctx.GameObject.WorldPosition + ctx.groundNormal * 15f;
var leaveEnd   = ctx.GameObject.WorldPosition - ctx.groundNormal * 20f;
var leaveTrace = ctx.Scene.Trace.Sphere( 4f, leaveStart, leaveEnd ).Run();
```
Traces **along the current `groundNormal`**, not straight down. On the vert wall, `groundNormal` is horizontal (pointing outward from the wall), so this trace goes horizontally into the wall — the only direction that can reliably hit curved ramp geometry at all. If the trace misses, the skater has left the surface.

### Step 7 — Deck-Snap Guard
```csharp
bool deckSnapGuard = leaveTrace.Hit && wasOnVert && leaveTrace.Normal.z > 0.9f;
if ( !leaveTrace.Hit || leaveTrace.StartedSolid || deckSnapGuard )
{
    ctx.SetState( SkaterState.Air );
    if ( wasOnVert || deckSnapGuard ) ctx.Flags.Set( SkaterFlag.VertAir );
    return;
}
```
Even if the feeler hits something, if `wasOnVert` and the hit surface is nearly flat (`Normal.z > 0.9`), that means the feeler is catching the flat deck above the lip — a false positive. Reject it and go to air.

### Step 8 — Spider-Man Guard
```csharp
if ( angleDelta > 30f && approachDot < 0.3f )
{
    ctx.SetState( SkaterState.Air );
    return;
}
```
Prevents the skater from "rolling off a deck edge and sticking to the vertical wall from above." If the surface suddenly became 30°+ steeper AND the skater isn't moving into it (approach dot < 0.3), reject the surface and go to air.

### Step 9 — Vert Escape Guard *(the final lip-crossing catch)*
```csharp
if ( wasOnVert && approachDot < -0.1f && ctx.velocity.z > 100f )
{
    ctx.SetState( SkaterState.Air );
    ctx.Flags.Set( SkaterFlag.VertAir );
    return;
}
```
The moment the skater crests the quarter pipe lip, the feeler's returned surface normal flips to reference the deck beyond. The skater is now moving **away** from that surface (approachDot goes negative) while still blasting upward. This is the clean "you just went over the lip" signal. **Triggers air transition + VertAir flag.**

### Step 10 — Normal Update + Anti-Sink
```csharp
ctx.groundNormal    = leaveTrace.Normal;
ctx.lastSurfaceAngle = Vector3.GetAngle( leaveTrace.Normal, Vector3.Up );
ctx.GameObject.WorldPosition = leaveTrace.HitPosition + leaveTrace.Normal * 1f;
```
If all guards pass, the skater is still legitimately grounded. `groundNormal` is updated from the feeler hit, `lastSurfaceAngle` is updated (feeds into `wasOnVert` next frame), and the skater is snapped 1 unit above the surface to prevent sinking.

---

## Phase 2 — The Lip Transition (GroundState → AirState, `AirState.OnEnter`)

**File:** `Code/SkaterController.Air.cs`

Any of steps 5, 7, 8, or 9 above can call `ctx.SetState( SkaterState.Air )`. This triggers `AirState.OnEnter` on the same frame.

### Ghost Spawn Decision
```csharp
bool alreadyVertAir = ctx.Flags.Has( SkaterFlag.VertAir );
if ( alreadyVertAir || (angle >= ctx.VertMinAngle && ctx.velocity.z > 0) )
```
`alreadyVertAir` respects the flag already set by GroundState's guards (Symptomatic Lip Escape, Deck-Snap Guard, Vert Escape Guard). If any of those set `VertAir`, `OnEnter` honours it without re-evaluating angle/velocity — this prevents edge cases where TryMove clipped velocity.z before the handoff.

### What Gets Stored
```csharp
ctx.vertGhostNormal = ctx.groundNormal;   // Direction outward from the ramp wall
ctx.vertGhostPos    = ctx.GameObject.WorldPosition;  // Starting position (adjusted to lip height below)
```
A downward sphere trace then refines `vertGhostPos.z` to lock it to the true physical lip height. This is the "Ghost" — a virtual anchor point at the crest of the ramp.

### Air Spin Reset
```csharp
ctx.accumulatedAirSpin = 0f;
```
Spin accumulator resets so the visual model starts spinning from scratch.

---

## Phase 3 — Airborne Above the Vert (AirState.OnFixedUpdate + SimulateVertAir)

**Files:** `Code/SkaterController.Air.cs`, `Code/SkaterController.cs`

### Gravity + Apex Float
```csharp
ctx.velocity.z -= ctx.AirborneGravity * Time.Delta;
if ( MathF.Abs( ctx.velocity.z ) < 50f )
    ctx.velocity.z += (ctx.AirborneGravity * 0.3f) * Time.Delta;
```
Standard gravity reduced by 30% in a ±50 unit/s band around the apex — the THPS hangtime feel.

### Ghost Shield (blocks ground detection while above vert)
```csharp
if ( ctx.Flags.Has( SkaterFlag.VertAir ) || ctx.isGrinding )
    return;
```
While `VertAir` is set, the normal airborne ground feeler (step 8 of AirState) is **suppressed entirely**. Without this, the skater would immediately "land" back on the vert wall or deck the moment they clear the lip.

### SimulateVertAir — The Neversoft Ghost Algorithm
Called every frame while `VertAir` is active:

**Re-entry / bailout check:**
```csharp
if ( velocity.z < 0 && GameObject.WorldPosition.z < vertGhostPos.z )
{
    Flags.Clear( SkaterFlag.VertAir );
    GameObject.WorldPosition += flatNormal * 2f; // Re-entry nudge
    return;
}
```
When the skater falls back down below the lip's Z, the Ghost hands control back to standard physics. A tiny outward nudge positions the skater so the normal AirState ground feeler catches the transition curve, not the vertical wall face.

**Horizontal Ghost Trace:**
```csharp
Vector3 ghostStart = new Vector3( WorldPosition.x, WorldPosition.y, vertGhostPos.z );
Vector3 flatNormal = new Vector3( vertGhostNormal.x, vertGhostNormal.y, 0 ).Normal;
// Trace 200 units in each direction, perfectly horizontal
```
The Ghost traces at a fixed Z (lip height), following the skater's X/Y. This is what allows cross-ramp airs: the skater can drift sideways in the air and still re-enter correctly anywhere along the ramp width.

**Position Lock (Kissing Distance):**
```csharp
Vector3 snapPos = ghostTrace.HitPosition + (flatNormal * pushOutDistance);
GameObject.WorldPosition = new Vector3( snapPos.x, snapPos.y, GameObject.WorldPosition.z );
```
Locks the skater's X/Y to `bodyGirth + 7f` units away from the ramp wall while letting Z (height) move freely under gravity.

**Velocity Redirect:**
```csharp
velocity = Vector3.VectorPlaneProject( velocity, flatNormal );
```
Removes any horizontal velocity component pushing into or away from the wall — keeps air movement in the vertical plane of the ramp.

**Normal Update:**
```csharp
vertGhostNormal = ghostTrace.Normal;
if ( ghostTrace.HitPosition.z > vertGhostPos.z )
    vertGhostPos.z = ghostTrace.HitPosition.z;
```
Ghost normal can change as the skater drifts along a curved ramp. Lip height is ratcheted upward (never down) if a higher point is detected.

---

## Phase 4 — Coming Back Down (Re-entry Handoff)

When the skater falls back below `vertGhostPos.z` with downward velocity:

1. `VertAir` flag is cleared — Ghost stops running
2. Re-entry nudge pushes skater outward `flatNormal * 2f`
3. `SimulateVertAir` returns early this frame — no Ghost snap
4. Normal `AirState` ground feeler resumes next frame
5. The feeler finds the transition curve (not the wall) due to the nudge
6. AirState landing sequence fires (Phase 5 below)

---

## Phase 5 — Landing on the Quarter Pipe (AirState landing sequence)

**File:** `Code/SkaterController.Air.cs`

### Ground Feeler (normal air detection, now active)
```csharp
Vector3 localUp = ctx.realRotation.Up;
var traceStart  = ctx.GameObject.WorldPosition + localUp * startHeight;
var traceEnd    = ctx.GameObject.WorldPosition - localUp * reachDist;
var groundTrace = ctx.Scene.Trace.Sphere( 4f, traceStart, traceEnd ).Run();
```
Traces along `realRotation.Up` (board-up), not world-up. This means on steep ramps the feeler tilts with the board and catches the surface correctly.

### Snap Prevention
```csharp
float velocityDot = ctx.velocity.Dot( groundTrace.Normal );
if ( velocityDot > 10f ) return;
```
If velocity is moving away from the surface, don't land. Important for the very first frames after re-entry where the skater's position might briefly register near geometry.

### Gatekeeper
```csharp
if ( surfaceAngle >= 75f && !isSkateable ) return;
```
Prevents landing on non-skateable near-vertical surfaces (raw walls, etc.). Surfaces tagged `skateable`, `vert`, or with a `QpBuilder` component always pass.

### Landing Sequence (in order)
```csharp
// 1. Clear VertAir flag
ctx.Flags.Clear( SkaterFlag.VertAir );

// 2. Scrub into-surface velocity component
ctx.velocity -= groundTrace.Normal * ctx.velocity.Dot( groundTrace.Normal );

// 3. Align board to landing momentum direction
ctx.realRotation = Rotation.LookAt( surfaceVelocity.Normal, groundTrace.Normal );

// 4. Anti-sink snap
ctx.GameObject.WorldPosition = groundTrace.HitPosition + groundTrace.Normal * 1f;

// 5. Clear air spin
ctx.accumulatedAirSpin = 0f;

// 6. Store surface data, transition to Ground
ctx.groundNormal     = groundTrace.Normal;
ctx.lastSurfaceAngle = surfaceAngle;
ctx.SetState( SkaterState.Ground );
ctx.Flags.Set( SkaterFlag.JustLanded );
```
Board direction is set from the momentum vector projected onto the landing surface — if landing on the transition at 60°, the board faces along the slope the way it was moving. Anti-sink snap places the skater exactly 1 unit outside the surface normal. GroundState takes over immediately on the next frame.

---

## State Variable Summary

| Variable | Lives In | Purpose |
|---|---|---|
| `groundNormal` | `SkaterController` | Current surface the skater is riding; drives `slopeForward` and leave-detection direction |
| `lastSurfaceAngle` | `SkaterController` | Angle of last accepted surface; used by `wasOnVert`, spider-man guard |
| `wasOnVert` | Local, `GroundState` | Snapshot of whether last frame was vert — survives TryMove destruction |
| `preMoveVelocityZ` | Local, `GroundState` | Snapshot of velocity.z before TryMove — survives deck collision clipping |
| `SkaterFlag.VertAir` | `Flags` bag | Gate: activates Ghost, suppresses ground feeler, tells `AirState.OnEnter` to spawn Ghost |
| `vertGhostPos` | `SkaterController` | World position of the Ghost anchor (lip height Z) |
| `vertGhostNormal` | `SkaterController` | Outward wall normal stored at takeoff; used for horizontal Ghost traces |
| `accumulatedAirSpin` | `SkaterController` | Visual-only spin accumulator; cleared on land, drives model yaw offset in air |
