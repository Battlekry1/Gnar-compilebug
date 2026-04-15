using System;
using Sandbox;

namespace Gnar;

/// <summary>
/// Walking state — owns on-foot locomotion and interaction.
/// </summary>
public sealed class WalkingState : PlayerState
{
	private Vector3 _velocity = Vector3.Zero;
	private bool _isGrounded = false;
	public bool HoldingBoard = false;

	public WalkingState( GnarPlayerController controller ) : base( controller ) { }

	public override void Enter()
	{
		Log.Info( "[FSM] Entered Walking State" );
		_velocity = Vector3.Zero;
		_velocity.z = Controller.WalkHopForce;

		// Stop any ongoing skating sounds (roll loop, grind loop) immediately.
		Controller.Audio?.StopRolling();
		Controller.Audio?.StopGrinding();

		// Do a ground check immediately so the Walk SM starts in the correct state.
		// If the skater is airborne on entry (e.g. jumped off the board), start in jump.
		var go = Controller.GameObject;
		var groundTrace = Controller.Scene.Trace
			.Ray( go.WorldPosition + Vector3.Up * 2f, go.WorldPosition + Vector3.Down * 4f )
			.IgnoreGameObjectHierarchy( go )
			.Run();
		_isGrounded = groundTrace.Hit;

		var renderer = Controller.SkaterVisualModel?.Components.Get<SkinnedModelRenderer>();
		if ( renderer != null )
		{
			renderer.Set( "is_offboard", true );
			renderer.Set( "is_jumping",  true );
			renderer.Set( "is_walking",  false );
			renderer.Set( "is_running",  false );
		}
	}

	public override void Update()
	{
		// Frame-rate input (camera, interact prompts, etc.) goes here later.
	}

