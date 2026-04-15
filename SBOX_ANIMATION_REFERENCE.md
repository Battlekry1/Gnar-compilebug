# s&box Animation API Reference
> Verified against live API docs — April 2026

---

## Core Component: `SkinnedModelRenderer`

Get a reference from the model's GameObject:
```csharp
var renderer = SkaterVisualModel.Components.Get<SkinnedModelRenderer>();
```

### Key Properties

| Property | Type | Purpose |
|---|---|---|
| `AnimationGraph` | `AnimationGraph` | The .agram asset driving the model |
| `Sequence` | `string` | Direct sequence playback (bypasses animgraph) |
| `UseAnimGraph` | `bool` | Set `false` to use `Sequence` instead of graph |
| `PlaybackRate` | `float` | Speed multiplier (1 = normal) |
| `Parameters` | `ParameterAccessor` | Object for reading/writing animgraph params |
| `Morphs` | morph accessor | Morph / blend shape access |

---

## Setting Animgraph Parameters

### Via `renderer.Set()` — shorthand directly on the component
```csharp
renderer.Set( "speed",    velocity.Length );                        // float
renderer.Set( "grounded", isGrounded );                             // bool
renderer.Set( "grind",    CurrentState == SkaterState.Grind );      // bool
renderer.Set( "lean",     GrindLeanNormalized );                    // float -1..1
renderer.Set( "state",    (int)CurrentState );                      // int
renderer.Set( "look_dir", lookVector );                             // Vector3
renderer.Set( "rotation", someRotation );                           // Rotation
```

### Via `renderer.Parameters.Set()` — same result, through ParameterAccessor
```csharp
renderer.Parameters.Set( "speed", velocity.Length );
```

### Reading back
```csharp
float   speed    = renderer.GetFloat( "speed" );
bool    grounded = renderer.GetBool( "grounded" );
int     state    = renderer.GetInt( "state" );
Vector3 dir      = renderer.GetVector( "look_dir" );
Rotation rot     = renderer.GetRotation( "rotation" );
```

### Supported parameter types
`float`, `bool`, `int`, `Vector3`, `Rotation`

> **Parameter names are string keys** — they must exactly match names defined in your `.agram` file.

---

## Triggers (One-shot events)

There is no dedicated `Trigger()` method. Two patterns:

```csharp
// Pattern A: set true this frame, clear it next frame
renderer.Set( "b_jump", true );
// next OnUpdate: renderer.Set( "b_jump", false );

// Pattern B: listen to anim tag events fired from within the animgraph
renderer.OnAnimTagEvent   += ( tag ) => { /* tag name fired from graph */ };
renderer.OnFootstepEvent  += ( ev )  => { /* footstep hit */ };
renderer.OnSoundEvent     += ( ev )  => { /* sound event */ };
renderer.OnGenericEvent   += ( ev )  => { /* generic event */ };
```

---

## Direct Sequence Playback (no animgraph)

Use when you just want to play a named sequence baked into the `.vmdl`:
```csharp
renderer.UseAnimGraph = false;
renderer.Sequence     = "skate_idle";
renderer.PlaybackRate = 1f;
```

Sequence names come from the model's source — check the Model Viewer in s&box.

---

## Inspecting AnimationGraph Params at Runtime

Useful for debugging what params a graph actually exposes:
```csharp
var graph = renderer.AnimationGraph;

for ( int i = 0; i < graph.ParamCount; i++ )
{
    string name = graph.GetParameterName( i );
    var    type = graph.GetParameterType( i );
    Log.Info( $"[ANIM] Param {i}: {name} ({type})" );
}

// Lookup by name:
bool exists = graph.TryGetParameterIndex( "speed", out int idx );
var  param  = graph.GetParameter<float>( "speed" );
```

---

## IK (Inverse Kinematics)

```csharp
// Set IK target — writes 3 params: ik.{name}.enabled, ik.{name}.position, ik.{name}.rotation
renderer.SetIk( "left_hand", ikTransform );

// Clear IK — sets ik.{name}.enabled = false
renderer.ClearIk( "left_hand" );
```

