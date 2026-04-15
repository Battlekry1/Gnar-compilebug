# Modular Trick Synthesizer — Animation Stem Architecture
## Goal: Generate 50+ tricks from ~10 raw animations using bone masking

---

## Core Concept

Instead of hand-animating every trick (Kickflip, Varial Kickflip, Hardflip, etc.),
animate only the **distinct movements** each limb makes. The AnimGraph mixes limbs
together at runtime using **Bone Mask** nodes, producing combinatorial trick variety
from a small library of "stems."

A Kickflip and a Varial Kickflip share the same left-foot flick — the only difference
is what the back foot does. Animate each foot motion once, combine freely.

---

## s&box Feasibility — CONFIRMED

| Feature | s&box Support | Node Type |
|---------|--------------|-----------|
| Bone masking (play anim on specific bones only) | YES | `CBoneMask` |
| Layered blending (stack anims on different body parts) | YES | `CLayerBlend` with per-layer bone mask + weight |
| Additive animation (layer on top of base pose) | YES | `CAdd` / `CSubtract` |
| Speed/playback control from C# | YES | `CSpeedScale` + float param |
| Per-bone weight lists | YES | Defined in ModelDoc (`.vmdl`), referenced by name |
| C# bone override fallback | YES | `SetBoneTransform()` on `SkinnedModelRenderer` |

### How Bone Masking Works in Practice
1. In **ModelDoc** (`.vmdl`): define weight lists like `"LeftLegOnly"` —
   set `LeftUpLeg`, `LeftLeg`, `LeftFoot`, `LeftToeBase` to weight `1.0`,
   everything else to `0.0`.
2. In **AnimGraph**: drop a `BoneMask` node. Feed Pose A (base) and Pose B
   (the stem animation). Set the weight list to `"LeftLegOnly"`.
3. Result: the engine plays the stem animation ONLY on the left leg bones,
   while the rest of the body follows whatever else is playing.

---

## The Raw Material: Animation Stems Needed

### Front Foot (Left Leg) — 4 stems
| # | Stem Name | Motion | Used In |
|---|-----------|--------|---------|
| 1 | `front_slide_up` | Foot slides up the board (ollie bone level) | Ollie, Nollie setup |
| 2 | `front_kick_heel` | Foot kicks out heelside (left) | Kickflip, Varial Kick, Hardflip |
| 3 | `front_kick_toe` | Foot kicks out toeside (right) | Heelflip, Varial Heel, Inward Heel |
| 4 | `front_tuck` | Knee bends up, foot clears the spinning board | Pop Shuvit, FS Shuvit (front foot passive) |

### Back Foot (Right Leg) — 4 stems
| # | Stem Name | Motion | Used In |
|---|-----------|--------|---------|
| 5 | `back_pop` | Stomp tail down (standard ollie snap) | Ollie, Kickflip, Heelflip |
| 6 | `back_scoop_back` | Scoop tail backward (backside rotation) | Pop Shuvit, Varial Kick |
| 7 | `back_scoop_front` | Scoop tail forward (frontside rotation) | FS Shuvit, Hardflip, Inward Heel |
| 8 | `back_tuck` | Knee tucks up, passive | Nollie variants (back foot passive) |

### Board Bone (`bone_board_root`) — 2 stems
| # | Stem Name | Motion | Used In |
|---|-----------|--------|---------|
| 9 | `board_flip` | 360° rotation on the long axis (kickflip/heelflip spin) | All flip tricks |
| 10 | `board_shuv` | 180° rotation on the vertical axis (shuvit spin) | All shuvit tricks |

### Upper Body — 2–3 optional stems (lower priority)
| # | Stem Name | Motion | Used In |
|---|-----------|--------|---------|
| 11 | `arms_balanced` | Arms out for balance during flip tricks | Default air upper body |
| 12 | `arms_catch` | Hand reaches down to catch/stop the board | Kick/heelflip catch moment |
| 13 | `torso_lean` | Slight lean matching trick direction | Polish layer |

