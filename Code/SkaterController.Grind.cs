using Sandbox;
using System;
using System.Linq; // Needed for the path search

namespace Gnar;

// THIS is the line that fixes it. It links back to your main SkatingState.
public partial class SkatingState
{
    public bool isGrinding => CurrentState == SkaterState.Grind;
    private float grindSnapHeight = 1.5f; // Distance from board to rail

    public void HandleGrindState()
    {
        // Drain the post-exit cooldown — blocks re-snap while Grind is still held.
        if ( _grindSnapCooldown > 0f )
            _grindSnapCooldown -= Time.Delta;

        // Detection pass — only runs when airborne and not already grinding.
        // Lives in step 3 (post-physics) so ground/vert transitions in step 2 settle first.
        if ( !isGrounded && !isGrinding && _grindSnapCooldown <= 0f && Input.Down( "Grind" ) )
        {
            var nearbyRails = Scene.GetAllComponents<ProceduralRail>();

            float closestDistance = 100f;
            ProceduralRail closestRail = null;
            Vector3 snapPoint = Vector3.Zero;
            Vector3 railTangent = Vector3.Zero;

            foreach ( var rail in nearbyRails )
            {
                var point = rail.GetNearestPoint( GameObject.WorldPosition );
                var dist = Vector3.DistanceBetween( GameObject.WorldPosition, point );

                if ( dist < closestDistance )
                {
                    closestDistance = dist;
                    closestRail = rail;
                    snapPoint = point;
                    railTangent = rail.GetTangent();
                }
            }

            if ( closestRail != null )
            {
                // Determine which way we're travelling along the rail.
                float dot = velocity.Dot( railTangent );
                float sign = dot >= 0f ? 1f : -1f;

                // Cache signed direction for per-frame physics in GrindState.
                _activeRail = closestRail;
                _grindRailDir = railTangent * sign;

                // Bake the air spin so we know if the skater landed on the rail backward.
                realRotation = realRotation * Rotation.FromYaw( accumulatedAirSpin );
                accumulatedAirSpin = 0f;

                // Level the skater upright on rail entry — strip any vert surface tilt.
                realRotation = Rotation.FromYaw( realRotation.Yaw() );

                // Kill perpendicular velocity — keep only the along-rail component.
                velocity = _grindRailDir * Math.Abs( dot );

                // THUG Rail_Speed_Boost: unconditional kick along the rail.
                // Guarantees minimum entry speed even if ground speed was zero.
                velocity += _grindRailDir * GrindSpeedBoost;

                SetState( SkaterState.Grind );
                Log.Info( $"[GRIND] Locked! Speed: {velocity.Length:F1}" );
            }
        }
    }

    private class GrindState : ISkaterState
    {
        // Distinguishes a balance-bail exit from a normal jump/end-of-rail exit.
        // OnExit reads this to decide whether to carry lean state over or wipe it.
        private bool _exitedViaBail = false;

        public bool CanEnter( SkatingState ctx ) => true;

