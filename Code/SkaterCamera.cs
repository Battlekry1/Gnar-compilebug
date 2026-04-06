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

    // --- Camera Collision ---
    // Sphere radius for the collision probe — large enough to prevent clipping but small enough to avoid false hits.
    [Property] public float CollisionRadius { get; set; } = 8f;
    // Minimum distance the camera is allowed to be from the focus point (skater head).
    // Prevents the camera from being rammed directly into the skater's face.
    [Property] public float MinCameraDistance { get; set; } = 30f;
    // How far to the side the side-feelers reach (THUG uses 8 Neversoft units, roughly 8 inches).
    [Property] public float SideFeelerRadius { get; set; } = 8f;

    private SkaterController skaterController;

    protected override void OnStart()
    {
        if ( Target != null )
        {
            skaterController = Target.Components.Get<SkaterController>();
        }
    }

    protected override void OnUpdate()
    {
        if ( Target == null || skaterController == null ) return;

        // Default to just looking the way the Skater is facing (Safe fallback)
        Vector3 lookDirection = Target.WorldRotation.Forward.WithZ(0);

        // Only use velocity for looking if we are actually moving fast enough! (Fixes the NaN explosion)
        var velocity = skaterController.Velocity.WithZ(0);
        if ( velocity.Length > 10f )
            lookDirection = velocity;

        // Failsafe: If lookDirection somehow breaks, don't crash the game
        if ( lookDirection.Length > 0.1f )
        {
            lookDirection = lookDirection.Normal;
            // Always keep the camera completely level with the horizon (Vector3.Up)
            Rotation targetRotation = Rotation.LookAt( lookDirection, Vector3.Up );

            // Smoothly rotate the Rig
            GameObject.WorldRotation = Rotation.Slerp( GameObject.WorldRotation, targetRotation, RotationSpeed * Time.Delta );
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