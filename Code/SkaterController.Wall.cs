using System;
using Sandbox;

namespace Gnar;

public partial class SkaterController
{
	/// <summary>
	/// Attempts to fire a wall plant. All guards must pass in order.
	/// Guard 0 (tag firewall) rejects any surface that doesn't carry the "wall" tag,
	/// making it physically impossible to plant off a Quarter Pipe transition.
	/// Returns true if the plant fired (caller should return immediately).
	/// </summary>
	private static bool TryEnterWallPlant( SkaterController ctx, SceneTraceResult wallTrace )
	{
		// Guard 0: TAG FIREWALL — surface must be explicitly tagged "wall".
		// Quarter Pipe transitions have "vert"/"skateable" tags, never "wall".
		// A Jump press at the QP lip will never reach this code path.
		if ( !wallTrace.Tags.Contains( "wall" ) )
		{
			Log.Info( $"[WALL DEBUG] TryEnterWallPlant Guard 0 BLOCKED: no 'wall' tag. Tags present: '{string.Join( ",", wallTrace.Tags )}'" );
			return false;
		}

		Vector3 wallNormal = wallTrace.Normal;

		// Guard 1: Input buffer (Jump pressed within WallPlantInputWindow seconds of this frame)
		if ( ctx._wallPlantInputBuffer <= 0f )
		{
			Log.Info( $"[WALL DEBUG] TryEnterWallPlant Guard 1 BLOCKED: buffer empty ({ctx._wallPlantInputBuffer:F3}s) — Jump not pressed in time" );
			return false;
		}

		// Guard 2: Rewallplant cooldown
		float timeSinceLastPlant = Time.Now - ctx._lastWallPlantTime;
		if ( timeSinceLastPlant < ctx.WallPlantRewallplantCooldown )
		{
			Log.Info( $"[WALL DEBUG] TryEnterWallPlant Guard 2 BLOCKED: rewallplant cooldown ({timeSinceLastPlant:F2}s / {ctx.WallPlantRewallplantCooldown:F2}s)" );
			return false;
		}

		// Guard 3: Skater must be roughly upright (not tilted into a ramp)
		float uprightDot = Vector3.Dot( ctx.realRotation.Up, Vector3.Up );
		if ( uprightDot < 0.1f )
		{
			Log.Info( $"[WALL DEBUG] TryEnterWallPlant Guard 3 BLOCKED: not upright (dot={uprightDot:F2}, min=0.1)" );
			return false;
		}

		// Guard 5: Height — trace straight down; if ground is within MinHeight we are too low
		var heightTrace = ctx.Scene.Trace
			.Ray( ctx.GameObject.WorldPosition, ctx.GameObject.WorldPosition + Vector3.Down * ctx.WallPlantMinHeight )
			.IgnoreGameObjectHierarchy( ctx.GameObject )
			.Run();
		if ( heightTrace.Hit )
		{
			Log.Info( $"[WALL DEBUG] TryEnterWallPlant Guard 5 BLOCKED: too close to ground (dist={heightTrace.Distance:F1}, min={ctx.WallPlantMinHeight:F1})" );
			return false;
		}

		// ── SUCCESS ───────────────────────────────────────────────────────────────
		ctx._wallPlantInputBuffer = 0f; // consume input buffer
		ctx._lastSurfaceNormal    = wallNormal;
		ctx._lastWallPlantTime    = Time.Now;

		// Kickout direction: flat wall normal, no Z component
		Vector3 kickoutDir = new Vector3( wallNormal.x, wallNormal.y, 0 ).Normal;

		// Store the exit velocity — WallPlantState will apply it after the hold freeze.
		ctx._wallPlantExitVel = kickoutDir * ctx.WallPlantKickoutForce + Vector3.Up * ctx.WallPlantVerticalExitSpeed;

		// Zero velocity and nudge away from wall during the hold frame.
		ctx.velocity = Vector3.Zero;
		ctx.GameObject.WorldPosition += kickoutDir * ctx.WallPlantDistanceFromWall;

		// Face the skater away from the wall (into the direction of travel)
		ctx.realRotation = Rotation.LookAt( kickoutDir, Vector3.Up );

		Log.Info( $"⭐⭐⭐ [WALL PLANT SUCCESS] BOING! kickout={ctx.WallPlantKickoutForce:F0} | pop={ctx.WallPlantVerticalExitSpeed:F0} | hold={ctx.WallPlantHoldDuration:F2}s ⭐⭐⭐" );

		ctx.SetState( SkaterState.WallPlant );
		return true;
	}

