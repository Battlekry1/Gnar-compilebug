using System;
using Sandbox;

namespace Gnar;

public sealed class SkaterCamera : Component
{
    [Property] public GameObject Target { get; set; }
    [Property] public float OrbitDistance { get; set; } = 150f;
    [Property] public float OrbitHeight { get; set; } = 70f;
    [Property] public float FollowSpeed { get; set; } = 10f;
    [Property] public float RotationSpeed { get; set; } = 5f;

    // --- Free Look ---
    [Property, Group("Free Look")] public float FreeLookSensitivity { get; set; } = 0.15f;
    [Property, Group("Free Look")] public float FreeLookPitchMin { get; set; } = -40f;
    [Property, Group("Free Look")] public float FreeLookPitchMax { get; set; } = 75f;

    // --- Camera Collision ---
    [Property] public float CollisionRadius { get; set; } = 8f;
    [Property] public float MinCameraDistance { get; set; } = 30f;
    [Property] public float SideFeelerRadius { get; set; } = 8f;

    private GnarPlayerController _playerController;
    private SkatingState _skatingState;

    // Free-look state
    private bool _freeLookActive = false;
    private float _freeLookYaw   = 0f;
    private float _freeLookPitch = 15f; // slight downward tilt as starting default

    protected override void OnStart()
    {
        if ( Target != null )
        {
            _playerController = Target.Components.Get<GnarPlayerController>();
            _skatingState = _playerController?.CurrentState as SkatingState;
        }
    }

    protected override void OnUpdate()
    {
        if ( Target == null || _playerController == null ) return;

        // Resolve the skating state each frame in case a state swap happened.
        _skatingState = _playerController.CurrentState as SkatingState;

        // ── FREE LOOK TOGGLE ─────────────────────────────────────────────────────
        // Right-click (FreeLook action) toggles a free-look orbit mode.
        // When active: mouse movement rotates the camera; no auto-follow.
        // When inactive: normal velocity-follow resumes from the current yaw.
        if ( Input.Pressed( "FreeLook" ) )
        {
            _freeLookActive = !_freeLookActive;
            if ( _freeLookActive )
            {
                // Seed yaw/pitch from whichever direction the camera is already facing
                // so there's no pop on entry.
                var current = GameObject.WorldRotation.Angles();
                _freeLookYaw   = current.yaw;
                _freeLookPitch = MathX.Clamp( -current.pitch, FreeLookPitchMin, FreeLookPitchMax );
            }
            Mouse.Visible = !_freeLookActive;
        }

        Rotation cameraRig;

        if ( _freeLookActive )
        {
            // Mouse delta drives yaw/pitch; camera is stationary when mouse is still.
            var delta = Mouse.Delta;
            if ( delta.LengthSquared > 0f )
            {
                _freeLookYaw   -= delta.x * FreeLookSensitivity;
                _freeLookPitch  = MathX.Clamp( _freeLookPitch - delta.y * FreeLookSensitivity,
                                               FreeLookPitchMin, FreeLookPitchMax );
            }
            cameraRig = Rotation.FromYaw( _freeLookYaw ) * Rotation.FromPitch( _freeLookPitch );
            GameObject.WorldRotation = cameraRig;
        }
        else
        {
            // Normal auto-follow: lock yaw to velocity direction.
            Vector3 lookDirection = Target.WorldRotation.Forward.WithZ( 0 );
            var velocity = _skatingState != null ? _skatingState.Velocity.WithZ( 0 ) : Vector3.Zero;
            if ( velocity.Length > 10f )
                lookDirection = velocity;

            if ( lookDirection.Length > 0.1f )
            {
                lookDirection = lookDirection.Normal;
                Rotation targetRotation = Rotation.LookAt( lookDirection, Vector3.Up );
                GameObject.WorldRotation = Rotation.Slerp( GameObject.WorldRotation, targetRotation, RotationSpeed * Time.Delta );
            }

            // Keep free-look yaw in-sync so re-entering free look has no pop.
            _freeLookYaw   = GameObject.WorldRotation.Angles().yaw;
            _freeLookPitch = 15f;
            cameraRig      = GameObject.WorldRotation;
        }

        // Focus point — the spot the camera orbits around (above the skater's head).
        Vector3 center          = Target.WorldPosition + (Vector3.Up * OrbitHeight);

        // Ideal orbit position behind the focus — no collision applied yet.
        Vector3 desiredPosition = center + GameObject.WorldRotation.Backward * OrbitDistance;

        // ── CAMERA COLLISION ─────────────────────────────────────────────────────
        // Trace against desiredPosition (not the current lerped position) so walls
        // are detected proactively — the camera snaps in front of geometry before
        // it ever arrives there. Fixes the "lerp blends through the wall" problem.

        // 1. Main feeler — sphere cast from focus toward the ideal camera position.
        var mainTrace = Scene.Trace
            .Sphere( CollisionRadius, center, desiredPosition )
            .IgnoreGameObjectHierarchy( Target )
            .Run();

        Vector3 finalPosition;
        if ( mainTrace.Hit )
        {
            // Snap immediately to the collision point — no lerp blending through walls.
            Vector3 toCamera  = desiredPosition - center;
            float   rayLength = toCamera.Length;
            float   hitDist   = MathF.Max( mainTrace.Fraction * rayLength, MinCameraDistance );
            finalPosition = center + toCamera.Normal * hitDist;
        }
        else
        {
            // No obstacle — smooth follow toward the desired position normally.
            finalPosition = Vector3.Lerp( GameObject.WorldPosition, desiredPosition, FollowSpeed * Time.Delta );
        }

        // 2. Side feelers — push camera away from walls to either side.
        //    Check left first; only check right if left is clear (matches THUG structure).
        //    Bug fix: was using -= which pushed INTO the wall; corrected to +=.
        Vector3 camRight = GameObject.WorldRotation.Right;

        var leftProbe = finalPosition - camRight * SideFeelerRadius;
        var leftTrace = Scene.Trace.Ray( finalPosition, leftProbe )
            .IgnoreGameObjectHierarchy( Target )
            .Run();

        if ( leftTrace.Hit )
        {
            // Push camera RIGHT by the penetration amount.
            finalPosition += leftTrace.EndPosition - leftProbe;
        }
        else
        {
            var rightProbe = finalPosition + camRight * SideFeelerRadius;
            var rightTrace = Scene.Trace.Ray( finalPosition, rightProbe )
                .IgnoreGameObjectHierarchy( Target )
                .Run();

            if ( rightTrace.Hit )
            {
                // Push camera LEFT by the penetration amount.
                finalPosition += rightTrace.EndPosition - rightProbe;
            }
        }
        // ─────────────────────────────────────────────────────────────────────────

        GameObject.WorldPosition = finalPosition;
    }
}