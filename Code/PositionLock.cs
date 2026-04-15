using Sandbox;

namespace Gnar;

/// <summary>
/// Locks the GameObject to its spawn XY position every frame.
/// Drop this on the debug skater in AnimGym to keep it stationary
/// while SkaterController runs normally for animations/physics.
/// </summary>
public sealed class PositionLock : Component
{
	private Vector3 _spawnPos;
	private Rigidbody _body;

	protected override void OnStart()
	{
		_spawnPos = GameObject.WorldPosition;
		_body = Components.Get<Rigidbody>( true );
	}

	protected override void OnFixedUpdate()
	{
		if ( _body == null ) return;

		// Zero out horizontal velocity every physics tick
		var vel = _body.Velocity;
		_body.Velocity = new Vector3( 0f, 0f, vel.z );

		// Snap XY back to spawn
		var pos = GameObject.WorldPosition;
		GameObject.WorldPosition = new Vector3( _spawnPos.x, _spawnPos.y, pos.z );
	}
}