	/// <summary>
	/// Attempts to latch the skater into a wall ride. All guards must pass in order.
	/// Guard 0 (tag firewall) rejects any surface that doesn't carry the "wall" tag.
	/// Returns true if the ride fired (caller should return immediately).
	/// </summary>
	private static bool TryEnterWallRide( SkaterController ctx, SceneTraceResult wallTrace )
	{
		// Guard 0: TAG FIREWALL — surface must be explicitly tagged "wall".
		// Holding Grind while flying up a Quarter Pipe won't reach this state.
		if ( !wallTrace.Tags.Contains( "wall" ) )
		{
			Log.Info( $"[WALL DEBUG] TryEnterWallRide Guard 0 BLOCKED: no 'wall' tag. Tags present: '{string.Join( ",", wallTrace.Tags )}'" );
			return false;
		}

		Vector3 wallNormal = wallTrace.Normal;

		// Guard 1: Grind key must be held (no log — would spam every frame)
		if ( !Input.Down( "Grind" ) )
			return false;

		// Guard 2: Cooldown since last wall ride (prevents instant re-latch)
		float timeSinceLastRide = Time.Now - ctx._lastWallRideTime;
		if ( timeSinceLastRide < ctx.WallRideCooldown )
		{
			Log.Info( $"[WALL DEBUG] TryEnterWallRide Guard 2 BLOCKED: cooldown ({timeSinceLastRide:F2}s / {ctx.WallRideCooldown:F2}s)" );
			return false;
		}

		// Guard 3: Minimum horizontal speed along the wall plane
		Vector3 horizVel       = new Vector3( ctx.velocity.x, ctx.velocity.y, 0 );
		Vector3 wallNormalFlat = new Vector3( wallNormal.x, wallNormal.y, 0 ).Normal;
		Vector3 projectedVel   = Vector3.VectorPlaneProject( horizVel, wallNormalFlat );
		if ( projectedVel.Length < ctx.WallRideMinSpeed )
		{
			Log.Info( $"[WALL DEBUG] TryEnterWallRide Guard 3 BLOCKED: speed too low (along-wall={projectedVel.Length:F1}, min={ctx.WallRideMinSpeed:F1})" );
			return false;
		}

		// Guard 4: Grind priority — if a rail is within snap range, defer to grind snap
		foreach ( var rail in ctx.Scene.GetAllComponents<ProceduralRail>() )
		{
			var nearest  = rail.GetNearestPoint( ctx.GameObject.WorldPosition );
			float railDist = Vector3.DistanceBetween( ctx.GameObject.WorldPosition, nearest );
			if ( railDist < ctx.WallRideRailProximityBlock )
			{
				Log.Info( $"[WALL DEBUG] TryEnterWallRide Guard 4 BLOCKED: rail in range ({railDist:F1}u < {ctx.WallRideRailProximityBlock:F1}u)" );
				return false;
			}
		}

		// ── SUCCESS ───────────────────────────────────────────────────────────────
		ctx._lastSurfaceNormal = wallNormal;
		ctx._lastWallRideTime  = Time.Now;

		Log.Info( $"⭐⭐⭐ [WALL DEBUG] WALL RIDE TRIGGERED SUCCESSFULLY! along-wall speed={projectedVel.Length:F1} | normal={wallNormal} ⭐⭐⭐" );
		ctx.SetState( SkaterState.Wall );
		return true;
	}

	// ─────────────────────────────────────────────────────────────────────────────
	// WALL RIDE STATE
	// ─────────────────────────────────────────────────────────────────────────────
	private class WallState : ISkaterState
	{
		public bool CanEnter( SkaterController ctx ) => true;

