using Sandbox;

namespace Gnar;

/// <summary>
/// Standalone orbit camera for the Anim_Gym debug scene.
/// Attach to the Camera GameObject.
///
/// Controls:
///   RMB + drag         — orbit (yaw / pitch)
///   Scroll wheel       — zoom in / out
///   Q / E held + scroll — adjust Q/E vertical speed
///   Q                  — move camera down
///   E                  — move camera up
///   Shift + RMB drag   — pan focus point up / down
///   F                  — reset to default framing
/// </summary>
public sealed class AnimGymCamera : Component
{
	[Property] public GameObject Target { get; set; }

	[Header( "Orbit" )]
	[Property] public float OrbitSensitivity { get; set; } = 0.3f;
	[Property] public float DefaultYaw { get; set; } = 45f;
	[Property] public float DefaultPitch { get; set; } = 15f;
	[Property] public float PitchMin { get; set; } = -80f;
	[Property] public float PitchMax { get; set; } = 80f;

	[Header( "Zoom" )]
	[Property] public float DefaultDistance { get; set; } = 150f;
	[Property] public float ZoomMin { get; set; } = 20f;
	[Property] public float ZoomMax { get; set; } = 600f;
	[Property] public float ZoomSpeed { get; set; } = 20f;

	[Header( "Focus" )]
	[Property] public float DefaultFocusHeight { get; set; } = 55f;   // world-up offset from Target origin
	[Property] public float PanSpeed { get; set; } = 1.5f;            // units per pixel, middle-mouse pan

	[Header( "Vertical Movement" )]
	[Property] public float VertMoveSpeedMin { get; set; } = 10f;
	[Property] public float VertMoveSpeedMax { get; set; } = 800f;
	[Property] public float VertMoveSpeedDefault { get; set; } = 120f;
	[Property] public float VertMoveSpeedScrollStep { get; set; } = 15f;

	private float _yaw;
	private float _pitch;
	private float _distance;
	private float _focusHeight;
	private float _vertMoveSpeed;

	protected override void OnStart()
	{
		ResetCamera();
		_vertMoveSpeed = VertMoveSpeedDefault;
	}

	protected override void OnUpdate()
	{
		if ( Target == null ) return;

		// ── Reset ────────────────────────────────────────────────────────────
		if ( Input.Pressed( "View" ) )   // C key — reuse existing binding
			ResetCamera();

		// ── Orbit (RMB held) ─────────────────────────────────────────────────
		if ( Input.Down( "Attack2" ) )
		{
			var delta = Mouse.Delta;
			_yaw   += delta.x * OrbitSensitivity;
			_pitch  = MathX.Clamp( _pitch - delta.y * OrbitSensitivity, PitchMin, PitchMax );
		}

		// ── Zoom (scroll wheel, no Q/E modifier) ────────────────────────────
		float scroll = Input.MouseWheel.y;
		if ( scroll != 0f )
		{
			if ( Input.Down( "Menu" ) || Input.Down( "Use" ) )
			{
				// Q or E held + scroll = adjust Q/E move speed
				_vertMoveSpeed = MathX.Clamp( _vertMoveSpeed + scroll * VertMoveSpeedScrollStep, VertMoveSpeedMin, VertMoveSpeedMax );
			}
			else
			{
				_distance = MathX.Clamp( _distance - scroll * ZoomSpeed, ZoomMin, ZoomMax );
			}
		}

		// ── Q / E ─ vertical camera movement ─────────────────────────────────────────────
		if ( Input.Down( "Menu" ) )    // Q
			_focusHeight -= _vertMoveSpeed * Time.Delta;
		if ( Input.Down( "Use" ) )     // E
			_focusHeight += _vertMoveSpeed * Time.Delta;

		// ── Pan focus height (middle mouse drag) ──────────────────────────────
		if ( Input.Down( "Run" ) && Input.Down( "Attack2" ) )
		{
			// Shift + RMB drag = vertical pan
			_focusHeight += Mouse.Delta.y * -PanSpeed;
		}

		// ── Apply ─────────────────────────────────────────────────────────────
		var focusPoint = Target.WorldPosition + Vector3.Up * _focusHeight;
		var orbitRot   = Rotation.FromYaw( _yaw ) * Rotation.FromPitch( _pitch );

		GameObject.WorldPosition = focusPoint + orbitRot.Backward * _distance;
		GameObject.WorldRotation = Rotation.LookAt( focusPoint - GameObject.WorldPosition, Vector3.Up );
	}

	private void ResetCamera()
	{
		_yaw          = DefaultYaw;
		_pitch        = DefaultPitch;
		_distance     = DefaultDistance;
		_focusHeight  = DefaultFocusHeight;
		_vertMoveSpeed = VertMoveSpeedDefault;
	}
}