**Total: 10 required stems + 3 optional = all flip tricks covered.**

---

## The Trick Matrix: Digital Input → Stem Combos

### Flip Tricks (Flip button + direction)

| Input Combo | Trick Name | Front Foot | Back Foot | Board |
|-------------|-----------|------------|-----------|-------|
| Flip only | Kickflip | `front_kick_heel` | `back_pop` | `board_flip` |
| Flip + Right | Heelflip | `front_kick_toe` | `back_pop` | `board_flip` (reversed) |
| Flip + Down | Pop Shuvit | `front_tuck` | `back_scoop_back` | `board_shuv` |
| Flip + Up | FS Shuvit | `front_tuck` | `back_scoop_front` | `board_shuv` (reversed) |
| Flip + Down-Left | Varial Kickflip | `front_kick_heel` | `back_scoop_back` | `board_flip` + `board_shuv` |
| Flip + Down-Right | Varial Heelflip | `front_kick_toe` | `back_scoop_back` | `board_flip` (rev) + `board_shuv` |
| Flip + Up-Left | Hardflip | `front_kick_heel` | `back_scoop_front` | `board_flip` + `board_shuv` (rev) |
| Flip + Up-Right | Inward Heelflip | `front_kick_toe` | `back_scoop_front` | `board_flip` (rev) + `board_shuv` (rev) |

### Grab Tricks (Grab button + direction) — uses `bone_board_root` (Option 3 plan)
These are full-body keyframed poses. NOT stem-based — each grab is a single animation
because the whole body contorts uniquely. This is the `bone_board_root` pipeline from
`GRAB_BOARD_BONE_PLAN.md`.

### Grind Tricks — FREE from the stem system
Grinds are essentially just "which part of the board touches the rail" — these come from
the balance posing + `bone_board_root` orientation. Many grind poses can reuse the same
foot tuck/extension stems with different board angles.

---

## C# Architecture: The Trick Lookup

```csharp
// The input buffer fires during the pop window (~0.1s after Jump)
// C# checks what's held and maps to stems:

public struct TrickDefinition
{
    public string FrontFootStem;   // AnimGraph state/param to fire
    public string BackFootStem;
    public string BoardStem;
    public float BoardFlipDir;     // 1 = normal, -1 = reversed
    public float BoardShuvDir;     // 1 = backside, -1 = frontside
    public string DisplayName;
}

// Dictionary keyed on (direction, button) combos:
// ("left", "flip")  → Kickflip definition
// ("down", "flip")  → Pop Shuvit definition
// etc.
```

The AnimGraph receives:
- `front_foot_stem` (int or string param) — which front foot anim to play
- `back_foot_stem` (int or string param) — which back foot anim to play
- `board_flip_speed` (float) — board X-axis spin speed (0 = none, 1 = normal, -1 = reversed)
- `board_shuv_speed` (float) — board Y-axis spin speed
- `trick_playback_speed` (float) — driven by charge time for "steeze" control

---

## AnimGraph Structure (Layered)

```
Root
├── Base Layer (full body)
│   └── State Machine: idle → coasting → charging → airborne → grind → manual
│
├── Front Foot Layer (BoneMask: "LeftLegOnly")
│   └── Selector: picks front foot stem by `front_foot_stem` param
│       ├── front_slide_up
│       ├── front_kick_heel
│       ├── front_kick_toe
│       └── front_tuck
│
├── Back Foot Layer (BoneMask: "RightLegOnly")
│   └── Selector: picks back foot stem by `back_foot_stem` param
│       ├── back_pop
│       ├── back_scoop_back
│       ├── back_scoop_front
│       └── back_tuck
│
├── Board Layer (BoneMask: "BoardBoneOnly")
│   └── Driven by board_flip_speed + board_shuv_speed params
│       (or C# SetBoneTransform as current flip trick system does)
│
└── Upper Body Layer (BoneMask: "UpperBody") [optional polish]
    └── arms_balanced / arms_catch blended by trick phase
```

