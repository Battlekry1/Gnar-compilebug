# Option 3: Board-as-Bone Architecture Plan
## Goal: Scale to 50+ grab tricks with zero per-trick C# work

---

## Why This Matters

The current grab system approximates board position by averaging foot bones + hand correction.
It works for one trick but will be inconsistent across 50+ grabs because each pose places the
hand/feet at different positions. The only scalable solution (used by THUG internally) is to
make the board a bone inside the character skeleton — then every animation just keyframes the
board to exactly the right place.

THUG reference: `bone_board_root` in `subanimcontroller.cpp` — same concept.

---

## Step 1: Blender — Add `bone_board_root` to Hazzy's Armature

1. Open Hazzy's armature in Edit Mode
2. Add a new bone named **`bone_board_root`**
3. Parent it to the **root or hips bone** (NOT a foot — must be independent so grabs can reach anywhere)
4. Assign the **board mesh** to that bone (100% weight paint, or direct mesh parenting)
5. For the rest pose, leave `bone_board_root` at the board's default standing position

**For grab animations:**
- Pose the full trick (skater body + board)
- Keyframe `bone_board_root` to sit exactly where the board is gripped
- No approximation — the bone IS the board

**For non-grab airborne animations** (flip tricks, airborne idle):
- Leave `bone_board_root` at rest position — C# will override it via `BoardRig` for flips
- OR: skip `BoardRig` entirely and drive everything from animgraph float params (future cleanup)

Re-export to FBX/GLTF. Board geo is now part of the character mesh, skinned to `bone_board_root`.

---

## Step 2: ModelDoc / s&box Editor

- The board mesh is now baked into the character model — no separate `BoardRig` child object needed
- In `Skater.scene`: remove (or disable) the separate `BoardRig` child GameObject
- The board polygons respond to `bone_board_root` at runtime — zero overhead

---

## Step 3: C# Changes (SkaterController.cs)

### Remove (once one grab animation is confirmed working):
```csharp
[Property] public string GrabBoneName          // foot midpoint primary
[Property] public string GrabBoneNameAlt       // foot midpoint secondary
[Property] public string GrabHandBoneName      // hand correction bone
[Property] public float  GrabHandInfluenceTransition
[Property] public float  GrabHandInfluenceSettled
[Property] public Vector3 GrabBoneOffset

private float _grabBlend;
[Property] public float GrabBlendInSpeed;
[Property] public float GrabBlendOutSpeed;
```

And the entire board tracking block inside the airborne visual branch (~30 lines of
`TryGetBoneTransform` / `Vector3.Lerp` / `WorldPosition` / `WorldRotation` assignment).

### What stays:
```csharp
// This one line is all that's needed. Animgraph does the rest.
_skaterRenderer.Set( "is_grabbing", _isGrabbing );
```

The `_isGrabbing` latch (P key + direction) stays unchanged.
`BoardRig` LocalRotation assignments for flip tricks also stay — those aren't grab-related.

---

## Step 4: AnimGraph — Per-Grab States

For 50+ grabs, use an **integer parameter** instead of a bool:

```
grab_type  (int)
  0 = not grabbing
  1 = method
  2 = mute
  3 = indy
  4 = tail
  5 = nose
  ... etc.
```

In the AnimGraph State Machine:
- One `airborne → grab` transition: `grab_type > 0`
- One `grab → airborne` transition: `grab_type == 0`
- The grab state uses a **blend tree** keyed on `grab_type` (or separate states per trick)

C# change:
```csharp
// Replace the bool with an int:
_skaterRenderer.Set( "grab_type", _grabType ); // 0 = none, 1..N = trick index
```

---

## Step 5: The 50+ Trick Workflow

Once the rig is set up, every new grab is:

1. In Blender: pose skater + keyframe `bone_board_root` in grip position
2. Export → ModelDoc bakes it
3. In AnimGraph: add new blend node or state for that `grab_type` value
4. In C#: add a new `grab_type` integer value constant (or enum) — **no new logic**

That's the full pipeline. C# is stable; all creative work lives in Blender + AnimGraph.

---

## Current Status (April 2026)

- [x] `Grab` input action bound to P key (`ProjectSettings/Input.config`)
- [x] `_isGrabbing` latch — activates on P + Left, holds until P released
- [x] `is_grabbing` animgraph bool param wired up
- [x] `method_grab` AnimGraph state plays the animation correctly
- [x] Temporary foot/hand bone tracking (current workaround — will be removed)
- [ ] **Blender: add `bone_board_root` to Hazzy's skeleton** ← BLOCKING
- [ ] Re-export model with board bone
- [ ] Verify `bone_board_root` readable via `TryGetBoneTransform` in s&box
- [ ] Strip foot/hand tracking code, replace with single bone read (then remove that too)
- [ ] Switch `is_grabbing` bool to `grab_type` int for multi-trick support
- [ ] Add 2nd grab trick to validate pipeline
- [ ] Scale to remaining tricks

---

## Notes

- `TryGetBoneTransform("bone_board_root", out Transform t)` — the s&box API to read a bone's world transform
- If the board mesh must remain a separate object for physics reasons, use a **locator bone** instead:
  board mesh stays as `BoardRig`, but every frame snap it to `bone_board_root` via `TryGetBoneTransform` (1 line)
- THUG used `CRCD(0x98971faf, "bone_board_root")` — hashed bone lookup, same idea