---

## Bones

```csharp
// Get a bone's child GameObject (requires CreateBoneObjects = true on the renderer)
var boneGO = renderer.GetBoneObject( "spine_1" );

// Get bone transform (world space)
renderer.TryGetBoneTransform( "head", out Transform worldT );

// Get bone transform (local/parent space)
renderer.TryGetBoneTransformLocal( "head", out Transform localT );

// After-animation transform (before procedural/physics bones)
renderer.TryGetBoneTransformAnimation( "head", out Transform animT );

// Dump all bone transforms at once
Transform[] all = renderer.GetBoneTransforms( worldSpace: true );
```

---

## CitizenAnimationHelper (built-in helper for the Citizen model)

A convenience `Component` that wraps common citizen animgraph params.
Good reference for how to structure your own animation helper class.

```csharp
var anim = Components.Get<CitizenAnimationHelper>();

// Drive movement
anim.WithVelocity( velocity );
anim.WithWishVelocity( wishVelocity );

// State flags
anim.IsGrounded = isGrounded;
anim.DuckLevel  = crouchAmount;   // 0..1
anim.MoveStyle  = CitizenAnimationHelper.MoveStyles.Auto;

// One-shot triggers
anim.TriggerJump();
anim.TriggerDeploy();
```

---

## OUTDATED — Do Not Use

These are **entity-era API** that no longer exist in the Scene/Component system.
Any AI or tutorial using these is out of date:
```csharp
// ❌ OLD
SetAnimBool( "grounded", true );
SetAnimFloat( "speed", 100f );
SetAnimParameter( "weight", 0.5f );
AnimationHelper.SetAnimBool( ... );
```

---

## Recommended Pattern for Gnar

Call this at the end of `OnUpdate()`, after `WorldRotation` is already set:

```csharp
var renderer = SkaterVisualModel?.Components.Get<SkinnedModelRenderer>();
if ( renderer != null )
{
    renderer.Set( "speed",   velocity.Length );
    renderer.Set( "grounded", isGrounded );
    renderer.Set( "in_air",  CurrentState == SkaterState.Air );
    renderer.Set( "grind",   CurrentState == SkaterState.Grind );
    renderer.Set( "manual",  CurrentState == SkaterState.Manual );
    renderer.Set( "bail",    CurrentState == SkaterState.Bail );
    renderer.Set( "lean",    GrindLeanNormalized );   // -1..1 for grind/manual balance
    renderer.Set( "switch",  isSwitch );
}
```

Parameter names on the right must match what you define in the `.agram` file in s&box's Animgraph Editor.

---

## AnimGraph Editor — Hard-Won Facts (Gnar session, April 2026)

### File format
The animgraph file is `.vanmgrph`, stored as KV3 text. It can be read and edited manually if needed.
The internal class is `CAnimationGraph`. All nodes live flat in `m_nodeManager.m_nodes`.

### Node types confirmed working
| Class | Purpose |
|---|---|
| `CSequenceAnimNode` | Plays a named animation sequence from the `.vmdl` |
| `CStateMachineAnimNode` | State machine container — outputs one active state's pose |
| `CLookAtAnimNode` | IK look-at on a bone chain |
| `CRootAnimNode` | Final output — must be at the end of the chain |
| **Bone Mask** | Blends two poses by per-bone weights — `Child 1` = base, `Child 2` = overlay |

### Root canvas layout
Nodes on the root canvas wire left-to-right into `CRootAnimNode`:
```
[CSequenceAnimNode / CStateMachineAnimNode] → [CLookAtAnimNode] → [CRootAnimNode]
```

### State Machine — critical rules
- **The state machine canvas only creates states**, not nodes. You cannot right-click to add animation nodes inside it.
- Animation nodes (e.g. `CSequenceAnimNode`) live on the **root canvas** and are referenced by states via `m_inputConnection`.
- To assign an animation to a state: **drag the animation file from the Asset Browser onto the state bubble** in the state machine canvas.
- States connect to their animation via `m_inputConnection.m_nodeID`. A null ID (`4294967295`) means no animation assigned — the state will play the bind pose.
- `m_bIsStartState = true` marks the default entry state.
- `m_bLoop = false` on a `CSequenceAnimNode` causes the animation to freeze on the last frame. **Always set `m_bLoop = true`** for locomotion sequences.

