using System;
using Sandbox;

namespace Gnar;

public partial class SkaterController
{
	private class AirState : ISkaterState
	{
		// True once the player has returned to a neutral stick after entering air.
		// Prevents held balance/steer inputs from immediately spinning the board.
		private bool _spinInputReleased = false;

		public bool CanEnter( SkaterController ctx ) => true;

		// Called the exact frame we transition from Ground → Air.
		// Replaces the old (wasOnGround && !currentlyGrounded) block — Ghost spawn lives here.
		public void OnEnter( SkaterController ctx )
		{
			ctx.accumulatedAirSpin = 0f;
			ctx.Audio?.StopRolling();
			ctx.Audio?.StopGrinding();

			// Only gate spin if we came from Grind (balance input may be held)
			// AND the player didn't jump while already holding a steer direction.
			// A held steer + Jump press is unambiguously intentional → allow spin immediately.
			_spinInputReleased = !ctx._cameFromGrind || ctx._grindJumpedWithSpin;

			// If the player jumped out of grind while already holding steer,
			// pre-fill the spin delay timer so spin fires on the very first frame.
			if ( ctx._grindJumpedWithSpin )
				ctx._airSteerTimer = ctx.AirSpinDelay + 0.01f;

			ctx._cameFromGrind      = false; // consume the flag
			ctx._grindJumpedWithSpin = false; // consume the flag

			// THE GNAR LAUNCH GUARD (mirrors THUG's VERT_AIR flag decision):
			// Steep surface going UP  → Ghost (VertAir flag).
			// Steep surface going DOWN → genuine fly-out, clear any ghost.
			// Shallow surface          → plain ollie, no ghost.
			float angle = Vector3.GetAngle( ctx.groundNormal, Vector3.Up );

			// Mode B fix: if GroundState already set VertAir (Lip Escape / deck-snap guard),
			// honour it even if velocity.z was clipped to zero by TryMove before the handoff.
			bool alreadyVertAir = ctx.Flags.Has( SkaterFlag.VertAir );

			if ( alreadyVertAir || (angle >= ctx.VertMinAngle && ctx.velocity.z > 0) )
			{
				ctx.Flags.Set( SkaterFlag.VertAir );
				ctx.vertGhostNormal = ctx.groundNormal;
				ctx.vertGhostPos    = ctx.GameObject.WorldPosition;

				// FIND THE ACTUAL LIP HEIGHT — trace down to lock Ghost to the true crest.
				Vector3 searchStart = ctx.GameObject.WorldPosition + Vector3.Up * 5f;
				Vector3 searchEnd   = ctx.GameObject.WorldPosition - Vector3.Up * 20f;

				var lipSearch = ctx.Scene.Trace.Sphere( 5f, searchStart, searchEnd )
					.IgnoreGameObjectHierarchy( ctx.GameObject )
					.Run();

				if ( lipSearch.Hit )
				{
					bool isQpRamp = lipSearch.GameObject != null &&
					                lipSearch.GameObject.Components.TryGet<QpBuilder>( out _ );
					ctx.vertGhostPos.z = isQpRamp
						? lipSearch.HitPosition.z - 1.0f
						: ctx.vertGhostPos.z - 1.0f;
					// Log.Info( $"[GHOST] SPAWNED | GhostZ: {ctx.vertGhostPos.z:F1} | QpRamp: {isQpRamp}" );
				}
				else
				{
					ctx.vertGhostPos.z -= 1.0f;
					// Log.Info( $"[GHOST] SPAWNED | No hit below, GhostZ: {ctx.vertGhostPos.z:F1}" );
				}

					// Log.Warning( $"🔴 LEFT GROUND (VERT) | Angle: {angle:F1}° | Speed: {ctx.velocity.Length:F1}" );
			}
			else if ( angle >= ctx.VertMinAngle )
			{
				ctx.Flags.Clear( SkaterFlag.VertAir );
				// Log.Info( $"[AIR] Downward Fly-Out | Angle: {angle:F1}° | vel.z: {ctx.velocity.z:F1}" );
				// Log.Warning( $"🔴 LEFT GROUND | Angle: {angle:F1}° | Speed: {ctx.velocity.Length:F1}" );
			}
			else
			{
				// Log.Warning( $"🔴 LEFT GROUND | Angle: {angle:F1}° | Speed: {ctx.velocity.Length:F1}" );
			}
		}