	public override void FixedUpdate()
	{
		var go = Controller.GameObject;
		var startPos = go.WorldPosition;

		// Lift the capsule slightly so the bottom hemisphere doesn't snag flat ground
		var capsule = new Capsule( Vector3.Up * 16f, Vector3.Up * 72f, 16f );

		// ── 1. DEDICATED GROUND CHECK (capsule trace straight down) ──────────
		var groundTrace = Controller.Scene.Trace
			.Capsule( capsule, startPos, startPos + Vector3.Down * 4f )
			.IgnoreGameObjectHierarchy( go )
			.Run();

		_isGrounded = groundTrace.Hit && groundTrace.Normal.z > 0.7f;

		// ── 2. INTENT (Wish Velocity) ─────────────────────────────────────────
		var input = Input.AnalogMove;
		float camYaw = Controller.Scene.Camera != null ? Controller.Scene.Camera.WorldRotation.Yaw() : 0f;
		var moveRot = Rotation.FromYaw( camYaw );
		var wishDir = (moveRot * input).Normal;
		float speed = Input.Down( "Run" ) ? Controller.RunSpeed : Controller.WalkSpeed;
		var wishVel = wishDir * speed;

		// ── 3. GRAVITY & JUMPING ──────────────────────────────────────────────
		if ( _isGrounded )
		{
			_velocity.z = 0f;

			if ( Input.Pressed( "Jump" ) )
			{
				_velocity.z = Controller.WalkJumpForce;
				_isGrounded = false;
			}
		}
		else
		{
			_velocity.z -= Controller.WalkGravity * Time.Delta;
		}

		// ── 4. SLOPE PROJECTION (fix the zig-zag on ramps) ───────────────────
		Vector3 finalMoveVel = wishVel;
		if ( _isGrounded && !Input.Pressed( "Jump" ) )
		{
			// Project horizontal movement along the slope so we glide down ramps smoothly
			finalMoveVel = wishVel - Vector3.Dot( wishVel, groundTrace.Normal ) * groundTrace.Normal;
		}

		// Combine slope-adjusted horizontal movement with gravity/jump vertical
		finalMoveVel.z += _velocity.z;

		// ── 5. MOVEMENT SWEEP ─────────────────────────────────────────────────
		var moveAmount = finalMoveVel * Time.Delta;
		var moveTrace = Controller.Scene.Trace
			.Capsule( capsule, startPos, startPos + moveAmount )
			.IgnoreGameObjectHierarchy( go )
			.Run();

		if ( moveTrace.Hit )
		{
			// Slide off walls without losing all momentum
			var slideMove = moveAmount - Vector3.Dot( moveAmount, moveTrace.Normal ) * moveTrace.Normal;
			go.WorldPosition = startPos + slideMove;

			// Kill velocity component into the surface so pressure doesn't build up
			float vDotN = Vector3.Dot( _velocity, moveTrace.Normal );
			if ( vDotN < 0f )
				_velocity -= vDotN * moveTrace.Normal;
		}
		else
		{
			go.WorldPosition = startPos + moveAmount;
		}

		// ── 6. ROTATION ───────────────────────────────────────────────────────
		if ( wishDir.Length > 0.1f )
		{
			var targetRot = Rotation.LookAt( wishDir, Vector3.Up );
			go.WorldRotation = Rotation.Slerp( go.WorldRotation, targetRot, Time.Delta * Controller.WalkTurnSpeed );
		}

		if ( Controller.SkaterVisualModel != null )
		{
			Controller.SkaterVisualModel.WorldRotation = go.WorldRotation;
			Controller.SkaterVisualModel.LocalPosition = Vector3.Up * Controller.WalkVisualOffset;
		}

		// ── 7. ANIMGRAPH PARAMETERS ──────────────────────────────────────────
		Vector3 flatVel = finalMoveVel.WithZ( 0 );
		bool isJumping = !_isGrounded;
		bool isMoving  = !isJumping && flatVel.Length > 10f;
		bool isRunning = isMoving && Input.Down( "Run" );

		var renderer = Controller.SkaterVisualModel?.Components.Get<SkinnedModelRenderer>();
		if ( renderer != null )
		{
			// TopLevel SM — keep off-board branch active
			renderer.Set( "is_offboard",   true );
			// Walk SM bools
			renderer.Set( "is_walking",    isMoving );
			renderer.Set( "is_running",    isRunning );
			renderer.Set( "is_jumping",    isJumping );
			renderer.Set( "holding_board", HoldingBoard );

			// Scale playback rate so the anim stays in sync at any speed.
			// 1.0 = exactly at design speed, <1 = slower, >1 = faster.
			float designSpeed = isRunning ? Controller.RunSpeed : Controller.WalkSpeed;
			renderer.PlaybackRate = isMoving ? ( flatVel.Length / designSpeed ) : 1f;
		}

		// ── 9. BOARD ATTACHMENT ───────────────────────────────────────────────
		// Always carry the board in the right hand while off-board.
		var boardRig = Controller.BoardRig;
		if ( boardRig != null && renderer != null )
		{
			string boneName = Controller.RightHandBoneName;
			if ( renderer.TryGetBoneTransform( boneName, out Transform handTransform ) )
			{
				boardRig.WorldPosition = handTransform.Position;
				boardRig.WorldRotation = handTransform.Rotation;
			}
		}
	}

	public override void Exit()
	{
		// Tell the animgraph we are leaving off-board mode.
		var renderer = Controller.SkaterVisualModel?.Components.Get<SkinnedModelRenderer>();
		if ( renderer != null )
		{
			renderer.Set( "is_offboard", false );
			renderer.Set( "is_walking",  false );
			renderer.Set( "is_running",  false );
			renderer.Set( "is_jumping",  false );
			renderer.PlaybackRate = 1f; // restore for skating SM
		}

		// Restore BoardRig to its base local position so skating code takes over cleanly.
		var boardRig = Controller.BoardRig;
		if ( boardRig != null )
		{
			boardRig.LocalPosition = Vector3.Zero;
			boardRig.LocalRotation = Rotation.Identity;
		}

		// Reset visual offset so skating LocalPosition logic is unaffected.
		if ( Controller.SkaterVisualModel != null )
			Controller.SkaterVisualModel.LocalPosition = Vector3.Zero;
	}
}