        // ── PHASE 2: BALANCE SETUP ────────────────────────────────────────────────
        public void OnEnter( SkatingState ctx )
        {
            _exitedViaBail = false;
            ctx.Audio?.StopRolling();
            ctx.Audio?.PlayGrindStart();

            // ── Same-rail vs. fresh-rail ──────────────────────────────────────────
            // THUG: SetUp() compares mOldRailNode; same rail = harder, fresh = easier.
            var railId   = ctx._activeRail.GameObject.Id;
            bool sameRail = railId == ctx._lastGrindRailId && ctx._lastGrindRailId != Guid.Empty;

            if ( sameRail )
            {
                ctx._grindTime += ctx.SameRailAddTime;
            }
            else
            {
                ctx._grindTime   = MathF.Max( 0f, ctx._grindTime - ctx.FreshRailSubTime );
                ctx._grindCheese = 0f; // variety resets cheese penalty
            }
            ctx._lastGrindRailId = railId;

            // ── Carry-over lean velocity (THUG: Repeat_Multiplier) ────────────────
            if ( ctx._grindLeanDir != 0f )
            {
                ctx._grindLeanDir *= ctx.LeanDirRepeatMult;
                float minVel = ctx.LeanDirRepeatMin;
                if ( MathF.Abs( ctx._grindLeanDir ) < minVel )
                    ctx._grindLeanDir = minVel * MathF.Sign( ctx._grindLeanDir );
            }
            else
            {
                // First-ever grind: randomise starting drift direction
                ctx._grindLeanDir = ctx.LeanDirRepeatMin * (Random.Shared.Next( 2 ) == 0 ? 1f : -1f);
            }

            // ── Carry-over lean position (THUG: Lean_Repeat_Multiplier) ──────────
            ctx._grindLean *= ctx.LeanRepeatMult;

            // ── Apply leftover cheese to initial lean ─────────────────────────────
            // Cheese is whatever decayed from the previous grind.  Short grinds means
            // cheese never fully decays, so each re-entry starts further off-centre.
            float leanSign = ctx._grindLean != 0f
                ? MathF.Sign( ctx._grindLean )
                : MathF.Sign( ctx._grindLeanDir );
            ctx._grindLean += ctx._grindCheese * leanSign;

            // Hard-bail guard: cheese alone must not exceed the bail threshold
            if ( MathF.Abs( ctx._grindLean ) > ctx.LeanBailAngle )
            {
                ctx._grindLean    = ctx.LeanBailAngle * 0.9f * MathF.Sign( ctx._grindLean );
                ctx._grindLeanDir = MathF.Sign( ctx._grindLeanDir ) * ctx.LeanBailAngle;
            }

            // ── Reset cheese to initial value (starts decaying this grind) ────────
            ctx._grindCheese = ctx.CheeseInitial;

            // ── Reset safe-period guard ────────────────────────────────────────────
            ctx._balanceSafeTimer = 0f;
            ctx._balanceReleased  = false;

            // ── Initial position snap ─────────────────────────────────────────────
            // Snap to the nearest point on the rail immediately so that the first
            // OnFixedUpdate frame has a valid t value. Without this, approaching from
            // behind the rail start or far to the side produces t < 0 or t > length,
            // which triggers the end-of-rail exit on the very first tick.
            Vector3 entrySnap = ctx._activeRail.GetNearestPoint( ctx.GameObject.WorldPosition );
            ctx.GameObject.WorldPosition = entrySnap + Vector3.Up * ctx.grindSnapHeight;
        }

        // ── PHASE 4: CONDITIONAL EXIT ─────────────────────────────────────────────
        public void OnExit( SkatingState ctx )
        {
            ctx.Audio?.StopGrinding();
            ctx._activeRail = null;
            ctx._cameFromGrind = true; // tells AirState to gate spin until stick is released
            ctx._grindSnapCooldown = 0.3f; // prevent immediate re-snap while Grind is still held

            // We left a rail while upright — tell AirState we launched from flat ground.
            // Without this, stale vert flags and groundNormal cause SimulateVertAir to
            // re-tilt realRotation back to the vert wall angle on the very next frame.
            ctx.groundNormal = Vector3.Up;
            ctx.Flags.Clear( SkaterFlag.TrackingVert );
            ctx.Flags.Clear( SkaterFlag.VertAir );

            if ( _exitedViaBail )
            {
                // Wipe balance history — next grind starts clean
                ctx._grindLean       = 0f;
                ctx._grindLeanDir    = 0f;
                ctx._grindTime       = 0f;
                ctx._grindCheese     = 0f;
                ctx._lastGrindRailId = Guid.Empty;
            }
            // Otherwise (jump out / end-of-rail): lean, velocity, time, and cheese
            // carry over and seed the next OnEnter() — intentional THUG behaviour.
        }