		public void OnExit( SkaterController ctx ) { }

		public void OnFixedUpdate( SkaterController ctx )
		{
			// ── 0. MANUAL COMBO BUFFER (detected in air, fires on landing) ───────────
			ctx._directionInputTimer += Time.Delta;
			if ( ctx._directionInputTimer < ctx.ComboWindow )
			{
				if ( ctx._lastDirectionPressed == "Down" && Input.Pressed( "Forward" ) )
				{
					ctx._isNoseManual = false;
					ctx._pendingManual = true;
					ctx._lastDirectionPressed = "";
				}
				else if ( ctx._lastDirectionPressed == "Up" && Input.Pressed( "Backward" ) )
				{
					ctx._isNoseManual = true;
					ctx._pendingManual = true;
					ctx._lastDirectionPressed = "";
				}
			}
			if ( Input.Pressed( "Backward" ) ) { ctx._lastDirectionPressed = "Down"; ctx._directionInputTimer = 0f; }
			if ( Input.Pressed( "Forward" ) )  { ctx._lastDirectionPressed = "Up";   ctx._directionInputTimer = 0f; }

			// ── 1. COYOTE TIME DECAY ─────────────────────────────────────────────
			if ( ctx.currentCoyoteTime > 0f ) ctx.currentCoyoteTime -= Time.Delta;
			else ctx.hasJumped = false;

			// ── 2. COYOTE JUMP ───────────────────────────────────────────────────
			// shouldJump is already filtered through CanJump() in the global setup.
			// If it's true here, coyote time was still active when the button was released.
			if ( ctx.shouldJump )
			{
				ctx.velocity += Vector3.Up * ctx.JumpForce * ctx.currentJumpStrength;
				ctx.hasJumped = true;
				ctx.currentJumpStrength = ctx.JumpStrengthMinimum;
				Log.Info( "[JUMP] Coyote jump!" );
				// Already in Air — no state change needed.
			}

			// ── 3. GRAVITY ──────────────────────────────────────────────────────
			ctx.velocity.z -= ctx.AirborneGravity * Time.Delta;

			// ── 4. AIR SPIN ──────────────────────────────────────────────────────
			// Timer counts while ANY directional input is held — so S→A/D combos don't incur extra delay.
			bool anyDirHeld = MathF.Abs( ctx.steer ) > 0.1f || ctx.pushForward || ctx.brake;
			if ( anyDirHeld )
			{
				ctx._airSteerTimer += Time.Delta;
			}

			if ( MathF.Abs( ctx.steer ) > 0.1f )
			{
				if ( _spinInputReleased && ctx._airSteerTimer > ctx.AirSpinDelay )
					ctx.accumulatedAirSpin += ctx.steer * 400f * Time.Delta;
			}
			else
			{
				_spinInputReleased = true; // release gate when stick neutral
				if ( !anyDirHeld )
					ctx._airSteerTimer = 0f;
			}

			// ── 4b. TRICK INPUT ─────────────────────────────────────────────────
			// WantsToTrick is buffered in OnUpdate to survive the fixed-tick boundary.
			if ( ctx.WantsToTrick )
			{
				ctx.WantsToTrick = false;
				if ( Input.Down( "Backward" ) )       // Pop Shuv-it
					ctx._targetBoardYaw += 180f;
				else if ( Input.Down( "Forward" ) )   // FS Pop Shuv-it
					ctx._targetBoardYaw -= 180f;
				else if ( Input.Down( "Right" ) )     // Heelflip
					ctx._targetBoardRoll -= 360f;
				else                                   // Kickflip (Left or no direction)
					ctx._targetBoardRoll += 360f;
			}

			// ── 5. SKATHELPER MOVEMENT (airborne) ────────────────────────────────
			var helper = new SkateHelper( ctx.Scene, ctx.GameObject, ctx.GameObject.WorldPosition, ctx.velocity );
			helper.MaxStandableAngle = 75f;

			float girth    = ctx.bodyGirth;
			Vector3 mins   = new Vector3( -girth, -girth, 0 )   + Vector3.Up * 15f;
			Vector3 maxs   = new Vector3( +girth, +girth, 10f ) + Vector3.Up * 15f;
			helper.Trace   = helper.Trace.Size( mins, maxs );

			if ( helper.TryMove( Time.Delta, true ) > 0 )
			{
				ctx.GameObject.WorldPosition = helper.Position;
				ctx.velocity = helper.Velocity;
			}
			else
			{
				// ── 6. WALL BOUNCE / VERT REDIRECT ──────────────────────────────
				// GHOST SHIELD: if Ghost is puppeteering, ignore all wall collisions.
				if ( !ctx.Flags.Has( SkaterFlag.VertAir ) )
				{
					var wallTrace = ctx.Scene.Trace
						.Ray( ctx.GameObject.WorldPosition, ctx.GameObject.WorldPosition + ctx.velocity.Normal * 20f )
						.IgnoreGameObjectHierarchy( ctx.GameObject )
						.Run();

					if ( wallTrace.Hit )
					{
						Vector3 wallNormal = wallTrace.Normal;
						float   wallAngle  = Vector3.GetAngle( wallNormal, Vector3.Up );

						bool hasVertTag        = wallTrace.Tags.Contains( "vert" );
						bool hasSkateableTag   = wallTrace.Tags.Contains( "skateable" );
						bool hasSurface        = wallTrace.Surface != null;
						bool surfaceHasVertTag = hasSurface && wallTrace.Surface.Tags != null &&
						                        wallTrace.Surface.Tags.Contains( "vert" );
						bool isQpBuilder       = wallTrace.GameObject != null &&
						                        wallTrace.GameObject.Components.TryGet<QpBuilder>( out _ );
						bool isRideableSurface = hasVertTag || hasSkateableTag || surfaceHasVertTag || isQpBuilder;

						// Log.Info( $"[WALL HIT DEBUG] Angle: {wallAngle:F1}° | Rideable: {isRideableSurface}" );

						if ( wallAngle >= ctx.MinWallAngle && !isRideableSurface )
						{
							Log.Info( "[WALL BOUNCE] Real wall hit." );
							ctx.HandleWallBounce( wallNormal );
						}
						else if ( !isRideableSurface )
						{
							Log.Info( "[OBSTACLE HIT] Killing horizontal velocity." );
							ctx.GameObject.WorldPosition -= ctx.velocity.Normal * 2f;
							ctx.velocity = new Vector3( 0, 0, ctx.velocity.z );
						}
						else
						{
							Log.Info( $"[VERT REDIRECT] Speed before: {ctx.velocity.Length:F1}" );
							ctx.velocity = Vector3.VectorPlaneProject( ctx.velocity, wallNormal );
							Log.Info( $"[VERT REDIRECT] Speed after:  {ctx.velocity.Length:F1}" );
						}
					}
				}
			}

			// ── 7. GHOST TRACKING ────────────────────────────────────────────────
			ctx.SimulateVertAir();

			// ── 8. NEVERSOFT HYBRID FEELER ───────────────────────────────────────
			// Ghost and Grind suppress ground detection entirely.
			if ( ctx.Flags.Has( SkaterFlag.VertAir ) || ctx.isGrinding )
				return;

			// Airborne: always use board-up as trace axis (prevents blind spot on steep ramps).
			// reachDistance is fixed at 60f — no shape-shifting reach needed in air.
			Vector3 localUp    = ctx.realRotation.Up;
			float reachDist    = 60f;
			float startHeight  = 15f;

			var traceStart = ctx.GameObject.WorldPosition + localUp * startHeight;
			var traceEnd   = ctx.GameObject.WorldPosition - localUp * reachDist;

			var groundTrace = ctx.Scene.Trace.Sphere( 4f, traceStart, traceEnd )
				.IgnoreGameObjectHierarchy( ctx.GameObject )
				.Run();

			if ( !groundTrace.Hit || groundTrace.StartedSolid )
				return;

			float surfaceAngle     = Vector3.GetAngle( groundTrace.Normal, Vector3.Up );
			bool skHasTag          = groundTrace.Tags.Contains( "skateable" ) || groundTrace.Tags.Contains( "vert" );
			bool skSurfaceTag      = groundTrace.Surface != null && groundTrace.Surface.Tags != null &&
			                         groundTrace.Surface.Tags.Contains( "vert" );
			bool skQpBuilder       = groundTrace.GameObject != null &&
			                         groundTrace.GameObject.Components.TryGet<QpBuilder>( out _ );
			bool isSkateable       = skHasTag || skSurfaceTag || skQpBuilder;

			// SNAP PREVENTION: traveling away from the surface means we just ollied — don't land.
			float velocityDot = ctx.velocity.Dot( groundTrace.Normal );
			if ( velocityDot > 10f )
				return;

			// THE GATEKEEPER
			if ( surfaceAngle >= 75f && !isSkateable )
				return;

			// TWO-TIERED LANDING GATE (the THUG split):
			// Vert/skateable surfaces use the full 60-unit reach — needed to snap onto ramp curves.
			// Flat street ground uses a short touch distance — let gravity carry you down naturally.
			float distToGround = Vector3.DistanceBetween( ctx.GameObject.WorldPosition, groundTrace.HitPosition );
			const float FlatGroundTouchDist = 12f;
			if ( !isSkateable && distToGround > FlatGroundTouchDist )
			{
				Log.Info( $"[FEELER] Flat ground at dist={distToGround:F1} — letting gravity work" );
				return;
			}

			// ── LANDING SEQUENCE ──────────────────────────────────────────────────────
			// Order: math → SetState → JustLanded flag → return.
			ctx.Flags.Clear( SkaterFlag.VertAir );

			Vector3  preImpactVelocity = ctx.velocity;
			Rotation rotBefore         = ctx.realRotation;
			// Log.Info( $"🟢 LANDED | SurfaceAngle: {surfaceAngle:F1}° | PreImpactVel: {preImpactVelocity.Length:F2}" );

			// ── BAIL CHECK ──────────────────────────────────────────────────────────
			// Test if the board nose/tail was aligned with the landing direction.
			// accumulatedAirSpin rotates the visual model relative to realRotation,
			// so (realRotation * FromYaw(spin)).Forward is the board's nose direction.
			// abs(dot) handles fakie (dot = -1) as a valid straight landing.
			// cos(45°) ≈ 0.7 → anything more than 45° sideways is a bail.
			Vector3 moveDirHoriz = preImpactVelocity.WithZ( 0 );
			if ( moveDirHoriz.Length > 10f )
			{
				Rotation spinRot  = ctx.realRotation * Rotation.FromYaw( ctx.accumulatedAirSpin );
				Vector3  boardFwd = spinRot.Forward.WithZ( 0 );
				if ( boardFwd.Length > 0.01f )
				{
					float alignDot = MathF.Abs( Vector3.Dot( boardFwd.Normal, moveDirHoriz.Normal ) );
					if ( alignDot < ctx.BailAlignmentThreshold )
					{
						// Scrub into-surface component so skater doesn't clip into the ground
						ctx.velocity -= groundTrace.Normal * ctx.velocity.Dot( groundTrace.Normal );
						ctx.GameObject.WorldPosition = groundTrace.HitPosition + groundTrace.Normal * 1f;
						ctx.groundNormal     = groundTrace.Normal;
						ctx.lastSurfaceAngle = surfaceAngle;
						ctx.accumulatedAirSpin = 0f;
						Log.Warning( $"[BAIL] Sideways landing! alignDot={alignDot:F2} (threshold={ctx.BailAlignmentThreshold:F2})" );
						ctx._pendingManual = false;
						ctx.SetState( SkaterState.Bail );
						return;
					}
				}
			}

			// ── SWITCH / FAKIE STANCE DETECTION ──────────────────────────────────────
			// Total effective spin = accumulated air spin + the 180° offset from starting
			// in switch stance. The SIGNED dot of total-board-forward vs velocity tells
			// us whether we're nose-forward (regular) or tail-forward (switch/fakie).
			// abs(dot) was already >= BailAlignmentThreshold by this point, so we know
			// the board is aligned — now we just determine which end is pointing where.
			if ( moveDirHoriz.Length > 10f )
			{
				float    switchOffsetDeg = ctx.isSwitch ? 180f : 0f;
				Rotation totalSpinRot    = ctx.realRotation * Rotation.FromYaw( ctx.accumulatedAirSpin + switchOffsetDeg );
				Vector3  boardNose       = totalSpinRot.Forward.WithZ( 0 );
				if ( boardNose.Length > 0.01f )
				{
					ctx.isSwitch = Vector3.Dot( boardNose.Normal, moveDirHoriz.Normal ) < 0;
					Log.Info( $"[STANCE] {( ctx.isSwitch ? "SWITCH" : "REGULAR" )} | spin={ctx.accumulatedAirSpin:F0}° + offset={switchOffsetDeg:F0}°" );
				}
			}

			// 1. Scrub into-surface velocity component.
			ctx.velocity -= groundTrace.Normal * ctx.velocity.Dot( groundTrace.Normal );

			// 2. Align board to landing momentum direction.
			if ( surfaceAngle > 10f )
			{
				Vector3 surfaceVelocity = preImpactVelocity - groundTrace.Normal * preImpactVelocity.Dot( groundTrace.Normal );
				if ( surfaceVelocity.Length > 0.5f )
				{
					ctx.realRotation = Rotation.LookAt( surfaceVelocity.Normal, groundTrace.Normal );
					// Log.Info( $"[LANDING] Velocity direction. SurfaceVel: {surfaceVelocity.Length:F2}" );
				}
				else
				{
					ctx.realRotation = Rotation.LookAt( ctx.realRotation.Forward.WithZ(0).Normal, groundTrace.Normal );
					// Log.Info( "[LANDING] Low velocity — using current yaw." );
				}
			}

			// 3. Anti-sink snap.
			ctx.GameObject.WorldPosition = groundTrace.HitPosition + groundTrace.Normal * 1f;

			// 4. Clear air spin.
			ctx.accumulatedAirSpin = 0f;

			// 5. Snap visual model to new orientation.
			ctx.snapRotation = true;
			// Log.Info( $"[LANDING] snapRotation=true. Δrot: {Rotation.Difference( rotBefore, ctx.realRotation ).Angle():F1}°" );

			// 6. Store updated surface data, transition state.
			ctx.groundNormal     = groundTrace.Normal;
			ctx.lastSurfaceAngle = surfaceAngle;

			// If a manual combo was buffered in the air, go straight to Manual on landing.
			ctx.Audio?.PlayLand( preImpactVelocity.z );

			// ── TRICK CATCH CHECK ────────────────────────────────────────────────
			// If either the flip or the shuv-it hasn't finished, you bail.
			bool rollFailed = MathF.Abs( ctx._targetBoardRoll - ctx._currentBoardRoll ) > 45f;
			bool yawFailed  = MathF.Abs( ctx._targetBoardYaw  - ctx._currentBoardYaw  ) > 45f;
			if ( rollFailed || yawFailed )
			{
				ctx.Audio?.PlayBail();
				ctx.SetState( SkaterState.Bail );
				return;
			}

			if ( ctx._pendingManual )
			{
				ctx._pendingManual = false;
				ctx.SetState( SkaterState.Manual );
			}
			else
			{
				ctx.SetState( SkaterState.Ground );
			}
			ctx.Flags.Set( SkaterFlag.JustLanded );

			return; // Do NOT run more air logic this frame.
		}
	}
}
