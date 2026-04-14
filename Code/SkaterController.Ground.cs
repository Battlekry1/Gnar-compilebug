using System;
using Sandbox;

namespace Gnar;

public partial class SkaterController
{
	private class GroundState : ISkaterState
	{
		public bool CanEnter( SkaterController ctx ) => true;

		public void OnEnter( SkaterController ctx )
		{
			// Touching the ground ends the combo context — fully reset both balance pools.
			// The anti-cheese system only penalises tricks within a single air combo.
			// Grind → ground → grind and manual → ground → manual both start fresh.
			ctx._lastGrindRailId = Guid.Empty;

			ctx._grindTime    = 0f;
			ctx._grindLean    = 0f;
			ctx._grindLeanDir = 0f;
			ctx._grindCheese  = 0f;

			ctx._manualTime    = 0f;
			ctx._manualLean    = 0f;
			ctx._manualLeanDir = 0f;
			ctx._manualCheese  = 0f;
		}

		// Seed coyote time so Air state has the forgiveness window immediately after leaving ground.
		public void OnExit( SkaterController ctx )
		{
			ctx.currentCoyoteTime = ctx.CoyoteTime;
			ctx.Flags.Clear( SkaterFlag.TrackingVert );
		}

		public void OnFixedUpdate( SkaterController ctx )
		{
			// ── PENDING MANUAL — combo was completed while airborne, fire immediately ──
			if ( ctx._pendingManual )
			{
				ctx._pendingManual = false;
				ctx.SetState( SkaterState.Manual );
				return;
			}

			// ── THUG COMPASS (Continuous Stance Correction) ──────────────────────────────
			// Mirrors flip_if_skating_backwards() from SkaterCorePhysicsComponent.cpp.
			// Runs every ground frame — stance is never computed at landing, only here.
			// Uses full 3D vectors so it works on steep transitions (not just flat ground).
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

			// ── 0. MANUAL SEQUENCE DETECTION (Down→Up = Manual, Up→Down = Nose Manual) ──
			ctx._directionInputTimer += Time.Delta;

			// Second-tap check runs FIRST — if a sequence completes, we transition
			// immediately and skip the first-tap overwrite below.
			if ( ctx._directionInputTimer < ctx.ComboWindow )
			{
				if ( ctx._lastDirectionPressed == "Down" && Input.Pressed( "Forward" ) )
				{
					ctx._isNoseManual = false;
					ctx._lastDirectionPressed = "";
					ctx.SetState( SkaterState.Manual );
					return;
				}
				else if ( ctx._lastDirectionPressed == "Up" && Input.Pressed( "Backward" ) )
				{
					ctx._isNoseManual = true;
					ctx._lastDirectionPressed = "";
					ctx.SetState( SkaterState.Manual );
					return;
				}
			}

			// First-tap detection — resets the combo window timer
			if ( Input.Pressed( "Backward" ) ) { ctx._lastDirectionPressed = "Down"; ctx._directionInputTimer = 0f; }
			if ( Input.Pressed( "Forward" ) )  { ctx._lastDirectionPressed = "Up";   ctx._directionInputTimer = 0f; }

			// ── 1. ROLLING STATE ────────────────────────────────────────────────
			if ( ctx.pushForward && !ctx.isRolling ) ctx.isRolling = true;

			// ── 2. BRAKE ────────────────────────────────────────────────────────
			// THUG: is_trying_to_brake() — braking is suppressed at speed when a side direction is
			// also held. Pressing left/right + down at high speed redirects into a sharp turn instead.
			bool isSteering    = Math.Abs( ctx.steer ) > 0.01f;
			bool goingBackward = Vector3.Dot( ctx.velocity.Normal, ctx.realRotation.Forward ) < 0f;
			bool tryingToBrake = ctx.brake
				&& ( ctx.velocity.Length < ctx.SharpTurnBrakeBypassSpeed || !isSteering || goingBackward );
			if ( tryingToBrake && ctx.velocity.Length > 0 )
			{
				float currentSpeed = ctx.velocity.Length;
				currentSpeed -= ctx.BrakeForce * Time.Delta;
				currentSpeed = Math.Max( currentSpeed, 0f );

				if ( currentSpeed <= 0.1f )
				{
					ctx.isRolling = false;
					ctx.velocity = Vector3.Zero;
				}
				else
				{
					ctx.velocity = ctx.velocity.Normal * currentSpeed;
				}
			}

			// ── 3. CROUCH-PUSH ──────────────────────────────────────────────────
			if ( ctx.jumpReady && !ctx.brake )
			{
				ctx.isRolling = true;
			}

			// ── 4. ACCELERATION + MAX SPEED ─────────────────────────────────────
			// On the jump frame, jumpReady has already flipped false but shouldJump is true.
			// Use CrouchMaxSpeed so the crouch-built speed carries into the air (THUG: do_jump
			// only adds vertical — horizontal is never touched or reduced on the jump frame).
			float accel  = ctx.jumpReady ? ctx.CrouchAcceleration : ctx.Acceleration;
			float maxSpd = (ctx.jumpReady || ctx.shouldJump) ? ctx.CrouchMaxSpeed : ctx.MaxSpeed;

			// True forward direction along the current slope
			Vector3 slopeForward = Vector3.Cross( ctx.groundNormal, ctx.realRotation.Right ).Normal;

			if ( ctx.isRolling )
			{
				// Only push forward when under target max — landing speed above maxSpd carries
				// naturally and is bled off by the drag below (THUG: do_kick has a speed gate too).
				if ( ctx.velocity.Length < maxSpd )
					ctx.velocity += slopeForward * accel * Time.Delta;
			}
			else if ( ctx.velocity.Length > 0 )
			{
				// Coasting friction — framerate-independent (equivalent to *= 0.95f at 60fps)
				ctx.velocity *= MathF.Max( 0f, 1f - 3f * Time.Delta );
				if ( ctx.velocity.Length < 1f ) ctx.velocity = Vector3.Zero;
			}

			// THUG limit_speed: when over target max, bleed excess speed via exponential drag
			// rather than hard-clamping. Mirrors Physics_Heavy_Air_Friction applied when
			// speed > max_speed. Landing momentum carries through and decays in ~0.5s.
			float excessSpeed = ctx.velocity.Length;
			if ( excessSpeed > maxSpd )
			{
				float t = MathF.Min( ctx.LandingDragRate * Time.Delta, 1f );
				ctx.velocity = ctx.velocity.Normal * (excessSpeed + (maxSpd - excessSpeed) * t);
			}

			// ── 5. STEERING ─────────────────────────────────────────────────────
			// THUG: handle_ground_rotation() — two-speed system.
			// Left/Right alone       = SteerSpeed       (Physics_Ground_Rotation)
			// Left/Right + Down      = SharpSteerSpeed   (Physics_Ground_Sharp_Rotation)
			// At speed < 10 in sharp mode, ramp in over 600ms (THUG: STOPPED_TURN_RAMP_TIME).
			if ( Math.Abs( ctx.steer ) > 0.01f )
			{
				bool sharpTurn = ctx.brake;
				float baseRate = sharpTurn ? ctx.SharpSteerSpeed : ctx.SteerSpeed;

				if ( sharpTurn && ctx.velocity.Length < 10f )
				{
					// Ease from 0 to full sharp-turn speed over 0.6s when nearly stopped
					float ramp = Math.Min( ctx._steerHeldTime / 0.6f, 1f );
					baseRate *= ramp;
				}

				// Normal turns skip when nearly stopped (no spinning in place); sharp turns always apply
				bool canTurn = sharpTurn || ctx.velocity.Length > 10f;
				if ( canTurn && baseRate > 0f )
				{
					float turnAmount = ctx.steer * baseRate * Time.Delta;
					ctx.realRotation *= Rotation.FromYaw( turnAmount );
					ctx.velocity = Rotation.FromYaw( turnAmount ) * ctx.velocity;
				}
			}

			// ── 6. COYOTE + JUMP STATE RESET ────────────────────────────────────
			ctx.currentCoyoteTime = 0f;
			ctx.hasJumped = false;

			// ── 7. PRE-MOVE SCRUB ────────────────────────────────────────────────
			// Remove any velocity component pushing INTO the ground before sliding
			var pushVelocity = ctx.velocity.Dot( ctx.groundNormal );
			if ( pushVelocity < 0 )
				ctx.velocity -= ctx.groundNormal * pushVelocity;

			// ── 8. SKATHELPER MOVEMENT (grounded) ───────────────────────────────
			// Capture pre-movement context BEFORE TryMove can destroy it.
			// TryMove sees the flat deck and clips velocity.z to zero, so by the
			// time any post-move guard runs, the evidence of the upward blast is gone.
			bool wasOnVert = ctx.lastSurfaceAngle > 70f;
			float preMoveVelocityZ = ctx.velocity.z;
			float preMoveSpeed = ctx.velocity.Length;

			var helper = new SkateHelper( ctx.Scene, ctx.GameObject, ctx.GameObject.WorldPosition, ctx.velocity );
			helper.MaxStandableAngle = 75f;

			// Dynamically shrink the hull on steep curves to prevent AABB corners
			// from snagging the vert/deck seam. On angles > 45° the rectangular
			// extents dig back through the curved mesh despite surface-normal offset;
			// a thin sliver (2u) keeps the sweep on the surface face itself.
			float girth = ctx.lastSurfaceAngle > 45f ? 2f : ctx.bodyGirth;
			Vector3 mins = new Vector3( -girth, -girth, 0 ) + ctx.realRotation.Up * 15f;
			Vector3 maxs = new Vector3( +girth, +girth, 10f ) + ctx.realRotation.Up * 15f;
			helper.Trace = helper.Trace.Size( mins, maxs );

			if ( helper.TryMove( Time.Delta, false ) > 0 )
			{
				ctx.GameObject.WorldPosition = helper.Position;
				ctx.velocity = helper.Velocity;
			}

			// ── WALL BONK ─────────────────────────────────────────────────────────────
			// THUG-style: reflect velocity off the wall and scrub some speed.
			// No bail — you just bonk and slide off.
			if ( helper.HitWall && preMoveSpeed > 10f )
			{
				Vector3 wallNormal = helper.HitNormal;
				Vector3 reflected = Vector3.Reflect( ctx.velocity.Normal, wallNormal ).WithZ( 0 ).Normal;
				ctx.velocity = reflected * preMoveSpeed * 0.5f;
			}

			// ── 8b. SLERP-SAFE SIDEWAYS SCRUB ──────────────────────────────────────
			// Only scrub on moderate slopes. On steep/vert ramps, the ghost system
			// handles alignment, and PerformSurfaceAlignment's slerp lag causes
			// realRotation.Right to have a non-zero Z component that bleeds off
			// vertical momentum every frame.
			if ( ctx.lastSurfaceAngle < 70f )
			{
				Vector3 rightDir = ctx.realRotation.Right;
				float sidewaysSpeed = Vector3.Dot( ctx.velocity, rightDir );
				ctx.velocity -= rightDir * sidewaysSpeed;
			}

			// ── 8c. SYMPTOMATIC LIP ESCAPE ──────────────────────────────────────
			// If we were blasting up vert and TryMove suddenly killed our vertical
			// momentum, a later bump-iteration clipped the flat deck geometry.
			// SkateHelper only caches HitNormal from bump 0 (the ramp face), so
			// the deck collision is invisible — detect it symptomatically instead.
			if ( wasOnVert && preMoveVelocityZ > 100f && ctx.velocity.z < preMoveVelocityZ * 0.5f )
			{
				ctx.velocity.z = preMoveVelocityZ;
				ctx.SetState( SkaterState.Air );
				ctx.Flags.Set( SkaterFlag.VertAir );
				return;
			}

			// ── 9. LEAVE-DETECTION ───────────────────────────────────────────────
			// Trace along groundNormal — on flat ground this is vertical; on vert
			// walls this is horizontal (looking INTO the wall), which is the only
			// way the feeler can hit curved ramp geometry at all.
			var leaveStart = ctx.GameObject.WorldPosition + ctx.groundNormal * 15f;
			var leaveEnd   = ctx.GameObject.WorldPosition - ctx.groundNormal * 20f;
			var leaveTrace = ctx.Scene.Trace.Sphere( 4f, leaveStart, leaveEnd )
				.IgnoreGameObjectHierarchy( ctx.GameObject )
				.Run();

			// DECK-SNAP GUARD — uses wasOnVert (captured BEFORE TryMove) so the
			// check survives even if TryMove clipped velocity.z on the way through.
			bool deckSnapGuard = leaveTrace.Hit
				&& wasOnVert
				&& leaveTrace.Normal.z > 0.9f;

			if ( !leaveTrace.Hit || leaveTrace.StartedSolid || deckSnapGuard )
			{
				ctx.SetState( SkaterState.Air );
				if ( wasOnVert || deckSnapGuard )
					ctx.Flags.Set( SkaterFlag.VertAir );
				return;
			}

			// ── 9b. SURFACE GUARDS (shared computed values) ──────────────────────
			float newSurfaceAngle = Vector3.GetAngle( leaveTrace.Normal, Vector3.Up );
			float angleDelta      = newSurfaceAngle - ctx.lastSurfaceAngle;
			float approachDot     = Vector3.Dot( ctx.velocity.Normal, -leaveTrace.Normal );

			// SPIDER-MAN GUARD: surface suddenly much steeper, not moving into it
			// (rolling off a deck edge onto a vertical wall from above).
			if ( angleDelta > 30f && approachDot < 0.3f )
			{
				Log.Warning( $"🕷️ SPIDER-MAN PREVENTED | AngleDelta: {angleDelta:F1}° | Approach: {approachDot:F2}" );
				ctx.SetState( SkaterState.Air );
				return;
			}

			// VERT ESCAPE GUARD: was on vert, now moving AWAY from the new surface
			// with strong upward velocity — we just crossed the quarter pipe lip.
			// Approach flips negative at the exact frame the skater goes over the crest.
			if ( wasOnVert && approachDot < -0.1f && ctx.velocity.z > 100f )
			{
				Log.Warning( $"🚀 VERT LIP ESCAPE | Angle: {newSurfaceAngle:F1}° | Approach: {approachDot:F2} | VelZ: {ctx.velocity.z:F1}" );
				ctx.SetState( SkaterState.Air );
				ctx.Flags.Set( SkaterFlag.VertAir );
				return;
			}

			// ── 9c. STICK-BUG SNITCH ─────────────────────────────────────────────
			// If we survived ALL guards and are about to accept a steep surface as
			// ground, something slipped through. Log it so we can see exactly what.
			if ( newSurfaceAngle > 50f )
			{
				//Log.Warning( $"🚨 STICK BUG | Angle: {newSurfaceAngle:F1}° | Δ: {angleDelta:F1}° | Approach: {approachDot:F2} | VelZ: {ctx.velocity.z:F1} | wasOnVert: {wasOnVert} | Speed: {ctx.velocity.Length:F1}" );
			}

			// Still grounded — update stored normal
			ctx.groundNormal = leaveTrace.Normal;
			ctx.lastSurfaceAngle = Vector3.GetAngle( leaveTrace.Normal, Vector3.Up );

			// ── ROLLING AUDIO ────────────────────────────────────────────────────
			ctx.Audio?.UpdateRolling( ctx.velocity.Length, true );

			// Anti-sink snap
			ctx.GameObject.WorldPosition = leaveTrace.HitPosition + leaveTrace.Normal * 1f;

			// ── 10. OLLIE ────────────────────────────────────────────────────────
			if ( ctx.shouldJump )
			{
				float usedStrength = ctx.currentJumpStrength;
				ctx.velocity += Vector3.Up * ctx.JumpForce * usedStrength;
				ctx.hasJumped = true;
				ctx.currentJumpStrength = ctx.JumpStrengthMinimum;

				// THUG-style offset: push away from ground so SkateHelper doesn't
				// immediately re-collide this frame.
				ctx.GameObject.WorldPosition += ctx.groundNormal * 2f;

				Log.Info( $"[OLLIE] strength={usedStrength:F2} | force={ctx.JumpForce * usedStrength:F0} | velZ now={ctx.velocity.z:F1} | horiz={ctx.velocity.WithZ(0).Length:F1} | speed={ctx.velocity.Length:F1}" );
				ctx.Audio?.PlayOllie();
				ctx.Audio?.StopRolling();
				ctx.SetState( SkaterState.Air );
			}
		}
	}
}
