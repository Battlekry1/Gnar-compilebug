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