		public void OnEnter( SkaterController ctx )
		{
			// Suppress grind snap for the duration of the ride — prevents HandleGrindState
			// from immediately pulling the skater off the wall and onto a nearby rail.
			ctx._grindSnapCooldown = 0.5f;

			// Snap orientation parallel to the wall on entry.
			// Project the horizontal velocity onto the wall plane to get the along-wall direction.
			Vector3 wallNormalFlat = new Vector3( ctx._lastSurfaceNormal.x, ctx._lastSurfaceNormal.y, 0 ).Normal;
			Vector3 horizVel       = ctx.velocity.WithZ( 0 );
			Vector3 alongWall      = Vector3.VectorPlaneProject( horizVel, wallNormalFlat );

			if ( alongWall.Length > 10f )
			{
				ctx.realRotation = Rotation.LookAt( alongWall.Normal, Vector3.Up );
			}
			else
			{
				// Head-on hit: pick whichever wall tangent best matches existing forward direction.
				Vector3 tangentA = new Vector3( -wallNormalFlat.y, wallNormalFlat.x, 0 );
				Vector3 tangentB = -tangentA;
				Vector3 fwd      = ctx.realRotation.Forward.WithZ( 0 );
				Vector3 tangent  = Vector3.Dot( fwd, tangentA ) >= 0 ? tangentA : tangentB;
				ctx.realRotation = Rotation.LookAt( tangent, Vector3.Up );
			}

			// Strip the into-wall velocity component so the skater glides along rather than ploughing in.
			float intoWall = ctx.velocity.Dot( -wallNormalFlat );
			if ( intoWall > 0 )
				ctx.velocity += wallNormalFlat * intoWall;
		}

		public void OnExit( SkaterController ctx )
		{
			ctx.Audio?.StopGrinding();
		}