        public void OnFixedUpdate( SkatingState ctx )
        {
            // ── THUG COMPASS (Continuous Stance Correction) ──────────────────────────────
            // Grind velocity is locked to the rail, so the dot product perfectly detects
            // if the baked realRotation is pointing opposite to travel.
            if ( ctx.velocity.Length > 10f )
            {
                Vector3 boardForward = ctx.realRotation.Forward.Normal;
                Vector3 travelDir    = ctx.velocity.Normal;
                if ( Vector3.Dot( boardForward, travelDir ) < -0.5f )
                {
                    ctx.isSwitch     = !ctx.isSwitch;
                    ctx.realRotation *= Rotation.FromYaw( 180f );
                }
            }

            // Jump out — fires on button release (THUG tense/release model).
            if ( Input.Released( "Jump" ) )
            {
                ctx.velocity += Vector3.Up * ctx.JumpForce;

                // THUG: ollie_off_rail_rotate — lateral deflection based on held direction.
                // Left/Right steers the jump off the rail by rotating both velocity and facing.
                if ( MathF.Abs( ctx.steer ) > 0.01f )
                {
                    float yaw = ctx.GrindJumpAngle * MathF.Sign( ctx.steer );
                    var lateralRot = Rotation.FromYaw( yaw );
                    ctx.velocity     = lateralRot * ctx.velocity;
                    ctx.realRotation = lateralRot * ctx.realRotation;
                    ctx._grindJumpedWithSpin = true;
                }

                ctx.Audio?.PlayGrindOllie();
                ctx.SetState( SkaterState.Air );
                return;
            }

            if ( ctx._activeRail == null )
            {
                ctx.SetState( SkaterState.Air );
                return;
            }

            // ── 1. SLOPE GRAVITY ─────────────────────────────────────────────────
            float gravityAlongRail = Vector3.Dot( Vector3.Down * ctx.GrindRailGravity, ctx._grindRailDir );
            ctx.velocity += ctx._grindRailDir * gravityAlongRail * Time.Delta;

            // ── 2. VELOCITY LOCK ──────────────────────────────────────────────────
            float speed = ctx.velocity.Dot( ctx._grindRailDir );
            ctx.velocity = ctx._grindRailDir * speed;

            // ── 2.5 BALANCE PHYSICS (THUG inverted pendulum) ──────────────────────
            // Accumulate time and advance safe-period timer.
            ctx._grindTime        += Time.Delta;
            ctx._balanceSafeTimer += Time.Delta;

            // Elapsed time alone can release the button guard.
            if ( ctx._balanceSafeTimer >= ctx.BalanceSafePeriod )
                ctx._balanceReleased = true;

            // Instability grows linearly with grind history time.
            float instability = ctx.InstabilityBase + ctx._grindTime * ctx.InstabilityRate;
            float k           = Time.Delta * 60f; // normalise to 60 Hz (THUG's native tick rate)

            // Term 1 — self-reinforcing fall: the more you lean, the faster you fall further.
            // This is the defining mathematical property of an inverted pendulum.
            ctx._grindLean += ctx._grindLean * ctx.LeanGravity * instability * k;

            // Term 2 — velocity contribution: lean velocity pushes lean position each frame.
            ctx._grindLean += ctx._grindLeanDir * instability * k;

            // ── INPUT: player corrects lean VELOCITY, not position directly ────────
            // Left/Right steer is already resolved in ctx.steer by the main input loop.
            // While locked to a rail those axes are free for balance control.
            bool leftDown  = ctx.steer > 0f;
            bool rightDown = ctx.steer < 0f;

            // Releasing all buttons unlocks the entry guard (THUG: mManualReleased).
            if ( !leftDown && !rightDown )
                ctx._balanceReleased = true;

            bool inSafePeriod = ctx._balanceSafeTimer < ctx.BalanceSafePeriod;

            if ( leftDown && ctx._balanceReleased )
            {
                // Wrong direction: pressing Left while already leaning left worsens lean.
                bool  wrongDir = ctx._grindLean < 0f;
                float mult     = (wrongDir && inSafePeriod)
                    ? MathF.Max( 0f, MathF.Min( 1f, ctx._balanceSafeTimer / ctx.BalanceSafePeriod ) )
                    : 1f;
                ctx._grindLeanDir -= ctx.LeanAcceleration * mult * k;
            }
            else if ( rightDown && ctx._balanceReleased )
            {
                // Wrong direction: pressing Right while already leaning right worsens lean.
                bool  wrongDir = ctx._grindLean > 0f;
                float mult     = (wrongDir && inSafePeriod)
                    ? MathF.Max( 0f, MathF.Min( 1f, ctx._balanceSafeTimer / ctx.BalanceSafePeriod ) )
                    : 1f;
                ctx._grindLeanDir += ctx.LeanAcceleration * mult * k;
            }
            else
            {
                // No usable input — apply a subtle random drift so the pendulum never fully
                // settles. THUG used ~Rnd(50)/100 ≈ 0..0.5 per frame; match that scale here.
                float leanSign = ctx._grindLeanDir != 0f ? MathF.Sign( ctx._grindLeanDir ) : 1f;
                if ( MathF.Abs( ctx._grindLeanDir ) < ctx.LeanMinSpeed )
                {
                    // Velocity has decayed to almost nothing — replace with a small random.
                    ctx._grindLeanDir = Random.Shared.NextSingle() * ctx.LeanMinSpeed * leanSign;
                }
                else
                {
                    // Tiny nudge per frame in the current drift direction.
                    ctx._grindLeanDir += Random.Shared.NextSingle() * ctx.LeanRandomSpeed * 0.04f * leanSign;
                }
            }

            // ── CHEESE DECAY ──────────────────────────────────────────────────────
            // Whatever remains when this grind ends is the starting lean penalty next time.
            if ( ctx._grindCheese > 0f )
            {
                ctx._grindCheese -= ctx.CheeseInitial / ctx.CheeseDecayTime * Time.Delta;
                ctx._grindCheese  = MathF.Max( 0f, ctx._grindCheese );
            }

            // ── BALANCE BAIL CHECK ────────────────────────────────────────────────
            if ( MathF.Abs( ctx._grindLean ) > ctx.LeanBailAngle )
            {
                _exitedViaBail = true;
                ctx.SetState( SkaterState.Bail );
                return;
            }

            // ── 3. SIGN FLIP (THUG's mRail_Backwards) ────────────────────────────
            if ( speed < 0f )
            {
                ctx._grindRailDir = -ctx._grindRailDir;
                speed = -speed;
                ctx.velocity = ctx._grindRailDir * speed;
            }

            // ── 4. MOVE ───────────────────────────────────────────────────────────
            ctx.GameObject.WorldPosition += ctx.velocity * Time.Delta;

            // ── 5. END-OF-RAIL DETECTION ──────────────────────────────────────────
            Vector3 railVec    = ctx._activeRail.RailEnd - ctx._activeRail.RailStart;
            float   railLength = railVec.Length;
            float   t          = (ctx.GameObject.WorldPosition - ctx._activeRail.RailStart).Dot( railVec.Normal );

            if ( t < 0f || t > railLength )
            {
                ctx.SetState( SkaterState.Air );
                return;
            }

            // ── 6. RE-SNAP ────────────────────────────────────────────────────────
            Vector3 nearestPoint = ctx._activeRail.GetNearestPoint( ctx.GameObject.WorldPosition );
            ctx.GameObject.WorldPosition = nearestPoint + Vector3.Up * ctx.grindSnapHeight;

            // ── GRIND LOOP AUDIO ──────────────────────────────────────────────────
            ctx.Audio?.UpdateGrinding( speed );

            // ── 7. SPEED BAIL ─────────────────────────────────────────────────────
            if ( speed < ctx.GrindMinSpeed )
            {
                ctx.SetState( SkaterState.Air );
            }
        }
    }
}