Each layer uses `CLayerBlend` → only activates during airborne trick state.
On ground/grind/manual, layer weights go to 0 and the base layer owns the full body.

---

## ModelDoc Weight Lists to Create

Define these in the `.vmdl` file for the skater model:

| Weight List Name | Bones at 1.0 | Purpose |
|-----------------|--------------|---------|
| `LeftLegOnly` | LeftUpLeg, LeftLeg, LeftFoot, LeftToeBase | Front foot stems |
| `RightLegOnly` | RightUpLeg, RightLeg, RightFoot, RightToeBase | Back foot stems |
| `BoardBoneOnly` | bone_board_root | Board spin layer |
| `UpperBody` | Spine, Spine1, Spine2, Neck, Head, L/R Shoulder, L/R Arm, L/R ForeArm, L/R Hand + fingers | Arms/torso polish |

---

## The "Charge Flick" / Steeze Mechanic

Player holds the trick button longer = trick plays slower and more stylishly.

```
charge_time (0.0 → 1.0, how long button was held before release)
    ↓
trick_playback_speed = Lerp(1.5, 0.7, charge_time)
    ↓
Short tap  → fast, snappy trick (1.5x speed)
Long hold  → slow, stylish trick (0.7x speed, more hangtime feel)
```

This single float param feeds into `CSpeedScale` nodes on the stem layers.

---

## Outsourcing Strategy

### What to commission (5 full-body FBX files):
1. **Ollie** — extracts: `front_slide_up`, `back_pop`, `arms_balanced`
2. **Kickflip** — extracts: `front_kick_heel`, `arms_catch`
3. **Heelflip** — extracts: `front_kick_toe`
4. **Pop Shuvit** — extracts: `front_tuck`, `back_scoop_back`
5. **FS Shuvit** — extracts: `back_scoop_front`

**5 animations purchased → 8+ distinct flip tricks generated.**
Add the optional `back_tuck` (from any trick where back foot is passive) and you unlock
nollie variants too.

### What you animate yourself (for testing):
Rough placeholder stems in Blender — just move the relevant foot, set 2 keyframes, export.
The system doesn't care about quality yet, only about proving the layer blending works.

---

## Implementation Order

- [ ] **Phase 1: Weight Lists** — Add `LeftLegOnly` and `RightLegOnly` to ModelDoc
- [ ] **Phase 2: Test Stems** — Animate 2 rough stems in Blender (`front_kick_heel`, `back_pop`)
- [ ] **Phase 3: AnimGraph Layers** — Add BoneMask + LayerBlend nodes for front/back foot
- [ ] **Phase 4: C# Trick Lookup** — Build the input combo → stem mapping dictionary
- [ ] **Phase 5: Prove It** — Fire a Kickflip in the Anim Gym using layered stems
- [ ] **Phase 6: Board Bone** — Integrate `bone_board_root` (from GRAB_BOARD_BONE_PLAN.md)
- [ ] **Phase 7: Expand** — Add remaining stems, grabs, grind poses
- [ ] **Phase 8: Polish** — Upper body layer, steeze/charge mechanic, catch timing

---

## Related Documents
- `GRAB_BOARD_BONE_PLAN.md` — Board-as-bone architecture for grab tricks
- `VERT_MECHANIC.md` — Vert/halfpipe physics (ghost skater algorithm)

---

## Key s&box API References
- `CBoneMask` AnimGraph node — blends two poses per bone weight list
- `CLayerBlend` AnimGraph node — stacks multiple layers with independent bone masks
- `CSpeedScale` AnimGraph node — playback speed driven by float param
- `CSelector` / `CChoice` AnimGraph nodes — pick animation by parameter value
- ModelDoc weight lists — per-bone float weights (0.0–1.0), referenced by name in AnimGraph
- `SkinnedModelRenderer.Set(param, value)` — drive AnimGraph params from C#
- `SkinnedModelRenderer.SetBoneTransform()` — fallback for procedural bone control
