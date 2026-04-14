using System;
using Sandbox;

namespace Gnar;

/// <summary>
/// Walking state — owns on-foot locomotion and interaction.
/// </summary>
public sealed class WalkingState : PlayerState
{
	private Vector3 _velocity = Vector3.Zero;
	private float _walkSpeed = 200f;
	private float _runSpeed = 350f;
	private float _gravity = 800f;
	private float _jumpForce = 300f;
	private bool _isGrounded = false;

	public WalkingState( GnarPlayerController controller ) : base( controller ) { }

	public override void Enter()
	{
		Log.Info( "[FSM] Entered Walking State" );
		_velocity = Vector3.Zero;
	}

	public override void Exit()
	{
		Log.Info( "[FSM] Exited Walking State" );
	}

	public override void Update()
	{
		// Frame-rate input (camera, interact prompts, etc.) goes here later.
	}

	public override void FixedUpdate()
	{
		var go = Controller.GameObject;

		// ── 1. INPUT ─────────────────────────────────────────────────────────
		// Build a wish-direction from WASD / left stick, oriented to the camera.
		Vector3 inputDir = Vector3.Zero;
		if ( Input.Down( "Forward" ) )  inputDir += Vector3.Forward;
		if ( Input.Down( "Backward" ) ) inputDir += Vector3.Backward;
		if ( Input.Down( "Left" ) )     inputDir += Vector3.Left;
		if ( Input.Down( "Right" ) )    inputDir += Vector3.Right;

		// Orient to camera yaw so movement is always relative to the view.
		if ( Controller.Scene.Camera != null )
		{
			float camYaw = Controller.Scene.Camera.WorldRotation.Yaw();
			inputDir = Rotation.FromYaw( camYaw ) * inputDir;
		}

		if ( inputDir.Length > 0f )
			inputDir = inputDir.Normal;

		// ── 2. SPEED ─────────────────────────────────────────────────────────
		float speed = Input.Down( "Run" ) ? _runSpeed : _walkSpeed;
		Vector3 wishVel = inputDir * speed;

		// ── 3. GRAVITY ───────────────────────────────────────────────────────
		_velocity.x = wishVel.x;
		_velocity.y = wishVel.y;
		_velocity.z -= _gravity * Time.Delta;

		// ── 4. GROUND TRACE ──────────────────────────────────────────────────
		var groundTrace = Controller.Scene.Trace
			.Ray( go.WorldPosition + Vector3.Up * 2f, go.WorldPosition + Vector3.Down * 4f )
			.IgnoreGameObjectHierarchy( go )
			.Run();

		_isGrounded = groundTrace.Hit;

		if ( _isGrounded && _velocity.z < 0f )
		{
			_velocity.z = 0f;
			go.WorldPosition = groundTrace.HitPosition + Vector3.Up * 1f;
		}

		// ── 5. JUMP ──────────────────────────────────────────────────────────
		if ( _isGrounded && Input.Pressed( "Jump" ) )
		{
			_velocity.z = _jumpForce;
		}

		// ── 6. MOVE ──────────────────────────────────────────────────────────
		go.WorldPosition += _velocity * Time.Delta;

		// ── 7. ROTATION ──────────────────────────────────────────────────────
		// Face the movement direction (horizontal only).
		Vector3 flatVel = _velocity.WithZ( 0 );
		if ( flatVel.Length > 10f )
		{
			Rotation target = Rotation.LookAt( flatVel.Normal, Vector3.Up );
			go.WorldRotation = Rotation.Slerp( go.WorldRotation, target, 10f * Time.Delta );
		}
	}
}
