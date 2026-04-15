using Sandbox;

namespace Gnar;

public sealed class AnimGymController : Component
{
	[Property] public SkinnedModelRenderer Animator { get; set; }
	[Property] public Rigidbody Body { get; set; }
	[Property] public float PopForce { get; set; } = 300f;

	private Vector3 _spawnXY;

	protected override void OnStart()
	{
		Log.Info( "---- ANIM GYM ALIVE ----" );
		_spawnXY = GameObject.WorldPosition;
	}

	protected override void OnUpdate()
	{
		// Lock horizontal position so the skater can jump but not drift
		if ( Body != null )
		{
			var pos = GameObject.WorldPosition;
			GameObject.WorldPosition = new Vector3( _spawnXY.x, _spawnXY.y, pos.z );
			var vel = Body.Velocity;
			Body.Velocity = new Vector3( 0f, 0f, vel.z );

			// Auto-return to grounded anim when landing
			if ( vel.z < -10f && pos.z <= _spawnXY.z + 2f )
			{
				GameObject.WorldPosition = new Vector3( _spawnXY.x, _spawnXY.y, _spawnXY.z );
				Body.Velocity = Vector3.Zero;
				if ( Animator != null )
				{
					Animator.Set( "is_grounded", true );
					Animator.Set( "is_moving", false );
					Animator.Set( "is_grabbing", false );
					Animator.Set( "is_grinding", false );
					Animator.Set( "is_manual", false );
					Animator.Set( "is_charging", false );
					Animator.Set( "crouch_amount", 0f );
				}
			}
		}

		if ( Animator == null ) return;

		if ( Input.Pressed( "AnimGymIdle" ) )   // 1
		{
			Log.Info( "[AnimGym] IDLE" );
			Animator.Set( "is_grounded", true );
			Animator.Set( "is_moving", false );
			Animator.Set( "is_grabbing", false );
			Animator.Set( "is_grinding", false );
			Animator.Set( "is_manual", false );
			Animator.Set( "is_charging", false );
			Animator.Set( "crouch_amount", 0f );
		}

		if ( Input.Pressed( "AnimGymMoving" ) )  // 2
		{
			Log.Info( "[AnimGym] MOVING" );
			Animator.Set( "is_grounded", true );
			Animator.Set( "is_moving", true );
			Animator.Set( "is_grabbing", false );
			Animator.Set( "is_grinding", false );
			Animator.Set( "is_manual", false );
			Animator.Set( "is_charging", false );
			Animator.Set( "crouch_amount", 0f );
		}

		if ( Input.Pressed( "AnimGymAir" ) )     // 3
		{
			Log.Info( "[AnimGym] AIR" );
			Animator.Set( "is_grounded", false );
			Animator.Set( "is_moving", false );
			Animator.Set( "is_grabbing", false );
			Animator.Set( "is_grinding", false );
			Animator.Set( "is_manual", false );
			Animator.Set( "is_charging", false );
			Animator.Set( "crouch_amount", 0f );
		}

		if ( Input.Pressed( "AnimGymPop" ) && Body != null )  // 4 — physics ollie
		{
			Log.Info( "[AnimGym] POP" );
			Animator.Set( "is_grounded", false );
			Animator.Set( "is_moving", false );
			Animator.Set( "is_grabbing", false );
			Animator.Set( "is_grinding", false );
			Animator.Set( "is_manual", false );
			Animator.Set( "is_charging", false );
			Animator.Set( "crouch_amount", 0f );
			Body.Velocity = new Vector3( 0f, 0f, PopForce );
		}

		if ( Input.Pressed( "AnimGymGrab" ) )    // 5
		{
			Log.Info( "[AnimGym] GRAB" );
			Animator.Set( "is_grounded", false );
			Animator.Set( "is_grabbing", true );
		}

		if ( Input.Pressed( "AnimGymGrind" ) )   // 6
		{
			Log.Info( "[AnimGym] GRIND" );
			Animator.Set( "is_grounded", true );
			Animator.Set( "is_grinding", true );
		}

		if ( Input.Pressed( "AnimGymManual" ) )  // 7
		{
			Log.Info( "[AnimGym] MANUAL" );
			Animator.Set( "is_grounded", true );
			Animator.Set( "is_manual", true );
		}

		if ( Input.Pressed( "AnimGymCharge" ) )  // 8
		{
			Log.Info( "[AnimGym] CHARGE" );
			Animator.Set( "is_grounded", true );
			Animator.Set( "is_charging", true );
			Animator.Set( "crouch_amount", 1f );
		}
	}
}