### Transitions
Each state has a `m_transitions` array. Each transition has:
- `m_destState` — ID of the target state
- `m_conditions` — array of `CParameterAnimCondition`. **Empty array = unconditional, fires immediately.**
- `m_blendDuration` — crossfade time in seconds (0.2 is a good default)
- `m_bReset = true` — restart the destination animation from frame 0

`CParameterAnimCondition` fields:
- `m_comparisonOp = 0` → equals
- `m_paramID` → ID of the bool/float/int parameter
- `m_comparisonValue.m_nType = 1` → bool; `.m_data = true/false`

### LookAt node — CLookAtAnimNode
- `m_target = "VectorParameter"` — **must be set to this, not "LookTarget"**. If set to "LookTarget" the C# `Set()` calls are completely ignored.
- `m_param` → ID of a `CVectorAnimParameter` — the look-at world/local position
- `m_weightParam` → ID of a `CFloatAnimParameter` — IK blend weight (0 = off, 1 = full)
- `m_lookatChainName` — bone chain name defined in the `.vmdl` (e.g. `"LookAt"`)
- `m_attachmentName` — attachment point on the chain tip (e.g. `"eyes"`)
- The vector written via `Set("look_at", v)` is **local-space position relative to the model root**, not a direction vector.

### Parameter types in .vanmgrph
| Class | C# Set() type | Notes |
|---|---|---|
| `CFloatAnimParameter` | `float` | Has `m_fMinValue`, `m_fMaxValue`, `m_fDefaultValue` |
| `CBoolAnimParameter` | `bool` | Has `m_bDefaultValue` |
| `CIntAnimParameter` | `int` | |
| `CVectorAnimParameter` | `Vector3` | Has `m_defaultValue = [x,y,z]` |

Each parameter has a unique `m_id` integer. Transition conditions reference parameters by this ID, not by name.

### What Set() does when a parameter doesn't exist
Nothing. No error, no warning. The animgraph silently ignores writes to unknown parameter names. **Always confirm the parameter exists in the `.vanmgrph` file before debugging C# logic.**

### 1D Blendspace
- Blends between two animation clips along a float axis.
- Place on the **root canvas** (not inside the state machine).
- Set parameter to a `CFloatAnimParameter` (e.g. `crouch_amount`, 0–1).
- Sample at 0.0 = standing clip, 1.0 = crouching clip.
- Wire output → into whatever comes next (LookAt, Root, etc.).
- This is the correct node for smooth float-driven blends (crouch, speed blend). Use the state machine for discrete state changes.

### Animation sequence names
Sequence names in `CSequenceAnimNode.m_sequenceName` must **exactly match** the `name` field in the model's `AnimationList` inside the `.vmdl`. Check the `.vmdl` AnimFile entries to confirm spelling.

### OnUpdate vs OnPreRender
- Write animgraph parameters in **`OnUpdate`**, not `OnPreRender`.
- The animgraph evaluates between OnUpdate and render. Writing in OnPreRender causes a one-frame lag where the graph overwrites your values before they take effect.

### Bone Mask node
- Confirmed present in editor as **"Bone Mask"** — pink node.
- Inputs: `Child 1` (base pose), `Child 2` (overlay pose).
- Per-bone weights configured in the node's properties panel: `0.0` = use Child 1, `1.0` = use Child 2.
- Has a blend weight input (float or bool) to control overall overlay strength.
- If weight input only accepts float, drive it from C# with `renderer.Set("holding_board_weight", HoldingBoard ? 1f : 0f)`.
- A weight of 0.0 is a clean passthrough — safe to leave always-connected.
- Bone names must exactly match the skeleton in the `.vmdl` (verify in Model Viewer → Skeleton tab).
