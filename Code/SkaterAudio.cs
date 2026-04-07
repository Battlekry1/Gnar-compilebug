using System;
using Sandbox;

namespace Gnar;

/// <summary>
/// Dedicated audio mixer for the skater. Keeps all sound logic out of the physics code.
/// States call the public methods here; this component owns every SoundHandle.
/// </summary>
public sealed class SkaterAudio : Component
{
	// ── One-shot event names ────────────────────────────────────────────────
	[Property] public string OllieSoundEvent  { get; set; } = "skater.ollie";
	[Property] public string LandSoundEvent   { get; set; } = "skater.land";
	[Property] public string LandHardEvent    { get; set; } = "skater.land_hard";
	[Property] public string BailSoundEvent   { get; set; } = "skater.bail";
	[Property] public string GrindSoundEvent  { get; set; } = "skater.grind";
	[Property] public string GrindOllieSoundEvent { get; set; } = "skater.grind_ollie";

	// ── Loop event names ────────────────────────────────────────────────────
	[Property] public string RollLoopEvent  { get; set; } = "skater.roll";
	[Property] public string GrindLoopEvent { get; set; } = "skater.grind_loop";

	// ── Tuning ──────────────────────────────────────────────────────────────
	// Speed that maps to maximum roll volume/pitch (roughly CrouchMaxSpeed).
	[Property] public float RollMaxSpeed { get; set; } = 700f;

	// Downward velocity above which the "hard land" event fires instead of the normal one.
	[Property] public float HardLandThreshold { get; set; } = 500f;

	// ── Live handles ────────────────────────────────────────────────────────
	private SoundHandle _rollingLoop;
	private SoundHandle _grindLoop;

	// ── One-shots ───────────────────────────────────────────────────────────

	public void PlayOllie()
	{
		Sound.Play( OllieSoundEvent, GameObject.WorldPosition );
	}

	public void PlayLand( float impactVelocityZ )
	{
		// impactVelocityZ is negative (moving downward); take magnitude.
		float impact = MathF.Abs( impactVelocityZ );
		string ev    = impact >= HardLandThreshold ? LandHardEvent : LandSoundEvent;
		Sound.Play( ev, GameObject.WorldPosition );
	}

	public void PlayBail()
	{
		Sound.Play( BailSoundEvent, GameObject.WorldPosition );
	}

	public void PlayGrindStart()
	{
		Sound.Play( GrindSoundEvent, GameObject.WorldPosition );
	}

	public void PlayGrindOllie()
	{
		Sound.Play( GrindOllieSoundEvent, GameObject.WorldPosition );
	}

	// ── Loop management ─────────────────────────────────────────────────────

	/// <summary>
	/// Call every GroundState frame. Starts/stops the rolling loop and
	/// modulates its pitch/volume based on current speed.
	/// </summary>
	public void UpdateRolling( float speed, bool isGrounded )
	{
		if ( !isGrounded || speed < 10f )
		{
			StopRolling();
			return;
		}

		if ( !_rollingLoop.IsValid() )
			_rollingLoop = Sound.Play( RollLoopEvent, GameObject.WorldPosition );

		float t = MathF.Min( speed / RollMaxSpeed, 1f );
		_rollingLoop.Volume   = 0.2f + t * 0.8f;
		_rollingLoop.Pitch    = 0.8f + t * 0.4f;
		_rollingLoop.Position = GameObject.WorldPosition;
	}

	/// <summary>
	/// Call every GrindState frame.
	/// </summary>
	public void UpdateGrinding( float speed )
	{
		if ( !_grindLoop.IsValid() )
			_grindLoop = Sound.Play( GrindLoopEvent, GameObject.WorldPosition );

		float t = MathF.Min( speed / RollMaxSpeed, 1f );
		_grindLoop.Volume   = 0.3f + t * 0.7f;
		_grindLoop.Pitch    = 0.85f + t * 0.3f;
		_grindLoop.Position = GameObject.WorldPosition;
	}

	public void StopRolling()
	{
		if ( _rollingLoop.IsValid() )
		{
			_rollingLoop.Stop();
			_rollingLoop = default;
		}
	}

	public void StopGrinding()
	{
		if ( _grindLoop.IsValid() )
		{
			_grindLoop.Stop();
			_grindLoop = default;
		}
	}

	// ── Cleanup ─────────────────────────────────────────────────────────────

	protected override void OnDisabled()
	{
		StopRolling();
		StopGrinding();
	}

	protected override void OnDestroy()
	{
		StopRolling();
		StopGrinding();
	}
}