		public void OnFixedUpdate( SkaterController ctx )
		{
			Vector3 wallNormal     = ctx._lastSurfaceNormal;
			Vector3 wallNormalFlat = new Vector3( wallNormal.x, wallNormal.y, 0 ).Normal;

			// ── 1. GRAVITY ─────────────────────────────────────────────────────────
			ctx.velocity.z -= ctx.WallRideGravity * Time.Delta;

			// ── 2. VISUAL ORIENTATION ──────────────────────────────────────────────
			Vector3 horizVel = ctx.velocity.WithZ( 0 );
			if ( horizVel.Length > 10f )
				ctx.realRotation = Rotation.LookAt( horizVel.Normal, Vector3.Up );

			// ── 3. EXIT: JUMP (Wallie) ─────────────────────────────────────────────
			if ( Input.Pressed( "Jump" ) )
			{
				ctx.GameObject.WorldPosition += wallNormalFlat * ctx.WallRideOffset;
				ctx.velocity.z += ctx.WallRideJumpUpSpeed;
				ctx._lastWallRideTime = Time.Now;
				Log.Info( $"[WallRide] Wallie | up={ctx.WallRideJumpUpSpeed:F0} | horizSpeed={horizVel.Length:F1}" );
				ctx.SetState( SkaterState.Air );
				return;
			}

			// ── 4. EXIT: TOO SLOW ──────────────────────────────────────────────────
			if ( horizVel.Length < ctx.WallRideMinSpeed )
			{
				ctx.velocity          += wallNormalFlat * 50f; // nudge away from wall
				ctx._lastWallRideTime  = Time.Now;
				Log.Info( $"[WallRide] Too-slow exit | horizSpeed={horizVel.Length:F1}" );
				ctx.SetState( SkaterState.Air );
				return;
			}

			// ── 5. WALL FEELER ─────────────────────────────────────────────────────
			// Confirm the wall still exists beneath us; updates normal for curved walls.
			Vector3 feelerOrigin = ctx.GameObject.WorldPosition + Vector3.Up * 15f;
			var wallFeeler = ctx.Scene.Trace
				.Ray( feelerOrigin, feelerOrigin - wallNormalFlat * 30f )
				.IgnoreGameObjectHierarchy( ctx.GameObject )
				.Run();

			if ( !wallFeeler.Hit )
			{
				ctx.GameObject.WorldPosition += wallNormalFlat * 2f;
				ctx.velocity          += wallNormalFlat * 50f;
				ctx._lastWallRideTime  = Time.Now;
				Log.Info( "[WallRide] Wall ended (feeler missed)" );
				ctx.SetState( SkaterState.Air );
				return;
			}
			else
			{
				ctx._lastSurfaceNormal = wallFeeler.Normal; // track curved walls

				// Keep skater floating at WallRideOffset units from the wall face.
				Vector3 updatedNormalFlat = new Vector3( ctx._lastSurfaceNormal.x, ctx._lastSurfaceNormal.y, 0 ).Normal;
				float distToWall = Vector3.Dot( ctx.GameObject.WorldPosition - wallFeeler.HitPosition, updatedNormalFlat );
				if ( distToWall < ctx.WallRideOffset )
					ctx.GameObject.WorldPosition += updatedNormalFlat * ( ctx.WallRideOffset - distToWall );
			}

			// ── 6. GROUND FEELER ───────────────────────────────────────────────────
			// 200ms grace period prevents entry-frame false positives at the wall base.
			float timeOnWall = Time.Now - ctx._lastWallRideTime;
			if ( timeOnWall > 0.2f )
			{
				// Strict laser straight down — a sphere trace would clip the wall face itself.
				var groundFeeler = ctx.Scene.Trace
					.Ray( ctx.GameObject.WorldPosition, ctx.GameObject.WorldPosition + Vector3.Down * 10f )
					.IgnoreGameObjectHierarchy( ctx.GameObject )
					.Run();

				// Only accept horizontal normals as floor (wall faces fail this test).
				if ( groundFeeler.Hit && Vector3.GetAngle( groundFeeler.Normal, Vector3.Up ) < 45f )
				{
					// Eject sideways so GroundState doesn't immediately bonk off the wall.
					ctx.GameObject.WorldPosition += wallNormalFlat * 2f;
					ctx.velocity += wallNormalFlat * 20f;
					ctx.velocity -= groundFeeler.Normal * ctx.velocity.Dot( groundFeeler.Normal );
					ctx.GameObject.WorldPosition = groundFeeler.HitPosition + groundFeeler.Normal * 1f + wallNormalFlat * 2f;
					ctx.groundNormal     = groundFeeler.Normal;
					ctx.lastSurfaceAngle = 0f;
					ctx._lastWallRideTime = Time.Now;
					Log.Info( "[WallRide] Landed on ground" );
					ctx.SetState( SkaterState.Ground );
					return;
				}
			}

			// ── 7. MOVE ────────────────────────────────────────────────────────────
			var helper = new SkateHelper( ctx.Scene, ctx.GameObject, ctx.GameObject.WorldPosition, ctx.velocity );
			helper.MaxStandableAngle = 75f;
			float   girth = ctx.bodyGirthAir;
			Vector3 mins  = new Vector3( -girth, -girth, 0 )   + Vector3.Up * 15f;
			Vector3 maxs  = new Vector3( +girth, +girth, 10f ) + Vector3.Up * 15f;
			helper.Trace  = helper.Trace.Size( mins, maxs );
			helper.TryMove( Time.Delta, true );
			ctx.GameObject.WorldPosition = helper.Position;
			ctx.velocity                 = helper.Velocity;
		}
	}

	// ─────────────────────────────────────────────────────────────────────────────
	// WALL PLANT STATE
	// Brief freeze frame between hitting the wall and launching off.
	// Gravity is suspended; the skater is in mid-plant. Exits back to Air automatically.
	// ─────────────────────────────────────────────────────────────────────────────
	private class WallPlantState : ISkaterState
	{
		public bool CanEnter( SkaterController ctx ) => true;

		public void OnEnter( SkaterController ctx )
		{
			ctx._wallPlantEnteredAt = Time.Now;
		}

		public void OnExit( SkaterController ctx ) { }

		public void OnFixedUpdate( SkaterController ctx )
		{
			// Freeze in place — no gravity, no movement — until hold expires.
			ctx.velocity = Vector3.Zero;

			if ( Time.Now - ctx._wallPlantEnteredAt >= ctx.WallPlantHoldDuration )
			{
				// Apply the stored exit velocity and hand off to Air.
				ctx.velocity = ctx._wallPlantExitVel;
				ctx.SetState( SkaterState.Air );
			}
		}
	}
}
